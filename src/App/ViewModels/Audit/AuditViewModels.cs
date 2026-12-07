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
