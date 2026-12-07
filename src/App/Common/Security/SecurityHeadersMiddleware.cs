using System.Security.Cryptography;

namespace TavoSoft.App.Common.Security;

public static class CspNonceAccessor
{
    internal const string HttpContextItemKey = "TavoSoft.CspNonce";

    public static string GetNonce(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return httpContext.Items.TryGetValue(HttpContextItemKey, out object? value) && value is string nonce
            ? nonce
            : string.Empty;
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        context.Items[CspNonceAccessor.HttpContextItemKey] = nonce;

        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers.Remove("Server");
            headers.Remove("X-Powered-By");

            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            headers["Content-Security-Policy"] =
                $"default-src 'self'; " +
                $"script-src 'self' 'nonce-{nonce}'; " +
                $"style-src 'self'; " +
                $"img-src 'self' data:; " +
                $"font-src 'self'; " +
                $"connect-src 'self'; " +
                $"object-src 'none'; " +
                $"base-uri 'self'; " +
                $"form-action 'self'; " +
                $"frame-ancestors 'none'";

            return Task.CompletedTask;
        });

        await next(context);
    }
}

public static class SecurityHeadersExtensions
{
    public static IApplicationBuilder UseAppSecurityHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<SecurityHeadersMiddleware>();
}
