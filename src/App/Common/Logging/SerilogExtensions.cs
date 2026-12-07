using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace TavoSoft.App.Common.Logging;

/// <summary>
/// Redacts sensitive properties (passwords, tokens, cookies, connection strings, secrets)
/// in top-level log properties, dictionaries, key-value pairs, and destructured objects.
/// </summary>
public sealed partial class SensitiveDataRedactionPolicy : IDestructuringPolicy, ILogEventEnricher
{
    private const string RedactedValue = "[REDACTED]";
    private const string UnavailableValue = "[UNAVAILABLE]";

    private static readonly string[] CompoundSensitiveTerms =
    [
        "password", "passphrase", "apikey", "authorization", "connectionstring",
        "credential", "recoverycode", "privatekey", "signingkey"
    ];

    private static readonly HashSet<string> ExactSensitiveSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "pwd", "pass", "passphrase", "token", "secret", "apikey",
        "authorization", "cookie", "cookies", "connectionstring", "credential",
        "credentials", "otp", "key", "jwt", "bearer"
    };

    [GeneratedRegex(@"[A-Z]?[a-z]+|[A-Z]+(?![a-z])|\d+", RegexOptions.Compiled)]
    private static partial Regex WordSegmentRegex();

    public static bool IsSensitiveName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string normalized = name
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Trim();

        foreach (string term in CompoundSensitiveTerms)
        {
            if (normalized.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (Match match in WordSegmentRegex().Matches(name))
        {
            if (ExactSensitiveSegments.Contains(match.Value))
            {
                return true;
            }
        }

        return false;
    }

    public bool TryDestructure(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory,
        [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        Type type = value.GetType();
        if (type.IsPrimitive || value is string or decimal or Guid or DateTime or DateTimeOffset)
        {
            result = null;
            return false;
        }

        // Handle dictionaries explicitly so sensitive dictionary keys (e.g., ["Password"] = "...") are redacted.
        if (value is IDictionary dictionary)
        {
            List<KeyValuePair<ScalarValue, LogEventPropertyValue>> safeEntries = [];
            foreach (DictionaryEntry entry in dictionary)
            {
                string keyText = entry.Key?.ToString() ?? string.Empty;
                ScalarValue scalarKey = new(entry.Key ?? string.Empty);
                LogEventPropertyValue safeVal = IsSensitiveName(keyText)
                    ? new ScalarValue(RedactedValue)
                    : propertyValueFactory.CreatePropertyValue(entry.Value, destructureObjects: true);

                safeEntries.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(scalarKey, safeVal));
            }

            result = new DictionaryValue(safeEntries);
            return true;
        }

        // Handle KeyValuePair<TKey, TValue> by inspecting the runtime Key value and redacting Value (never Key).
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            object? pairKey = type.GetProperty("Key")?.GetValue(value);
            object? pairVal = type.GetProperty("Value")?.GetValue(value);
            bool sensitive = IsSensitiveName(pairKey?.ToString());

            LogEventPropertyValue keyProp = propertyValueFactory.CreatePropertyValue(pairKey, destructureObjects: true);
            LogEventPropertyValue valProp = sensitive
                ? new ScalarValue(RedactedValue)
                : propertyValueFactory.CreatePropertyValue(pairVal, destructureObjects: true);

            result = new StructureValue(
                [new LogEventProperty("Key", keyProp), new LogEventProperty("Value", valProp)],
                type.Name);
            return true;
        }

        // Defer non-dictionary sequences (List<T>, T[], etc.) to Serilog so it recurses into each element.
        if (value is IEnumerable)
        {
            result = null;
            return false;
        }

        PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        bool hasSensitive = properties.Any(p => p.CanRead && p.GetIndexParameters().Length == 0 && IsSensitiveName(p.Name));
        if (!hasSensitive)
        {
            result = null;
            return false;
        }

        List<LogEventProperty> safeProps = new(properties.Length);
        foreach (PropertyInfo prop in properties)
        {
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
            {
                continue;
            }

            if (IsSensitiveName(prop.Name))
            {
                safeProps.Add(new LogEventProperty(prop.Name, new ScalarValue(RedactedValue)));
            }
            else
            {
                LogEventPropertyValue propLogValue;
                try
                {
                    object? propValue = prop.GetValue(value);
                    propLogValue = propertyValueFactory.CreatePropertyValue(propValue, destructureObjects: true);
                }
                catch
                {
                    propLogValue = new ScalarValue(UnavailableValue);
                }

                safeProps.Add(new LogEventProperty(prop.Name, propLogValue));
            }
        }

        result = new StructureValue(safeProps, type.Name);
        return true;
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        List<string>? toRedact = null;

        foreach (string key in logEvent.Properties.Keys)
        {
            if (IsSensitiveName(key))
            {
                toRedact ??= [];
                toRedact.Add(key);
            }
        }

        if (toRedact is null)
        {
            return;
        }

        foreach (string key in toRedact)
        {
            logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(key, RedactedValue));
        }
    }
}

public static class SerilogExtensions
{
    private const string StandardOutputTemplate =
        "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] [{RequestId}] [{ClientIp}] {Message:lj}{NewLine}{Exception}";

    public static WebApplicationBuilder AddAppSerilog(this WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog((context, services, loggerConfig) =>
        {
            SensitiveDataRedactionPolicy redaction = new();

            loggerConfig
                .ReadFrom.Configuration(context.Configuration)
                .ReadFrom.Services(services)
                .Destructure.With(redaction)
                .Enrich.FromLogContext()
                .Enrich.With(redaction)
                .WriteTo.Console(
                    outputTemplate: StandardOutputTemplate,
                    formatProvider: CultureInfo.InvariantCulture);

            // Avoid creating shared log files inside test runner directories or when disabled via configuration.
            bool disableFileSink = context.Configuration.GetValue<bool>("Logging:DisableFileSink");
            if (!context.HostingEnvironment.IsEnvironment("Testing") && !disableFileSink)
            {
                string configuredPath = context.Configuration["Logging:FilePath"]
                    ?? Path.Combine(context.HostingEnvironment.ContentRootPath, "logs", "tavosoft-.log");

                loggerConfig.WriteTo.File(
                    path: configuredPath,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    fileSizeLimitBytes: 10 * 1024 * 1024,
                    rollOnFileSizeLimit: true,
                    shared: true,
                    outputTemplate: StandardOutputTemplate,
                    formatProvider: CultureInfo.InvariantCulture);
            }
        });

        return builder;
    }

    public static IApplicationBuilder UseAppRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = (httpContext, _, ex) =>
            {
                if (ex is not null || httpContext.Response.StatusCode >= 500)
                {
                    return LogEventLevel.Error;
                }

                if (httpContext.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                {
                    return LogEventLevel.Debug;
                }

                return LogEventLevel.Information;
            };

            // Log request metadata only — never log Authorization headers, cookies, or body secrets.
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                diagnosticContext.Set("RequestId", httpContext.TraceIdentifier);
                diagnosticContext.Set("ClientIp", httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
            };
        });
}
