using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Categories;
using TavoSoft.App.ViewModels.Categories;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Categories;

namespace TavoSoft.App.Controllers;

public sealed class CategoriesController : Controller
{
    [HttpGet("/admin/categories")]
    [RequirePermission(CategoriesPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListCategoriesHandler listHandler,
        [FromServices] IPermissionService permissionService,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
        bool? isActive = null,
        string? sortBy = null,
        bool sortDesc = false,
        CancellationToken cancellationToken = default)
    {
        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);

        CategoryQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Search = search,
            IsActive = isActive,
            SortBy = sortBy,
            SortDesc = sortDesc
        };

        PagedResult<CategoryListItemDto> categoriesPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<CategoryListItemDto>> result = await listHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                categoriesPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            }
        }

        CategoriesIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            IsActive = isActive,
            SortBy = sortBy,
            SortDesc = sortDesc,
            CategoriesPage = categoriesPage,
            CanCreate = perms.Contains(CategoriesPermissions.Create),
            CanEdit = perms.Contains(CategoriesPermissions.Edit),
            CanDelete = perms.Contains(CategoriesPermissions.Delete)
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "categories-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/categories/{id:guid}")]
    [RequirePermission(CategoriesPermissions.View)]
    public async Task<IActionResult> Detail(
        Guid id,
        [FromServices] GetCategoryHandler getHandler,
        CancellationToken cancellationToken)
    {
        Result<CategoryDetailDto> result = await getHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        return Request.IsHtmxRequest() ? PartialView("_Detail", result.Value) : View("Detail", result.Value);
    }

    [HttpGet("/admin/categories/create")]
    [RequirePermission(CategoriesPermissions.Create)]
    public IActionResult Create()
    {
        CategoryFormViewModel vm = new() { IsEdit = false };
        return Request.IsHtmxRequest() ? PartialView("_Form", vm) : View("Create", vm);
    }

    [HttpPost("/admin/categories/create")]
    [RequirePermission(CategoriesPermissions.Create)]
    public async Task<IActionResult> Create(
        [Bind(Prefix = nameof(CategoryFormViewModel.Input))] CategoryFormInput input,
        [FromServices] CreateCategoryHandler createHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            CategoryFormViewModel invalidVm = new() { IsEdit = false, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_Form", invalidVm) : View("Create", invalidVm);
        }

        Result<Guid> result = await createHandler.HandleAsync(
            new CreateCategoryRequest
            {
                Name = input.Name,
                Slug = input.Slug,
                Description = input.Description,
                DisplayOrder = input.DisplayOrder,
                IsActive = input.IsActive
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            CategoryFormViewModel failedVm = new() { IsEdit = false, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_Form", failedVm) : View("Create", failedVm);
        }

        this.SetFlashSuccess($"Category '{input.Name.Trim()}' created.");
        if (Request.IsHtmxRequest())
        {
            Response.TriggerModalCloseAndRedirect("/admin/categories");
            return new EmptyResult();
        }

        return Redirect("/admin/categories");
    }

    [HttpGet("/admin/categories/{id:guid}/edit")]
    [RequirePermission(CategoriesPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [FromServices] GetCategoryHandler getHandler,
        CancellationToken cancellationToken)
    {
        Result<CategoryDetailDto> result = await getHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        CategoryFormViewModel vm = new()
        {
            IsEdit = true,
            CategoryId = result.Value.Id,
            Input = new CategoryFormInput
            {
                Name = result.Value.Name,
                Slug = result.Value.Slug,
                Description = result.Value.Description,
                DisplayOrder = result.Value.DisplayOrder,
                IsActive = result.Value.IsActive,
                RowVersion = result.Value.RowVersion
            }
        };

        return Request.IsHtmxRequest() ? PartialView("_Form", vm) : View("Edit", vm);
    }

    [HttpPost("/admin/categories/{id:guid}/edit")]
    [RequirePermission(CategoriesPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [Bind(Prefix = nameof(CategoryFormViewModel.Input))] CategoryFormInput input,
        [FromServices] UpdateCategoryHandler updateHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            CategoryFormViewModel invalidVm = new() { IsEdit = true, CategoryId = id, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_Form", invalidVm) : View("Edit", invalidVm);
        }

        Result<CategoryDetailDto> result = await updateHandler.HandleAsync(
            new UpdateCategoryRequest
            {
                Id = id,
                Name = input.Name,
                Slug = input.Slug,
                Description = input.Description,
                DisplayOrder = input.DisplayOrder,
                IsActive = input.IsActive,
                RowVersion = input.RowVersion
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (result.Error!.Kind == ErrorKind.NotFound)
            {
                return NotFound();
            }

            ModelState.ApplyAppError(result.Error!);
            CategoryFormViewModel failedVm = new() { IsEdit = true, CategoryId = id, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_Form", failedVm) : View("Edit", failedVm);
        }

        this.SetFlashSuccess($"Category '{result.Value.Name}' updated.");
        if (Request.IsHtmxRequest())
        {
            Response.TriggerModalCloseAndRedirect("/admin/categories");
            return new EmptyResult();
        }

        return Redirect("/admin/categories");
    }

    [HttpPost("/admin/categories/delete")]
    [RequirePermission(CategoriesPermissions.Delete)]
    public async Task<IActionResult> Delete(
        [FromForm] Guid id,
        [FromForm] uint rowVersion,
        [FromServices] DeleteCategoryHandler deleteHandler,
        CancellationToken cancellationToken)
    {
        Result result = await deleteHandler.HandleAsync(
            new DeleteCategoryRequest
            {
                Id = id,
                RowVersion = rowVersion
            },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            this.SetFlashSuccess("Category deleted.");
        }

        return Redirect("/admin/categories");
    }
}
