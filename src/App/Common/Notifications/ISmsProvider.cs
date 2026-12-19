using TavoSoft.App.Common.Results;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Pre-validated single-recipient SMS payload passed to an <see cref="ISmsProvider"/>.
/// <see cref="NormalizedE164Phone"/> is guaranteed to be a single normalized Bangladesh number (+8801XXXXXXXXX).
/// </summary>
public sealed record SmsSendRequest(
    string NormalizedE164Phone,
    string Text);

public sealed record SmsSendResult(
    bool IsSuccess,
    string ProviderName,
    string? ExternalReferenceId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    bool IsTransientFailure = false);

public sealed record SmsBalanceResult(
    bool IsSuccess,
    string? Balance = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public sealed record SmsDeliveryReportResult(
    bool IsSuccess,
    string? RequestStatus = null,
    string? RequestCharge = null,
    string? RecipientStatus = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

/// <summary>
/// Open-Closed Strategy contract for SMS gateways.
/// To integrate a new SMS vendor, implement this single interface and register it via
/// <c>services.AddSmsProvider&lt;TProvider&gt;("Sms.VendorName")</c>, then set <c>Sms:Provider</c> in configuration.
/// </summary>
public interface ISmsProvider
{
    string ProviderName { get; }

    Task<SmsSendResult> SendAsync(
        SmsSendRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional capability interface for SMS providers that expose balance and delivery-report endpoints.
/// </summary>
public interface ISmsDiagnosticsProvider
{
    Task<SmsBalanceResult> GetBalanceAsync(CancellationToken cancellationToken = default);

    Task<SmsDeliveryReportResult> GetDeliveryReportAsync(
        string externalRequestId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Rich SMS gateway facade returning structured <see cref="Result{T}"/> outcomes while keeping
/// <see cref="ISmsSender"/> backward-compatible across the platform.
/// </summary>
public interface ISmsGateway : ISmsSender
{
    Task<Result<SmsSendResult>> DispatchAsync(
        SmsMessage message,
        CancellationToken cancellationToken = default);
}
