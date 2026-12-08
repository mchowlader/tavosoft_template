using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Roles;
using TavoSoft.App.Features.Staff;
using TavoSoft.App.ViewModels.Staff;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Roles;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Controllers;

public sealed class StaffController : Controller
{
    [HttpGet("/admin/staff")]
    [RequirePermission(StaffPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListStaffHandler listStaffHandler,
        [FromServices] IPermissionService permissionService,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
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

        Result<PagedResult<StaffListItemDto>> result = await listStaffHandler.HandleAsync(query, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
        }

        StaffIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            SortBy = sortBy,
            SortDesc = sortDesc,
            StaffPage = result.IsSuccess
                ? result.Value
                : new([], 0, query.Page, query.PageSize),
            CanCreate = perms.Contains(StaffPermissions.Create),
            CanEdit = perms.Contains(StaffPermissions.Edit),
            CanAssignRoles = perms.Contains(StaffPermissions.AssignRoles),
            CanToggleStatus = perms.Contains(StaffPermissions.Disable)
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "staff-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/staff/invite")]
    [RequirePermission(StaffPermissions.Create)]
    public async Task<IActionResult> Invite(
        [FromServices] IPermissionService permissionService,
        [FromServices] ListRolesHandler listRolesHandler,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        StaffInviteViewModel vm = await BuildInviteViewModelAsync(
            actorId,
            input: null,
            permissionService,
            listRolesHandler,
            cancellationToken);
        return Request.IsHtmxRequest() ? PartialView("_InviteForm", vm) : View(vm);
    }

