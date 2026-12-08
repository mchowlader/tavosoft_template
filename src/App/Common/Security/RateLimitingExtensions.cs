using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Options;

namespace TavoSoft.App.Common.Security;

public static class RateLimitingExtensions
{
    public const string AuthPolicy = "auth";
    public const string ContactPolicy = "contact";
    public const string PublicPolicy = "public";
    public const string AuthenticatedPolicy = "authenticated";

    public static IServiceCollection AddAppRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter();

        // Configure lazily from IOptions<RateLimitingOptions> so deferred host/test overrides take effect.
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitingOptions>>((options, rlOpts) =>
            {
                RateLimitingOptions cfg = rlOpts.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                options.OnRejected = async (rejectedContext, ct) =>
                {
                    HttpContext httpContext = rejectedContext.HttpContext;
                    httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

                    int retryAfterSeconds = 60;
                    if (rejectedContext.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                    {
                        retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                    }

                    httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

                    ProblemDetails problem = new()
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too Many Requests",
                        Detail = "Rate limit exceeded. Please wait before trying again.",
                        Instance = httpContext.Request.Path
                    };
                    problem.Extensions["requestId"] = httpContext.TraceIdentifier;
                    problem.Extensions["retryAfterSeconds"] = retryAfterSeconds;

                    await httpContext.Response.WriteAsJsonAsync(
                        problem,
                        options: null,
                        contentType: "application/problem+json",
                        cancellationToken: ct);
                };

                // Global safety net: authenticated users partition by userId with AuthenticatedPermitLimit;
                // unauthenticated traffic partitions by validated client IP with generous PublicPermitLimit.
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                {
                    if (httpContext.User.Identity?.IsAuthenticated == true)
                    {
                        string? userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                        string authKey = !string.IsNullOrWhiteSpace(userId)
                            ? $"global-user:{userId}"
                            : $"global-ip:{GetClientIpPartitionKey(httpContext)}";

                        return RateLimitPartition.GetFixedWindowLimiter(authKey, _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = cfg.AuthenticatedPermitLimit,
                            Window = TimeSpan.FromSeconds(cfg.AuthenticatedWindowSeconds),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        });
                    }

                    string key = $"global-ip:{GetClientIpPartitionKey(httpContext)}";
                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = cfg.PublicPermitLimit,
                        Window = TimeSpan.FromSeconds(cfg.PublicWindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });

                options.AddPolicy(AuthPolicy, httpContext =>
                {
                    // Enforce strict auth brute-force bucket on state-changing POST/PUT/PATCH/DELETE submissions;
                    // GET/HEAD form loads remain covered by the generous global public bucket.
                    if (HttpMethods.IsGet(httpContext.Request.Method)
                        || HttpMethods.IsHead(httpContext.Request.Method)
                        || HttpMethods.IsOptions(httpContext.Request.Method))
                    {
                        return RateLimitPartition.GetNoLimiter("auth-safe-method");
                    }

                    string key = $"auth:{GetClientIpPartitionKey(httpContext)}";
                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = cfg.AuthPermitLimit,
                        Window = TimeSpan.FromSeconds(cfg.AuthWindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });

                options.AddPolicy(ContactPolicy, httpContext =>
                {
                    if (HttpMethods.IsGet(httpContext.Request.Method)
                        || HttpMethods.IsHead(httpContext.Request.Method)
                        || HttpMethods.IsOptions(httpContext.Request.Method))
                    {
                        return RateLimitPartition.GetNoLimiter("contact-safe-method");
                    }

                    string key = $"contact:{GetClientIpPartitionKey(httpContext)}";
                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = cfg.ContactPermitLimit,
                        Window = TimeSpan.FromSeconds(cfg.ContactWindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });

                options.AddPolicy(PublicPolicy, httpContext =>
                {
                    string key = $"public:{GetClientIpPartitionKey(httpContext)}";
                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = cfg.PublicPermitLimit,
                        Window = TimeSpan.FromSeconds(cfg.PublicWindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });

                options.AddPolicy(AuthenticatedPolicy, httpContext =>
                {
                    string? userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                    string key = !string.IsNullOrWhiteSpace(userId)
                        ? $"user:{userId}"
                        : $"anon:{GetClientIpPartitionKey(httpContext)}";

                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = cfg.AuthenticatedPermitLimit,
                        Window = TimeSpan.FromSeconds(cfg.AuthenticatedWindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
                });
            });

        return services;
    }

    private static string GetClientIpPartitionKey(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
