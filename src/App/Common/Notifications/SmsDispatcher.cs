using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Results;
using TavoSoft.Contracts.Common.Formatting;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Central SMS dispatcher that validates single-recipient Bangladesh phone numbers
/// (preventing comma-separated bulk SMS injection) and routes to the active <see cref="ISmsProvider"/>
/// selected via <c>Sms:Provider</c>.
/// </summary>
public sealed partial class SmsDispatcher(
    IEnumerable<ISmsProvider> providers,
    IOptions<SmsOptions> options,
    ILogger<SmsDispatcher> logger) : ISmsGateway
{
    [LoggerMessage(
        EventId = 2010,
        Level = LogLevel.Warning,
        Message = "SMS dispatch failed via provider '{ProviderName}' (ErrorCode: {ErrorCode}): {ErrorMessage}")]
    private static partial void LogSmsDispatchFailed(
        ILogger logger,
        string providerName,
        string? errorCode,
        string? errorMessage);

    public async Task SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        Result<SmsSendResult> result = await DispatchAsync(message, cancellationToken);
        if (result.IsFailure)
        {
            LogSmsDispatchFailed(logger, options.Value.Provider, result.Error?.Code, result.Error?.Message);
        }
    }

    public async Task<Result<SmsSendResult>> DispatchAsync(
        SmsMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!BangladeshPhone.TryNormalize(message.PhoneNumber, out string normalizedPhone))
        {
            return Result.Fail<SmsSendResult>(AppError.Validation(
                "Invalid Bangladesh mobile phone number.",
                new Dictionary<string, string[]>
                {
                    [nameof(SmsMessage.PhoneNumber)] = ["A single valid Bangladesh mobile number (013-019) is required."]
                }));
        }

        if (string.IsNullOrWhiteSpace(message.Text))
        {
            return Result.Fail<SmsSendResult>(AppError.Validation(
                "SMS text is required.",
                new Dictionary<string, string[]>
                {
                    [nameof(SmsMessage.Text)] = ["SMS message text cannot be empty."]
                }));
        }

        string configuredName = string.IsNullOrWhiteSpace(options.Value.Provider)
            ? SmsOptions.DefaultProvider
            : options.Value.Provider.Trim();

        ISmsProvider? activeProvider = providers.FirstOrDefault(p =>
            string.Equals(p.ProviderName, configuredName, StringComparison.OrdinalIgnoreCase));

        if (activeProvider is null)
        {
            string registered = string.Join(", ", providers.Select(p => p.ProviderName));
            return Result.Fail<SmsSendResult>(AppError.Unexpected(
                "sms.provider_not_registered",
                $"Configured SMS provider '{configuredName}' is not registered. Available providers: [{registered}]."));
        }

        SmsSendResult sendResult = await activeProvider.SendAsync(
            new SmsSendRequest(normalizedPhone, message.Text.Trim()),
            cancellationToken);

        if (!sendResult.IsSuccess)
        {
            LogSmsDispatchFailed(logger, activeProvider.ProviderName, sendResult.ErrorCode, sendResult.ErrorMessage);
            return Result.Fail<SmsSendResult>(AppError.Unexpected(
                $"sms.gateway_error.{sendResult.ErrorCode ?? "unknown"}",
                sendResult.ErrorMessage ?? "SMS gateway rejected the request."));
        }

        return Result.Ok(sendResult);
    }
}

public static class SmsServiceCollectionExtensions
{
    /// <summary>
    /// Registers an <see cref="ISmsProvider"/> along with an optional auto-logged 3rd-party <see cref="HttpClient"/>.
    /// Future SMS vendors can be added with a single call without modifying existing SMS infrastructure.
    /// </summary>
    public static IServiceCollection AddSmsProvider<TProvider>(
        this IServiceCollection services,
        string? thirdPartyHttpClientName = null,
        Action<IServiceProvider, HttpClient>? configureHttpClient = null)
        where TProvider : class, ISmsProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ISmsProvider, TProvider>();

        if (!string.IsNullOrWhiteSpace(thirdPartyHttpClientName))
        {
            IHttpClientBuilder builder = services.AddThirdPartyHttpClient(thirdPartyHttpClientName);
            if (configureHttpClient is not null)
            {
                builder.ConfigureHttpClient(configureHttpClient);
            }
        }

        return services;
    }
}
