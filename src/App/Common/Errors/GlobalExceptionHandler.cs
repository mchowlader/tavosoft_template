using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Npgsql;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Errors;

/// <summary>
/// Global unhandled 5xx exception handler: persists sanitized error records to PostgreSQL error_logs
/// via a cached, bounded no-retry DbContext (falling back to Serilog if DB is unavailable) and never leaks stack traces.
/// </summary>
public sealed partial class GlobalExceptionHandler(
    IOptions<DatabaseOptions> databaseOptions,
    IClock clock,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private static readonly string[] SensitiveQueryTokens =
    [
        "pass", "pwd", "token", "secret", "key", "code", "otp",
        "auth", "jwt", "bearer", "cookie", "session", "sig", "credential"
    ];

    private readonly Lazy<DbContextOptions<AppDbContext>> _errorLogDbOptions = new(() =>
    {
        NpgsqlConnectionStringBuilder connBuilder = new(databaseOptions.Value.ConnectionString)
        {
            Timeout = 2,
            CommandTimeout = 2,
            MinPoolSize = 0,
            MaxPoolSize = 5
        };

        return new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connBuilder.ConnectionString, npgsql => npgsql.CommandTimeout(2))
            .UseSnakeCaseNamingConvention()
            .Options;
    });

    [LoggerMessage(
        EventId = 5000,
        Level = LogLevel.Error,
        Message = "Unhandled exception on {Method} {Path} (RequestId: {RequestId})")]
    private static partial void LogUnhandledException(
        ILogger logger,
        Exception exception,
        string method,
        string path,
        string requestId);

    [LoggerMessage(
        EventId = 5001,
        Level = LogLevel.Critical,
        Message = "Failed to persist ErrorLog to PostgreSQL for RequestId {RequestId}. Original exception already logged to Serilog.")]
    private static partial void LogErrorLogPersistenceFailure(
        ILogger logger,
        Exception exception,
        string requestId);

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        // Do not log normal client disconnects as 500 server failures or allow DB log flooding.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499;
            return true;
        }

        string requestId = httpContext.TraceIdentifier;

        LogUnhandledException(
            logger,
            exception,
            httpContext.Request.Method,
            httpContext.Request.Path.Value ?? string.Empty,
            requestId);

        await PersistErrorLogSafelyAsync(httpContext, exception, requestId);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        if (WantsJsonResponse(httpContext))
        {
            ProblemDetails problem = new()
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "Please try again or contact support with the request reference.",
                Instance = httpContext.Request.Path
            };
            problem.Extensions["requestId"] = requestId;

            await httpContext.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: cancellationToken);
        }
        else
        {
            string safeRequestId = WebUtility.HtmlEncode(requestId);
            httpContext.Response.ContentType = "text/html; charset=utf-8";
            await httpContext.Response.WriteAsync(
                $$"""
                <!DOCTYPE html>
                <html lang="en">
                <head>
                    <meta charset="utf-8">
                    <meta name="viewport" content="width=device-width,initial-scale=1">
                    <title>Server Error — TavoSoft</title>
                    <link rel="stylesheet" href="/css/error.css">
                </head>
                <body>
                    <main class="error-card">
                        <div class="error-icon" aria-hidden="true">
                            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                                <circle cx="12" cy="12" r="10" />
                                <line x1="12" y1="8" x2="12" y2="12" />
                                <line x1="12" y1="16" x2="12.01" y2="16" />
                            </svg>
                        </div>
                        <h1 class="error-title">Something went wrong</h1>
                        <p class="error-desc">An unexpected error occurred. Please try again or return to the home page.</p>
                        <p class="error-ref">Error Reference: <code>{{safeRequestId}}</code></p>
                        <a href="/" class="error-btn">Back to Home</a>
                    </main>
                </body>
                </html>
                """,
                cancellationToken);
        }

        return true;
    }

    private async Task PersistErrorLogSafelyAsync(
        HttpContext httpContext,
        Exception exception,
        string requestId)
    {
        try
        {
            string? rawUserId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
            Guid? userId = Guid.TryParse(rawUserId, out Guid parsedUserId) ? parsedUserId : null;

            using CancellationTokenSource dbTimeoutCts = new(TimeSpan.FromSeconds(2));

            await using AppDbContext db = new(_errorLogDbOptions.Value);

            ErrorLog entry = new()
            {
                Id = Guid.CreateVersion7(),
                OccurredAtUtc = clock.UtcNow,
                RequestId = Truncate(requestId, 128) ?? string.Empty,
                HttpMethod = Truncate(httpContext.Request.Method, 16) ?? string.Empty,
                RequestPath = Truncate(httpContext.Request.Path.Value, 512) ?? string.Empty,
                QueryString = Truncate(RedactQueryString(httpContext.Request.QueryString.Value), 1024),
                UserId = userId,
                ClientIp = httpContext.Connection.RemoteIpAddress,
                ExceptionType = Truncate(exception.GetType().FullName, 256) ?? "System.Exception",
                Message = Truncate(exception.Message, 2000) ?? string.Empty,
                StackTrace = Truncate(exception.ToString(), 16000),
                StatusCode = StatusCodes.Status500InternalServerError
            };

            db.ErrorLogs.Add(entry);
            await db.SaveChangesAsync(dbTimeoutCts.Token);
        }
        catch (Exception dbEx)
        {
            // Never loop or mask the original failure if PostgreSQL itself is down.
            LogErrorLogPersistenceFailure(logger, dbEx, requestId);
        }
    }

    private static bool WantsJsonResponse(HttpContext httpContext)
    {
        if (httpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string accept = httpContext.Request.Headers.Accept.ToString();
        return accept.Contains("application/json", StringComparison.OrdinalIgnoreCase)
            || accept.Contains("application/problem+json", StringComparison.OrdinalIgnoreCase);
    }

    public static string? RedactQueryString(string? rawQuery) => RedactQueryStringInternal(rawQuery, depth: 0);

    private static string? RedactQueryStringInternal(string? rawQuery, int depth)
    {
        if (string.IsNullOrWhiteSpace(rawQuery) || depth > 3)
        {
            return null;
        }

        Dictionary<string, StringValues> parsed = QueryHelpers.ParseQuery(rawQuery);
        if (parsed.Count == 0)
        {
            return null;
        }

        List<string> safePairs = new(parsed.Count);
        foreach (KeyValuePair<string, StringValues> kvp in parsed)
        {
            string key = kvp.Key.Trim();
            string rawValue = kvp.Value.ToString();
            string value;

            if (IsSensitiveQueryKey(key))
            {
                value = "[REDACTED]";
            }
            else if (rawValue.Contains('?', StringComparison.Ordinal) && rawValue.Contains('=', StringComparison.Ordinal))
            {
                // Redact any embedded query string regardless of parameter naming (return_url, Input.ReturnUrl, redirect-url, etc.).
                value = RedactNestedUrlValue(rawValue, depth + 1);
            }
            else
            {
                value = rawValue;
            }

            safePairs.Add($"{key}={value}");
        }

        return "?" + string.Join("&", safePairs);
    }

    private static bool IsSensitiveQueryKey(string key)
    {
        string normalized = key
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Trim();

        foreach (string token in SensitiveQueryTokens)
        {
            if (normalized.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string RedactNestedUrlValue(string rawUrl, int depth)
    {
        int queryIndex = rawUrl.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex < 0)
        {
            return rawUrl;
        }

        string basePart = rawUrl[..queryIndex];
        string? redactedQuery = RedactQueryStringInternal(rawUrl[queryIndex..], depth);
        return redactedQuery is null ? basePart : $"{basePart}{redactedQuery}";
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
