using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using TavoSoft.App.Data.Configurations;

namespace TavoSoft.App.Common.Integrations;

/// <summary>
/// Redacts API keys, tokens, passwords, and authorization headers from URLs, headers,
/// form-urlencoded bodies, and JSON payloads before persisting to third_party_api_logs,
/// and enforces strict column length caps.
/// </summary>
public static class ThirdPartyPayloadSanitizer
{
    public const string RedactedPlaceholder = "[REDACTED]";
    private const string TruncatedSuffix = "\n...[TRUNCATED]";

    private static readonly string[] SensitiveKeyTokens =
    [
        "apikey",
        "secret",
        "password",
        "passwd",
        "pwd",
        "token",
        "authorization",
        "bearer",
        "cookie",
        "setcookie",
        "signature",
        "credential",
        "privatekey",
        "clientsecret"
    ];

    public static bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        string normalized = key
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (string.Equals(normalized, "key", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "auth", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "sig", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (string token in SensitiveKeyTokens)
        {
            if (normalized.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static string SanitizeEndpoint(string? rawEndpoint, int maxLength = 512)
    {
        if (string.IsNullOrWhiteSpace(rawEndpoint))
        {
            return string.Empty;
        }

        string trimmed = rawEndpoint.Trim();
        int queryIndex = trimmed.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex < 0)
        {
            return TruncateExact(trimmed, maxLength);
        }

        string basePart = trimmed[..queryIndex];
        string queryPart = trimmed[queryIndex..];

        Dictionary<string, StringValues> parsed = QueryHelpers.ParseQuery(queryPart);
        if (parsed.Count == 0)
        {
            return TruncateExact(basePart, maxLength);
        }

        List<string> safePairs = new(parsed.Count);
        foreach (KeyValuePair<string, StringValues> kvp in parsed)
        {
            string k = kvp.Key.Trim();
            string v = IsSensitiveKey(k) ? RedactedPlaceholder : kvp.Value.ToString();
            safePairs.Add($"{k}={v}");
        }

        return TruncateExact($"{basePart}?{string.Join("&", safePairs)}", maxLength);
    }

    public static string? SanitizeHeaders(
        IEnumerable<KeyValuePair<string, IEnumerable<string>>>? headers,
        int maxLength = ThirdPartyApiLogConfig.MaxHeaderLength)
    {
        if (headers is null)
        {
            return null;
        }

        StringBuilder sb = new();
        foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
        {
            string key = header.Key.Trim();
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            string value = IsSensitiveKey(key)
                ? RedactedPlaceholder
                : string.Join(", ", header.Value);

            sb.Append(key).Append(": ").Append(value);
            if (sb.Length > maxLength)
            {
                break;
            }
        }

        return sb.Length == 0 ? null : TruncateWithMarker(sb.ToString(), maxLength);
    }

    public static string? SanitizeRawHeadersText(
        string? rawHeaders,
        int maxLength = ThirdPartyApiLogConfig.MaxHeaderLength)
    {
        if (string.IsNullOrWhiteSpace(rawHeaders))
        {
            return null;
        }

        string[] lines = rawHeaders.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        StringBuilder sb = new();
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            if (colon > 0)
            {
                string key = line[..colon].Trim();
                string value = IsSensitiveKey(key) ? RedactedPlaceholder : line[(colon + 1)..].Trim();
                sb.Append(key).Append(": ").Append(value);
            }
            else
            {
                sb.Append(line.Trim());
            }
        }

        return sb.Length == 0 ? null : TruncateWithMarker(sb.ToString(), maxLength);
    }

    public static string? SanitizePayload(
        string? payload,
        string? contentType = null,
        int maxLength = ThirdPartyApiLogConfig.MaxPayloadLength)
    {
        if (string.IsNullOrEmpty(payload))
        {
            return null;
        }

        string trimmed = payload.Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }

        bool looksLikeJson = (contentType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false)
                             || (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
                             || (trimmed.StartsWith('[') && trimmed.EndsWith(']'));

        if (looksLikeJson && TrySanitizeJson(trimmed, out string sanitizedJson))
        {
            return TruncateWithMarker(sanitizedJson, maxLength);
        }

        bool looksLikeForm = (contentType?.Contains("x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) ?? false)
                             || (!trimmed.Contains('\n', StringComparison.Ordinal)
                                 && trimmed.Contains('=', StringComparison.Ordinal)
                                 && !trimmed.StartsWith('<'));

        if (looksLikeForm)
        {
            return TruncateWithMarker(SanitizeFormUrlEncoded(trimmed), maxLength);
        }

        return TruncateWithMarker(payload, maxLength);
    }

    public static string TruncateWithMarker(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        if (maxLength <= TruncatedSuffix.Length)
        {
            return value[..maxLength];
        }

        return string.Concat(value.AsSpan(0, maxLength - TruncatedSuffix.Length), TruncatedSuffix);
    }

    public static string TruncateExact(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static bool TrySanitizeJson(string json, out string sanitized)
    {
        sanitized = string.Empty;
        try
        {
            JsonNode? root = JsonNode.Parse(json);
            if (root is null)
            {
                return false;
            }

            RedactJsonNode(root);
            sanitized = root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void RedactJsonNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            string[] keys = obj.Select(kvp => kvp.Key).ToArray();
            foreach (string key in keys)
            {
                if (IsSensitiveKey(key))
                {
                    obj[key] = RedactedPlaceholder;
                }
                else
                {
                    RedactJsonNode(obj[key]);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (JsonNode? child in arr)
            {
                RedactJsonNode(child);
            }
        }
    }

    private static string SanitizeFormUrlEncoded(string formBody)
    {
        Dictionary<string, StringValues> parsed = QueryHelpers.ParseQuery(
            formBody.StartsWith('?') ? formBody : "?" + formBody);

        if (parsed.Count == 0)
        {
            return formBody;
        }

        List<string> pairs = new(parsed.Count);
        foreach (KeyValuePair<string, StringValues> kvp in parsed)
        {
            string key = kvp.Key.Trim();
            if (IsSensitiveKey(key))
            {
                pairs.Add($"{Uri.EscapeDataString(key)}={RedactedPlaceholder}");
            }
            else
            {
                foreach (string? val in kvp.Value)
                {
                    pairs.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(val ?? string.Empty)}");
                }
            }
        }

        return string.Join("&", pairs);
    }
}
