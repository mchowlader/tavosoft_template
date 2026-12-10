using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.WebEncoders;
using TavoSoft.App.Common.Errors;
using TavoSoft.App.Common.Health;
using TavoSoft.App.Common.Logging;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Data;
using TavoSoft.App.Resources;

namespace TavoSoft.App.Common;

public static class PlatformExtensions
{
    private static readonly string[] SupportedCultures = ["en", "bn"];

    public static IServiceCollection AddAppPlatform(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<Options.DataProtectionOptions>()
            .Bind(configuration.GetSection(Options.DataProtectionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAppEmail(configuration, environment);

        services.AddOptions<ProxyOptions>()
            .Bind(configuration.GetSection(ProxyOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        Options.DataProtectionOptions dpOptions = configuration.GetSection(Options.DataProtectionOptions.SectionName).Get<Options.DataProtectionOptions>()
            ?? new Options.DataProtectionOptions();
        IDataProtectionBuilder dpBuilder = services.AddDataProtection()
            .SetApplicationName(dpOptions.ApplicationName);
        if (!string.IsNullOrWhiteSpace(dpOptions.KeysPath))
        {
            dpBuilder.PersistKeysToFileSystem(new DirectoryInfo(dpOptions.KeysPath));
        }
        else if (environment.IsEnvironment("Testing"))
        {
            dpBuilder.UseEphemeralDataProtectionProvider();
            services.Configure<KeyManagementOptions>(options =>
            {
                options.XmlRepository = new InMemoryXmlRepository();
            });
        }

        services.Configure<HostFilteringOptions>(options =>
        {
            options.AllowEmptyHosts = false;
        });

        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
        });

        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IRequestContext, HttpRequestContext>();

        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddAppForwardedHeaders();
        services.AddAppRateLimiting();
        services.AddAppData();

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);

        services.AddAppIdentityAndRbac(environment);

        services.AddResponseCompression(options =>
        {
            // Restrict HTTPS compression to static/non-secret asset types to avoid BREACH side-channel on CSRF-bearing HTML.
            options.EnableForHttps = true;
            options.MimeTypes = ["text/css", "application/javascript", "text/javascript", "image/svg+xml"];
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });

        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

        services.AddSingleton<MenuRegistry>();

        services.AddLocalization();

        services.Configure<WebEncoderOptions>(options =>
        {
            options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.BasicLatin, UnicodeRanges.Bengali);
        });

        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(culture: "en", uiCulture: "en");
            options.SupportedCultures = [new CultureInfo("en")];
            options.SupportedUICultures = SupportedCultures.Select(c => new CultureInfo(c)).ToList();
            options.RequestCultureProviders =
            [
                new CookieRequestCultureProvider(),
                new QueryStringRequestCultureProvider()
            ];
        });

        services.AddControllersWithViews(options =>
        {
            options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        })
        .AddViewLocalization()
        .AddDataAnnotationsLocalization(options =>
        {
            options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource));
        });

        services.Configure<RazorViewEngineOptions>(options =>
        {
            options.ViewLocationFormats.Add("/Common/Ui/{0}.cshtml");
        });

        return services;
    }

    private static void AddAppEmail(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddScoped<IPublicUrlBuilder, PublicUrlBuilder>();

        EmailOptions email = configuration.GetSection(EmailOptions.SectionName).Get<EmailOptions>() ?? new EmailOptions();
        if (!email.IsSmtpConfigured)
        {
            services.AddScoped<IEmailSender, ConsoleEmailSender>();
            return;
        }

        if (string.IsNullOrWhiteSpace(email.FromAddress))
        {
            throw new InvalidOperationException("Email:FromAddress is required when Email:Host is configured.");
        }

        if (string.IsNullOrWhiteSpace(email.PublicBaseUrl)
            && !environment.IsDevelopment()
            && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Email:PublicBaseUrl is required outside Development when Email:Host is configured.");
        }

        services.AddScoped<IEmailSender, SmtpEmailSender>();
    }

    public static WebApplication UseAppPlatform(this WebApplication app)
    {
        EnsureProductionConfiguration(app);

        // ForwardedHeaders MUST be first so all downstream security, rate limiting, and logging see the validated client IP.
        app.UseForwardedHeaders();
        app.UseAppSecurityHeaders();
        app.UseAppRequestLogging();
        app.UseExceptionHandler();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseResponseCompression();

        // Serve runtime-uploaded assets (/uploads/*) before routing/rate-limiting so they never consume API/page rate-limit buckets.
        string webRoot = string.IsNullOrWhiteSpace(app.Environment.WebRootPath)
            ? Path.Combine(app.Environment.ContentRootPath, "wwwroot")
            : app.Environment.WebRootPath;
        string uploadsDir = Path.Combine(webRoot, "uploads");
        Directory.CreateDirectory(uploadsDir);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(uploadsDir),
            RequestPath = "/uploads",
            OnPrepareResponse = ctx =>
            {
                ctx.Context.Response.Headers.XContentTypeOptions = "nosniff";
            }
        });

        app.UseRouting();
        app.UseRequestLocalization();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapStaticAssets()
            .AllowAnonymous()
            .DisableRateLimiting()
            .WithMetadata(new AllowAnonymousJustificationAttribute("Public static assets (CSS, JS, images)."));

        app.MapAppHealthEndpoints();
        app.MapControllers();

        return app;
    }

    private static void EnsureProductionConfiguration(WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            return;
        }

        string? allowedHosts = app.Configuration["AllowedHosts"];
        string[] parsed = string.IsNullOrWhiteSpace(allowedHosts)
            ? []
            : allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parsed.Length == 0 || parsed.Any(h => h == "*"))
        {
            throw new InvalidOperationException(
                "AllowedHosts must be explicitly configured without wildcards ('*') outside Development/Testing.");
        }

        string? keysPath = app.Configuration[$"{Options.DataProtectionOptions.SectionName}:{nameof(Options.DataProtectionOptions.KeysPath)}"];
        if (string.IsNullOrWhiteSpace(keysPath))
        {
            throw new InvalidOperationException(
                "DataProtection:KeysPath must be explicitly configured outside Development/Testing.");
        }
    }
}
