using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Customers;
using TavoSoft.App.ViewModels.Customers;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Customers;

namespace TavoSoft.App.Controllers;

public sealed class CustomersController : Controller
{
    [HttpGet("/admin/customers")]
    [RequirePermission(CustomersPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListCustomersHandler listCustomersHandler,
        [FromServices] IPermissionService permissionService,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        bool sortDesc = false,
        CancellationToken cancellationToken = default)
    {
        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);

        PagedRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Search = search,
            SortBy = sortBy,
            SortDesc = sortDesc
        };

        Result<PagedResult<CustomerListItemDto>> result = await listCustomersHandler.HandleAsync(query, status, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
        }

        CustomerIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            Status = status,
            SortBy = sortBy,
            SortDesc = sortDesc,
            CustomersPage = result.IsSuccess
                ? result.Value
                : new([], 0, query.Page, query.PageSize),
            CanToggleStatus = perms.Contains(CustomersPermissions.Disable)
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "customers-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/customers/{id:guid}")]
    [RequirePermission(CustomersPermissions.View)]
    public async Task<IActionResult> Detail(
        Guid id,
        [FromServices] GetCustomerDetailHandler getDetailHandler,
        [FromServices] IPermissionService permissionService,
        CancellationToken cancellationToken)
    {
        Result<CustomerDetailDto> result = await getDetailHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);

        CustomerDetailViewModel vm = new()
        {
            Customer = result.Value,
            CanToggleStatus = perms.Contains(CustomersPermissions.Disable)
        };

        return Request.IsHtmxRequest() ? PartialView("_Detail", vm) : View(vm);
    }

    [HttpPost("/admin/customers/toggle-status")]
    [RequirePermission(CustomersPermissions.Disable)]
    public async Task<IActionResult> ToggleStatus(
        [FromForm] Guid customerUserId,
        [FromForm] bool isActive,
        [FromServices] ToggleCustomerStatusHandler toggleHandler,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        Result result = await toggleHandler.HandleAsync(
            actorId,
            new ToggleCustomerStatusRequest
            {
                CustomerUserId = customerUserId,
                IsActive = isActive
            },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            this.SetFlashSuccess(isActive ? "Customer account enabled." : "Customer account disabled.");
        }

        return Redirect("/admin/customers");
    }
}
