using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TavoSoft.App;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Staff;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.Tests.Infrastructure;

public sealed class FakeEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> SentEmails { get; } = new();
    public bool ThrowSmtpException { get; set; }
    public Exception? SimulatedException { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (SimulatedException is not null)
        {
            throw SimulatedException;
        }

        if (ThrowSmtpException)
        {
            throw new System.Net.Mail.SmtpException("Simulated SMTP delivery failure.");
        }

        SentEmails.Enqueue(message);
        return Task.CompletedTask;
    }
    public string ExtractTokenFromLatestEmail(string recipientEmail)
    {
        EmailMessage? message = SentEmails
            .Reverse()
            .FirstOrDefault(m => string.Equals(m.ToEmail, recipientEmail, StringComparison.OrdinalIgnoreCase));

        if (message is null)
        {
            throw new InvalidOperationException($"No email found for {recipientEmail}.");
        }

        int colonIndex = message.Body.LastIndexOf(':');
        if (colonIndex < 0 || colonIndex == message.Body.Length - 1)
        {
            throw new InvalidOperationException($"No token found in email body for {recipientEmail}.");
        }

        return message.Body[(colonIndex + 1)..].Trim();
    }
}

/// <summary>
/// Test host for TavoSoft.App. Injects test-only routes, in-memory DataProtection,
/// captured emails, and peer-IP simulation strictly in test scope.
/// </summary>
public sealed class AppTestFactory(
    string connectionString,
    int publicRateLimit = 120,
    string environmentName = "Testing",
    string allowedHosts = "*",
    string? dataProtectionKeysPath = null,
    bool allowPublicRegistration = true) : WebApplicationFactory<AppAssembly>
{
    private readonly string _tempStorageRoot = Path.Combine(
        Path.GetTempPath(),
        "tavosoft-tests-storage",
        Guid.NewGuid().ToString("N"));

    internal const string TestRemoteIpHeader = "X-Test-Remote-Ip";

    public FakeEmailSender EmailSink { get; } = new();

    public AppTestFactory(RealPostgresFixture postgres, int publicRateLimit = 120)
        : this(postgres.ConnectionString, publicRateLimit)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            Dictionary<string, string?> overrides = new(StringComparer.Ordinal)
            {
                ["AllowedHosts"] = allowedHosts,
                ["Database:ConnectionString"] = connectionString,
                ["Database:AutoMigrate"] = "false",
                ["Email:Host"] = string.Empty,
                ["Database:SyncPermissionsOnStartup"] = environmentName == "Testing" && !connectionString.Contains("Port=1;", StringComparison.Ordinal)
                    ? "true"
                    : "false",
                ["Logging:DisableFileSink"] = "true",
                ["Auth:AllowPublicRegistration"] = allowPublicRegistration ? "true" : "false",
                ["Maintenance:EnableBackgroundWorker"] = "false",
                ["Storage:RootPath"] = _tempStorageRoot,
                ["DataProtection:KeysPath"] = dataProtectionKeysPath ?? string.Empty,
                ["Proxy:KnownNetworks:0"] = "10.10.0.0/24",
                ["Proxy:ForwardLimit"] = "1",
                ["RateLimiting:PublicPermitLimit"] = publicRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RateLimiting:PublicWindowSeconds"] = "60",
                ["RateLimiting:AuthPermitLimit"] = "3",
                ["RateLimiting:AuthWindowSeconds"] = "60",
                ["RateLimiting:ContactPermitLimit"] = "5",
                ["RateLimiting:ContactWindowSeconds"] = "60",
                ["RateLimiting:AuthenticatedPermitLimit"] = "240",
                ["RateLimiting:AuthenticatedWindowSeconds"] = "60"
            };

            config.AddInMemoryCollection(overrides);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSink);

            services.AddSingleton<IStartupFilter, TestPipelineStartupFilter>();
        });
    }

    private sealed class TestPipelineStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            // Simulate peer IP BEFORE UseForwardedHeaders because TestServer defaults RemoteIpAddress to null.
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(TestRemoteIpHeader, out Microsoft.Extensions.Primitives.StringValues rawIp)
                    && IPAddress.TryParse(rawIp.ToString(), out IPAddress? parsedIp))
                {
                    context.Connection.RemoteIpAddress = parsedIp;
                }
                else
                {
                    context.Connection.RemoteIpAddress ??= IPAddress.Loopback;
                }

                await nextMiddleware();
            });

            next(app);

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGet("/test/whoami-ip", (IRequestContext req) =>
                        Results.Ok(new { clientIp = req.ClientIp?.ToString() }))
                    .AllowAnonymous()
                    .WithMetadata(new AllowAnonymousJustificationAttribute("Test-only endpoint for ForwardedHeaders verification."));

                endpoints.MapGet("/test/boom", () =>
                    {
                        throw new InvalidOperationException("Sensitive internal database detail MUST NOT leak");
                    })
                    .AllowAnonymous()
                    .WithMetadata(new AllowAnonymousJustificationAttribute("Test-only endpoint for GlobalExceptionHandler verification."));

                endpoints.MapGet("/test/protected", () => Results.Ok(new { secret = true }));

                endpoints.MapPost("/test/auth/staff-login", async (
                        LoginRequest request,
                        AuthenticateUserHandler handler,
                        UserManager<AppUser> userManager,
                        SignInManager<AppUser> signInManager,
                        CancellationToken ct) =>
                    {
                        Result<AuthenticatedUserDto> result = await handler.HandleAsync(request, UserType.Staff, ct);
                        if (result.IsFailure)
                        {
                            return Results.Json(new { error = result.Error!.Message }, statusCode: StatusCodes.Status401Unauthorized);
                        }

                        AppUser? user = await userManager.FindByIdAsync(result.Value.UserId.ToString());
                        if (user is null)
                        {
                            return Results.Unauthorized();
                        }

                        await signInManager.SignInAsync(user, request.RememberMe);
                        return Results.Ok(result.Value);
                    })
                    .AllowAnonymous()
                    .WithMetadata(new AllowAnonymousJustificationAttribute("Test-only Staff cookie sign-in harness."));

                endpoints.MapPost("/test/auth/customer-login", async (
                        LoginRequest request,
                        AuthenticateUserHandler handler,
                        UserManager<AppUser> userManager,
                        SignInManager<AppUser> signInManager,
                        CancellationToken ct) =>
                    {
                        Result<AuthenticatedUserDto> result = await handler.HandleAsync(request, UserType.Customer, ct);
                        if (result.IsFailure)
                        {
                            return Results.Json(new { error = result.Error!.Message }, statusCode: StatusCodes.Status401Unauthorized);
                        }

                        AppUser? user = await userManager.FindByIdAsync(result.Value.UserId.ToString());
                        if (user is null)
                        {
                            return Results.Unauthorized();
                        }

                        await signInManager.SignInAsync(user, request.RememberMe);
                        return Results.Ok(result.Value);
                    })
                    .AllowAnonymous()
                    .WithMetadata(new AllowAnonymousJustificationAttribute("Test-only Customer cookie sign-in harness."));

                endpoints.MapGet("/test/perm/staff-view", () => Results.Ok(new { allowed = true }))
                    .RequirePermission(StaffPermissions.View);
            });
        };
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            TryDeleteDirectory(_tempStorageRoot);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Ignore transient test-host file lock cleanup failures.
        }
    }
}
