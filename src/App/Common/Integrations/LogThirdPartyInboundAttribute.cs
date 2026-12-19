using System.Diagnostics;
using System.Text;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;
using TavoSoft.App.Data.Configurations;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Integrations;

/// <summary>
/// Declarative filter for exposed inbound webhook/partner API actions.
/// Automatically captures sanitized inbound request and response payloads into third_party_api_logs.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LogThirdPartyInboundAttribute(string apiName, string? operation = null)
    : Attribute, IAsyncResourceFilter
{
    public string ApiName { get; } = apiName;
    public string? Operation { get; } = operation;

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        HttpContext httpContext = context.HttpContext;
        IThirdPartyApiLogger apiLogger = httpContext.RequestServices.GetRequiredService<IThirdPartyApiLogger>();

        string resolvedOperation = !string.IsNullOrWhiteSpace(Operation)
            ? Operation
            : (context.ActionDescriptor.DisplayName ?? httpContext.Request.Path.Value ?? "InboundWebhook");

        httpContext.Request.EnableBuffering();
        string? requestPayload = await ReadBoundedStreamAsync(httpContext.Request.Body, resetPosition: true);
        string? requestHeaders = FormatHeaderDictionary(httpContext.Request.Headers);
        string endpoint = $"{httpContext.Request.Path}{httpContext.Request.QueryString}";

        Stream originalResponseBody = httpContext.Response.Body;
        await using MemoryStream responseBuffer = new();
        httpContext.Response.Body = responseBuffer;

        Stopwatch sw = Stopwatch.StartNew();
        Exception? unhandledException = null;
        try
        {
            ResourceExecutedContext executed = await next();
            unhandledException = executed.Exception is { } ex && !executed.ExceptionHandled ? ex : null;
        }
        catch (Exception ex)
        {
            unhandledException = ex;
            throw;
        }
        finally
        {
            sw.Stop();

            responseBuffer.Position = 0;
            string? responsePayload = await ReadBoundedStreamAsync(responseBuffer, resetPosition: true);
            await responseBuffer.CopyToAsync(originalResponseBody, httpContext.RequestAborted);
            httpContext.Response.Body = originalResponseBody;

            int statusCode = unhandledException is not null && httpContext.Response.StatusCode < 400
                ? StatusCodes.Status500InternalServerError
                : httpContext.Response.StatusCode;

            bool isSuccess = unhandledException is null && statusCode is >= 200 and < 400;

            await apiLogger.LogAsync(
                new ThirdPartyApiLogEntry(
                    Direction: ThirdPartyApiDirection.Inbound,
                    ApiName: ApiName,
                    Operation: resolvedOperation,
                    HttpMethod: httpContext.Request.Method,
                    Endpoint: endpoint,
                    RequestHeaders: requestHeaders,
                    RequestPayload: requestPayload,
                    ResponseStatusCode: statusCode,
                    ResponseHeaders: FormatHeaderDictionary(httpContext.Response.Headers),
                    ResponsePayload: responsePayload,
                    IsSuccess: isSuccess,
                    RequestContentType: httpContext.Request.ContentType,
                    ResponseContentType: httpContext.Response.ContentType,
                    ErrorCode: isSuccess ? null : (unhandledException?.GetType().Name ?? $"HTTP_{statusCode}"),
                    ErrorMessage: unhandledException?.Message,
                    DurationMs: (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds),
                    CorrelationId: httpContext.TraceIdentifier),
                CancellationToken.None);
        }
    }

    private static string? FormatHeaderDictionary(IHeaderDictionary headers)
    {
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> pairs = headers
            .Select(kvp => new KeyValuePair<string, IEnumerable<string>>(
                kvp.Key,
                kvp.Value == StringValues.Empty ? [] : kvp.Value.OfType<string>()));

        return ThirdPartyPayloadSanitizer.SanitizeHeaders(pairs);
    }

    private static async Task<string?> ReadBoundedStreamAsync(Stream stream, bool resetPosition)
    {
        if (!stream.CanRead)
        {
            return null;
        }

        if (resetPosition && stream.CanSeek)
        {
            stream.Position = 0;
        }

        char[] buffer = new char[ThirdPartyApiLogConfig.MaxPayloadLength + 256];
        using StreamReader reader = new(
            stream,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            bufferSize: 4096,
            leaveOpen: true);

        int read = await reader.ReadBlockAsync(buffer.AsMemory(0, buffer.Length));

        if (resetPosition && stream.CanSeek)
        {
            stream.Position = 0;
        }

        return read == 0 ? null : new string(buffer, 0, read);
    }
}
