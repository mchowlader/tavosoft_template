using TavoSoft.App.Common.Errors;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class ResultAndClockTests
{
    [Fact]
    public void Result_SuccessAndFailureContractsHold()
    {
        Result<int> ok = Result.Ok(42);
        Assert.True(ok.IsSuccess);
        Assert.False(ok.IsFailure);
        Assert.Equal(42, ok.Value);
        Assert.Null(ok.Error);

        Result<int> failed = Result.Fail<int>(AppError.NotFound("item.not_found", "Item not found."));
        Assert.False(failed.IsSuccess);
        Assert.True(failed.IsFailure);
        Assert.Equal(ErrorKind.NotFound, failed.Error?.Kind);
        Assert.Throws<InvalidOperationException>(() => _ = failed.Value);
    }

    [Fact]
    public void DhakaTime_ConvertsUtcToUtcPlus6()
    {
        DateTimeOffset utc = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        DateTimeOffset dhaka = DhakaTime.FromUtc(utc);

        Assert.Equal(TimeSpan.FromHours(6), dhaka.Offset);
        Assert.Equal(18, dhaka.Hour);
        Assert.Equal("06 Dec 2026, 06:00 PM", DhakaTime.FormatDisplay(utc));
    }

    [Fact]
    public void GlobalExceptionHandler_RedactsCompoundPrefixedAndNestedSecretsInQueryStrings()
    {
        string raw = "?page=2&inviteToken=INV_999&Input.Password=MyPass123&api-key=DASH_SECRET&%20token=SPACE_SECRET"
            + "&returnUrl=%2Fstaff%2Faccept-invite%3Ftoken%3DNESTED_SECRET_999%26tab%3D1"
            + "&return_url=%2Fstaff%2Faccept%3Ftoken%3DLEAKED_1"
            + "&Input.ReturnUrl=%2Fstaff%2Faccept%3Ftoken%3DLEAKED_2"
            + "&redirect-url=%2Freset%3Fcode%3DLEAKED_3"
            + "&search=demo";

        string? redacted = GlobalExceptionHandler.RedactQueryString(raw);

        Assert.NotNull(redacted);
        Assert.Contains("page=2", redacted, StringComparison.Ordinal);
        Assert.Contains("search=demo", redacted, StringComparison.Ordinal);
        Assert.Contains("tab=1", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("INV_999", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("MyPass123", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("DASH_SECRET", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("SPACE_SECRET", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("NESTED_SECRET_999", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("LEAKED_1", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("LEAKED_2", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("LEAKED_3", redacted, StringComparison.Ordinal);
    }
}
