using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.ViewModels.Audit;

public sealed class AuditIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? ActionFilter { get; init; }
    public string? EntityType { get; init; }
    public string? ClientIp { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public PagedResult<AuditLogItemDto> AuditPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
}

public sealed class ErrorLogsIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? RequestId { get; init; }
    public string? PathContains { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public PagedResult<ErrorLogItemDto> ErrorPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
}

public sealed class ThirdPartyApiLogsIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? ApiName { get; init; }
    public string? Direction { get; init; }
    public bool? IsSuccess { get; init; }
    public string? Search { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public bool CanSendTestSms { get; init; }
    public string ActiveSmsProvider { get; init; } = "Database";
    public PagedResult<ThirdPartyApiLogItemDto> LogPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
}

public sealed class TestSmsFormViewModel
{
    public string ActiveSmsProvider { get; init; } = "Database";
    public TestSmsFormInput Input { get; init; } = new();
}

public sealed class TestSmsFormInput
{
    [Required(ErrorMessage = "RecipientPhoneRequired")]
    [StringLength(24)]
    public string PhoneNumber { get; init; } = string.Empty;

    [Required(ErrorMessage = "SmsMessageRequired")]
    [StringLength(480, MinimumLength = 2)]
    public string Message { get; init; } = string.Empty;
}
