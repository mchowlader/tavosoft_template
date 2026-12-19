using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data.Configurations;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class ThirdPartyApiAndSmsUnitTests
{
    [Fact]
    public void PayloadSanitizer_RedactsSecretsAcrossUrlHeadersFormAndJson_WhilePreservingBusinessFields()
    {
        string sanitizedUrl = ThirdPartyPayloadSanitizer.SanitizeEndpoint(
            "https://api.sms.net.bd/sendsms?api_key=LIVE_SECRET_KEY&to=8801800000000&token=abc");
        Assert.DoesNotContain("LIVE_SECRET_KEY", sanitizedUrl, StringComparison.Ordinal);
        Assert.Contains("api_key=[REDACTED]", sanitizedUrl, StringComparison.Ordinal);
        Assert.Contains("token=[REDACTED]", sanitizedUrl, StringComparison.Ordinal);
        Assert.Contains("to=8801800000000", sanitizedUrl, StringComparison.Ordinal);

        string? sanitizedHeaders = ThirdPartyPayloadSanitizer.SanitizeRawHeadersText(
            "Authorization: Bearer super-secret-jwt\r\nX-Api-Key: secret-123\r\nContent-Type: application/x-www-form-urlencoded");
        Assert.NotNull(sanitizedHeaders);
        Assert.DoesNotContain("super-secret-jwt", sanitizedHeaders, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-123", sanitizedHeaders, StringComparison.Ordinal);
        Assert.Contains("Authorization: [REDACTED]", sanitizedHeaders, StringComparison.Ordinal);
        Assert.Contains("Content-Type: application/x-www-form-urlencoded", sanitizedHeaders, StringComparison.Ordinal);

        string? sanitizedForm = ThirdPartyPayloadSanitizer.SanitizePayload(
            "api_key=Q7Leuy2tlJnL9r6z9CmbPoOG9w3I4eQn7CTOXC5m&to=8801800000000&msg=Your+OTP+is+482910",
            "application/x-www-form-urlencoded");
        Assert.NotNull(sanitizedForm);
        Assert.DoesNotContain("Q7Leuy2tlJnL9r6z9CmbPoOG9w3I4eQn7CTOXC5m", sanitizedForm, StringComparison.Ordinal);
        Assert.Contains("api_key=[REDACTED]", sanitizedForm, StringComparison.Ordinal);
        Assert.Contains("to=8801800000000", sanitizedForm, StringComparison.Ordinal);
        Assert.Contains("482910", sanitizedForm, StringComparison.Ordinal);

        string? sanitizedJson = ThirdPartyPayloadSanitizer.SanitizePayload(
            """{"api_key":"secret-key","nested":{"client_secret":"top-secret","recipient":"8801712345678"}}""",
            "application/json");
        Assert.NotNull(sanitizedJson);
        Assert.DoesNotContain("secret-key", sanitizedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("top-secret", sanitizedJson, StringComparison.Ordinal);
        Assert.Contains("8801712345678", sanitizedJson, StringComparison.Ordinal);

        string hugeBody = new('A', ThirdPartyApiLogConfig.MaxPayloadLength + 2000);
        string? truncated = ThirdPartyPayloadSanitizer.SanitizePayload(hugeBody, "text/plain");
        Assert.NotNull(truncated);
        Assert.Equal(ThirdPartyApiLogConfig.MaxPayloadLength, truncated.Length);
        Assert.EndsWith("...[TRUNCATED]", truncated, StringComparison.Ordinal);
    }

    [Fact]
    public void SmsNetBdParser_HandlesHttp200BusinessErrorsAndTransientCodesAccurately()
    {
        var ok = SmsNetBdProvider.ParseSendResponse(
            200,
            """{"error":0,"msg":"Request successfully submitted","data":{"request_id":904512}}""");
        Assert.True(ok.IsSuccess);
        Assert.Equal("904512", ok.ExternalReferenceId);
        Assert.Null(ok.ErrorCode);
        Assert.False(ok.IsTransient);

        var trialRestricted = SmsNetBdProvider.ParseSendResponse(
            200,
            """{"error":421,"msg":"You can only send sms to your registered phone number until first balance recharge"}""");
        Assert.False(trialRestricted.IsSuccess);
        Assert.Equal("421", trialRestricted.ErrorCode);
        Assert.False(trialRestricted.IsTransient);

        var lowBalance = SmsNetBdProvider.ParseSendResponse(
            200,
            """{"error":417,"msg":"Insufficient balance"}""");
        Assert.False(lowBalance.IsSuccess);
        Assert.Equal("417", lowBalance.ErrorCode);
        Assert.False(lowBalance.IsTransient);

        var serverTransient = SmsNetBdProvider.ParseSendResponse(
            200,
            """{"error":409,"msg":"Unknown error occurred on Server end."}""");
        Assert.False(serverTransient.IsSuccess);
        Assert.Equal("409", serverTransient.ErrorCode);
        Assert.True(serverTransient.IsTransient);
    }

    [Fact]
    public async Task SmsDispatcher_BlocksCommaBulkInjection_NormalizesBengaliPhone_AndSupportsPluggableVendor()
    {
        StubCustomVendorSmsProvider customVendor = new();
        SmsDispatcher dispatcher = new(
            [customVendor],
            Options.Create(new SmsOptions { Provider = "CustomVendor" }),
            NullLogger<SmsDispatcher>.Instance);

        // Comma-separated numbers MUST be rejected before reaching any provider
        Result<SmsSendResult> bulkAttempt = await dispatcher.DispatchAsync(
            new SmsMessage("01712345678,01812345678", "Bulk attack"));
        Assert.True(bulkAttempt.IsFailure);
        Assert.Equal(ErrorKind.Validation, bulkAttempt.Error!.Kind);
        Assert.Null(customVendor.LastRequest);

        // Bengali digits normalize cleanly to single E.164 +8801XXXXXXXXX and route to active custom ISmsProvider
        Result<SmsSendResult> validRes = await dispatcher.DispatchAsync(
            new SmsMessage("০১৭১২-৩৪৫৬৭৮", "আপনার ওটিপি ৪৮২৯১০"));
        Assert.True(validRes.IsSuccess);
        Assert.Equal("custom-ref-001", validRes.Value.ExternalReferenceId);
        Assert.NotNull(customVendor.LastRequest);
        Assert.Equal("+8801712345678", customVendor.LastRequest.NormalizedE164Phone);
    }

    private sealed class StubCustomVendorSmsProvider : ISmsProvider
    {
        public string ProviderName => "CustomVendor";
        public SmsSendRequest? LastRequest { get; private set; }

        public Task<SmsSendResult> SendAsync(SmsSendRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(new SmsSendResult(
                IsSuccess: true,
                ProviderName: ProviderName,
                ExternalReferenceId: "custom-ref-001"));
        }
    }
}
