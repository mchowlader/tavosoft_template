using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.ViewModels.Roles;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Roles;

namespace TavoSoft.App.Controllers;

public sealed class RolesController : Controller
{
    [HttpGet("/admin/roles")]
    [RequirePermission(RolesPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListRolesHandler listRolesHandler,
        [FromServices] IPermissionService permissionService,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);

        PagedRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Search = search
        };

        Result<PagedResult<RoleListItemDto>> result = await listRolesHandler.HandleAsync(query, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
        }

        RolesIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            RolesPage = result.IsSuccess
                ? result.Value
                : new([], 0, query.Page, query.PageSize),
            CanCreate = perms.Contains(RolesPermissions.Create),
            CanEdit = perms.Contains(RolesPermissions.Edit),
            CanDelete = perms.Contains(RolesPermissions.Delete)
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "roles-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/roles/create")]
    [RequirePermission(RolesPermissions.Create)]
    public IActionResult Create([FromServices] ListPermissionGroupsHandler listPermissionGroupsHandler)
    {
        return View(new RoleCreateViewModel
        {
            PermissionGroups = listPermissionGroupsHandler.Handle()
        });
    }

    [HttpPost("/admin/roles/create")]
    [RequirePermission(RolesPermissions.Create)]
    public async Task<IActionResult> Create(
        [Bind(Prefix = nameof(RoleCreateViewModel.Input))] RoleFormInput input,
        [FromServices] CreateRoleHandler createRoleHandler,
        [FromServices] ListPermissionGroupsHandler listPermissionGroupsHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(new RoleCreateViewModel
            {
                Input = input,
                PermissionGroups = listPermissionGroupsHandler.Handle()
            });
        }

        Result<Guid> result = await createRoleHandler.HandleAsync(
            new CreateRoleRequest
            {
                Name = input.Name,
                Description = input.Description,
                PermissionCodes = input.PermissionCodes
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new RoleCreateViewModel
            {
                Input = input,
                PermissionGroups = listPermissionGroupsHandler.Handle()
            });
        }

        this.SetFlashSuccess($"Role '{input.Name.Trim()}' created.");
        return Redirect("/admin/roles");
    }

    [HttpGet("/admin/roles/{id:guid}")]
    [RequirePermission(RolesPermissions.View)]
    public async Task<IActionResult> ViewRole(
        Guid id,
        [FromServices] GetRoleDetailHandler getRoleDetailHandler,
        [FromServices] ListPermissionGroupsHandler listPermissionGroupsHandler,
        CancellationToken cancellationToken)
    {
        RoleEditViewModel? vm = await LoadEditViewModelAsync(
            id,
            getRoleDetailHandler,
            listPermissionGroupsHandler,
            submittedInput: null,
            cancellationToken);

        return vm is null
            ? NotFound()
            : View("Edit", new RoleEditViewModel
            {
                Role = vm.Role,
                PermissionGroups = vm.PermissionGroups,
                Input = vm.Input,
                IsReadOnly = true
            });
    }

    [HttpGet("/admin/roles/{id:guid}/edit")]
    [RequirePermission(RolesPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [FromServices] GetRoleDetailHandler getRoleDetailHandler,
        [FromServices] ListPermissionGroupsHandler listPermissionGroupsHandler,
        CancellationToken cancellationToken)
    {
        RoleEditViewModel? vm = await LoadEditViewModelAsync(
            id,
            getRoleDetailHandler,
            listPermissionGroupsHandler,
            submittedInput: null,
            cancellationToken);

        return vm is null ? NotFound() : View(vm);
    }

    [HttpPost("/admin/roles/{id:guid}/edit")]
    [RequirePermission(RolesPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [Bind(Prefix = nameof(RoleEditViewModel.Input))] RoleFormInput input,
        [FromServices] GetRoleDetailHandler getRoleDetailHandler,
        [FromServices] ListPermissionGroupsHandler listPermissionGroupsHandler,
        [FromServices] UpdateRoleWithPermissionsHandler updateRoleWithPermissionsHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            RoleEditViewModel? invalidVm = await LoadEditViewModelAsync(
                id,
                getRoleDetailHandler,
                listPermissionGroupsHandler,
                submittedInput: input,
                cancellationToken);

            return invalidVm is null ? NotFound() : View(invalidVm);
        }

        Result result = await updateRoleWithPermissionsHandler.HandleAsync(
            new UpdateRoleRequest
            {
                RoleId = id,
                Name = input.Name,
                Description = input.Description
            },
            new SetRolePermissionsRequest
            {
                RoleId = id,
                PermissionCodes = input.PermissionCodes
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (result.Error!.Kind == ErrorKind.NotFound)
            {
                return NotFound();
            }

            if (result.Error.Kind == ErrorKind.Forbidden)
            {
                this.SetFlashError(result.Error.Message);
                return Redirect($"/admin/roles/{id}/edit");
            }

            ModelState.ApplyAppError(result.Error!);
            RoleEditViewModel? failedVm = await LoadEditViewModelAsync(
                id,
                getRoleDetailHandler,
                listPermissionGroupsHandler,
                submittedInput: input,
                cancellationToken);

            return failedVm is null ? NotFound() : View(failedVm);
        }

        this.SetFlashSuccess("Role details and permissions updated.");
        return Redirect("/admin/roles");
    }

    [HttpPost("/admin/roles/delete")]
    [RequirePermission(RolesPermissions.Delete)]
    public async Task<IActionResult> Delete(
        [FromForm] Guid roleId,
        [FromServices] DeleteRoleHandler deleteRoleHandler,
        CancellationToken cancellationToken)
    {
        Result result = await deleteRoleHandler.HandleAsync(roleId, cancellationToken);
        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            this.SetFlashSuccess("Role deleted.");
        }

        return Redirect("/admin/roles");
    }

    private static async Task<RoleEditViewModel?> LoadEditViewModelAsync(
        Guid id,
        GetRoleDetailHandler getRoleDetailHandler,
        ListPermissionGroupsHandler listPermissionGroupsHandler,
        RoleFormInput? submittedInput,
        CancellationToken cancellationToken)
    {
        Result<RoleDetailDto> detailResult = await getRoleDetailHandler.HandleAsync(id, cancellationToken);
        if (detailResult.IsFailure)
        {
            return null;
        }

        RoleFormInput input = submittedInput ?? new RoleFormInput
        {
            Name = detailResult.Value.Name,
            Description = detailResult.Value.Description,
            PermissionCodes = detailResult.Value.PermissionCodes.ToList()
        };

        return new RoleEditViewModel
        {
            Role = detailResult.Value,
            PermissionGroups = listPermissionGroupsHandler.Handle(),
            Input = input
        };
    }
}
