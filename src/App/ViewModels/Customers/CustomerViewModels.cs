using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Customers;

namespace TavoSoft.App.ViewModels.Customers;

public sealed class CustomerIndexViewModel
{
    public int Page { get; init; } = PagedRequest.DefaultPage;
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public bool SortDesc { get; init; }
    public PagedResult<CustomerListItemDto> CustomersPage { get; init; } =
        new([], 0, PagedRequest.DefaultPage, PagedRequest.DefaultPageSize);
    public bool CanToggleStatus { get; init; }
}

public sealed class CustomerDetailViewModel
{
    public required CustomerDetailDto Customer { get; init; }
    public bool CanToggleStatus { get; init; }
}