    [HttpPost("/admin/staff/invite")]
    [RequirePermission(StaffPermissions.Create)]
    public async Task<IActionResult> Invite(
        [Bind(Prefix = nameof(StaffInviteViewModel.Input))] InviteInput input,
        [FromServices] IPermissionService permissionService,
        [FromServices] InviteStaffHandler inviteStaffHandler,
        [FromServices] ListRolesHandler listRolesHandler,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        if (!ModelState.IsValid)
        {
            StaffInviteViewModel invalidVm = await BuildInviteViewModelAsync(
                actorId,
                input,
                permissionService,
                listRolesHandler,
                cancellationToken);
            return Request.IsHtmxRequest() ? PartialView("_InviteForm", invalidVm) : View(invalidVm);
        }

        Result<StaffInviteResultDto> result = await inviteStaffHandler.HandleAsync(
            actorId,
            new InviteStaffRequest
            {
                FullName = input.FullName,
                Email = input.Email,
                RoleIds = input.RoleIds
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (string.Equals(result.Error!.Code, "email.delivery_failed", StringComparison.Ordinal))
            {
                this.SetFlashError(result.Error.Message);
                if (Request.IsHtmxRequest())
                {
                    Response.TriggerModalCloseAndRedirect("/admin/staff");
                    return new EmptyResult();
                }

                return Redirect("/admin/staff");
            }

            ModelState.ApplyAppError(result.Error);
            StaffInviteViewModel failedVm = await BuildInviteViewModelAsync(
                actorId,
                input,
                permissionService,
                listRolesHandler,
                cancellationToken);
            return Request.IsHtmxRequest() ? PartialView("_InviteForm", failedVm) : View(failedVm);
        }

        this.SetFlashSuccess($"Invitation sent to {result.Value.Email}.");
        if (Request.IsHtmxRequest())
        {
            Response.TriggerModalCloseAndRedirect("/admin/staff");
            return new EmptyResult();
        }

        return Redirect("/admin/staff");
    }

    [HttpPost("/admin/staff/resend-invite")]
    [RequirePermission(StaffPermissions.Create)]
    public async Task<IActionResult> ResendInvite(
        [FromForm] Guid staffUserId,
        [FromServices] ResendStaffInviteHandler resendInviteHandler,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        Result<StaffInviteResultDto> result = await resendInviteHandler.HandleAsync(
            actorId,
            new ResendStaffInviteRequest { StaffUserId = staffUserId },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            this.SetFlashSuccess($"A new invitation has been sent to {result.Value.Email}.");
        }

        return Redirect("/admin/staff");
    }

    [HttpGet("/admin/staff/{id:guid}/edit")]
    [RequirePermission(StaffPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [FromServices] GetStaffDetailHandler getStaffDetailHandler,
        CancellationToken cancellationToken)
    {
        Result<StaffDetailDto> staffResult = await getStaffDetailHandler.HandleAsync(id, cancellationToken);
        if (staffResult.IsFailure)
        {
            return NotFound();
        }

        StaffEditViewModel vm = new()
        {
            Staff = staffResult.Value,
            Input = new StaffEditInput
            {
                FullName = staffResult.Value.FullName,
                PhoneNumber = staffResult.Value.PhoneNumber
            }
        };

        return Request.IsHtmxRequest() ? PartialView("_EditForm", vm) : View(vm);
    }

    [HttpPost("/admin/staff/{id:guid}/edit")]
    [RequirePermission(StaffPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [Bind(Prefix = nameof(StaffEditViewModel.Input))] StaffEditInput input,
        [FromServices] GetStaffDetailHandler getStaffDetailHandler,
        [FromServices] UpdateStaffHandler updateStaffHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            Result<StaffDetailDto> detail = await getStaffDetailHandler.HandleAsync(id, cancellationToken);
            if (detail.IsFailure)
            {
                return NotFound();
            }

            StaffEditViewModel invalidVm = new() { Staff = detail.Value, Input = input };
            return Request.IsHtmxRequest() ? PartialView("_EditForm", invalidVm) : View(invalidVm);
        }

        Guid actorId = User.GetCurrentUserId();
        Result result = await updateStaffHandler.HandleAsync(
            actorId,
            new UpdateStaffRequest
            {
                StaffUserId = id,
                FullName = input.FullName,
                PhoneNumber = input.PhoneNumber
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (result.Error!.Kind == ErrorKind.NotFound)
            {
                return NotFound();
            }

            ModelState.ApplyAppError(result.Error);
            Result<StaffDetailDto> detail = await getStaffDetailHandler.HandleAsync(id, cancellationToken);
            StaffEditViewModel failedVm = new()
            {
                Staff = detail.IsSuccess ? detail.Value : null,
                Input = input
            };
            return Request.IsHtmxRequest() ? PartialView("_EditForm", failedVm) : View(failedVm);
        }

        this.SetFlashSuccess("Staff details updated.");
        if (Request.IsHtmxRequest())
        {
            Response.TriggerModalCloseAndRedirect("/admin/staff");
            return new EmptyResult();
        }

        return Redirect("/admin/staff");
    }

    [HttpGet("/admin/staff/{id:guid}/roles")]
    [RequirePermission(StaffPermissions.AssignRoles)]
    public async Task<IActionResult> AssignRoles(
        Guid id,
        [FromServices] GetStaffDetailHandler getStaffDetailHandler,
        [FromServices] ListRolesHandler listRolesHandler,
        CancellationToken cancellationToken)
    {
        StaffAssignRolesViewModel? vm = await LoadAssignRolesViewModelAsync(
            id,
            getStaffDetailHandler,
            listRolesHandler,
            submittedSelection: null,
            cancellationToken);

        return vm is null ? NotFound() : View(vm);
    }

    [HttpPost("/admin/staff/{id:guid}/roles")]
    [RequirePermission(StaffPermissions.AssignRoles)]
    public async Task<IActionResult> AssignRoles(
        Guid id,
        [FromForm] List<Guid>? selectedRoleIds,
        [FromServices] GetStaffDetailHandler getStaffDetailHandler,
        [FromServices] ListRolesHandler listRolesHandler,
        [FromServices] UpdateStaffRolesHandler updateStaffRolesHandler,
        CancellationToken cancellationToken)
    {
        List<Guid> normalizedSelection = selectedRoleIds ?? [];
        Guid actorId = User.GetCurrentUserId();

        Result result = await updateStaffRolesHandler.HandleAsync(
            actorId,
            new UpdateStaffRolesRequest
            {
                StaffUserId = id,
                RoleIds = normalizedSelection
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            if (result.Error!.FieldErrors is { Count: > 0 }
                && result.Error.FieldErrors.TryGetValue(nameof(UpdateStaffRolesRequest.RoleIds), out string[]? roleErrors))
            {
                foreach (string msg in roleErrors)
                {
                    ModelState.AddModelError(nameof(StaffAssignRolesViewModel.SelectedRoleIds), msg);
                }
            }

            StaffAssignRolesViewModel? vm = await LoadAssignRolesViewModelAsync(
                id,
                getStaffDetailHandler,
                listRolesHandler,
                submittedSelection: normalizedSelection,
                cancellationToken);

            return vm is null ? NotFound() : View(vm);
        }

        this.SetFlashSuccess("Staff role assignments updated.");
        return Redirect("/admin/staff");
    }

    [HttpPost("/admin/staff/toggle-status")]
    [RequirePermission(StaffPermissions.Disable)]
    public async Task<IActionResult> ToggleStatus(
        [FromForm] Guid staffUserId,
        [FromForm] bool isActive,
        [FromServices] ToggleStaffStatusHandler toggleStaffStatusHandler,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        Result result = await toggleStaffStatusHandler.HandleAsync(
            actorId,
            new ToggleStaffStatusRequest
            {
                StaffUserId = staffUserId,
                IsActive = isActive
            },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            this.SetFlashSuccess(isActive ? "Staff account enabled." : "Staff account disabled and active sessions revoked.");
        }

        return Redirect("/admin/staff");
    }

    [HttpGet("/staff/accept-invite")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Staff onboarding password setup via single-use invitation token.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public IActionResult AcceptInvite([FromQuery] string? token = null)
    {
        AcceptInviteInput input = new();
        if (!string.IsNullOrWhiteSpace(token))
        {
            input.Token = token.Trim();
        }

        return View(new AcceptInviteViewModel { Input = input });
    }

    [HttpPost("/staff/accept-invite")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Staff onboarding password setup via single-use invitation token.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> AcceptInvite(
        [Bind(Prefix = nameof(AcceptInviteViewModel.Input))] AcceptInviteInput input,
        [FromServices] AcceptStaffInviteHandler acceptInviteHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(new AcceptInviteViewModel { Input = input });
        }

        Result<Guid> result = await acceptInviteHandler.HandleAsync(
            new AcceptStaffInviteRequest
            {
                Token = input.Token,
                Password = input.Password
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new AcceptInviteViewModel { Input = input });
        }

        this.SetFlashSuccess("Invitation accepted. Please sign in to continue.");
        return Redirect("/login");
    }

    private static async Task<StaffInviteViewModel> BuildInviteViewModelAsync(
        Guid actorId,
        InviteInput? input,
        IPermissionService permissionService,
        ListRolesHandler listRolesHandler,
        CancellationToken cancellationToken)
    {
        bool canAssignRoles = await permissionService.HasPermissionAsync(
            actorId,
            StaffPermissions.AssignRoles,
            cancellationToken);

        IReadOnlyList<RoleListItemDto> roles = canAssignRoles
            ? await LoadRolesAsync(listRolesHandler, cancellationToken)
            : [];

        return new StaffInviteViewModel
        {
            Input = input ?? new(),
            AvailableRoles = roles,
            CanAssignRoles = canAssignRoles
        };
    }

    private static async Task<IReadOnlyList<RoleListItemDto>> LoadRolesAsync(
        ListRolesHandler listRolesHandler,
        CancellationToken cancellationToken)
    {
        Result<PagedResult<RoleListItemDto>> rolesResult = await listRolesHandler.HandleAsync(
            new PagedRequest { Page = 1, PageSize = PagedRequest.MaxPageSize },
            cancellationToken);

        return rolesResult.IsSuccess ? rolesResult.Value.Items : [];
    }

    private static async Task<StaffAssignRolesViewModel?> LoadAssignRolesViewModelAsync(
        Guid staffId,
        GetStaffDetailHandler getStaffDetailHandler,
        ListRolesHandler listRolesHandler,
        List<Guid>? submittedSelection,
        CancellationToken cancellationToken)
    {
        Result<StaffDetailDto> staffResult = await getStaffDetailHandler.HandleAsync(staffId, cancellationToken);
        if (staffResult.IsFailure)
        {
            return null;
        }

        IReadOnlyList<RoleListItemDto> roles = await LoadRolesAsync(listRolesHandler, cancellationToken);

        return new StaffAssignRolesViewModel
        {
            Staff = staffResult.Value,
            AllRoles = roles,
            SelectedRoleIds = submittedSelection ?? staffResult.Value.RoleIds.ToList()
        };
    }
}
