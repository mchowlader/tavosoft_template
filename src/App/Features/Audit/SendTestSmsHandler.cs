using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.Contracts.Common.Formatting;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class SendTestSmsHandler(
    ISmsGateway smsGateway,
    IAuditWriter auditWriter)
{
    public async Task<Result<SmsSendResult>> HandleAsync(
        SendTestSmsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<SmsSendResult>(AppError.Validation(errors));
        }

        if (!BangladeshPhone.TryNormalize(request.PhoneNumber, out string normalizedPhone))
        {
            return Result.Fail<SmsSendResult>(AppError.Validation(
                "Invalid Bangladesh mobile phone number.",
                new Dictionary<string, string[]>
                {
                    [nameof(SendTestSmsRequest.PhoneNumber)] = ["Enter a valid Bangladesh mobile number (e.g. 01712345678 or 8801712345678)."]
                }));
        }

        Result<SmsSendResult> dispatchResult = await smsGateway.DispatchAsync(
            new SmsMessage(normalizedPhone, request.Message.Trim()),
            cancellationToken);

        string summary = dispatchResult.IsSuccess
            ? $"Sent test SMS via '{dispatchResult.Value.ProviderName}' to {normalizedPhone} (Ref: {dispatchResult.Value.ExternalReferenceId ?? "-"})."
            : $"Test SMS failed via configured SMS provider for {normalizedPhone}: {dispatchResult.Error?.Message}";

        await auditWriter.WriteAsync(
            action: "sms.test_send",
            entityType: "SmsGateway",
            entityId: normalizedPhone,
            summary: summary,
            metadata: new
            {
                Recipient = normalizedPhone,
                Success = dispatchResult.IsSuccess,
                ReferenceId = dispatchResult.IsSuccess ? dispatchResult.Value.ExternalReferenceId : null,
                ErrorCode = dispatchResult.IsFailure ? dispatchResult.Error?.Code : null
            },
            cancellationToken: cancellationToken);

        return dispatchResult;
    }
}
