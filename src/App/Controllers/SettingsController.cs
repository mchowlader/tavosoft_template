using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Settings;
using TavoSoft.App.ViewModels.Settings;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Controllers;

public sealed class SettingsController : Controller
{
    [HttpGet("/admin/settings")]
    [RequirePermission(SettingsPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] GetSiteSettingsHandler getHandler,
        [FromServices] IPermissionService permissionService,
        CancellationToken cancellationToken)
    {
        Guid actorId = User.GetCurrentUserId();
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(actorId, cancellationToken);
        SiteSettingsDto dto = await getHandler.HandleAsync(cancellationToken);

        SiteSettingsViewModel vm = new()
        {
            CanEdit = perms.Contains(SettingsPermissions.Edit),
            Input = new SiteSettingsInput
            {
                BusinessName = dto.BusinessName,
                Tagline = dto.Tagline,
                WhatsAppNumber = dto.WhatsAppNumber,
                SupportEmail = dto.SupportEmail,
                Address = dto.Address,
                CopyrightText = dto.CopyrightText,
                RowVersion = dto.RowVersion
            }
        };

        return View(vm);
    }

    [HttpPost("/admin/settings")]
    [RequirePermission(SettingsPermissions.Edit)]
    public async Task<IActionResult> Update(
        [Bind(Prefix = nameof(SiteSettingsViewModel.Input))] SiteSettingsInput input,
        [FromServices] UpdateSiteSettingsHandler updateHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
        }

        Result<SiteSettingsDto> result = await updateHandler.HandleAsync(
            new UpdateSiteSettingsRequest
            {
                BusinessName = input.BusinessName,
                Tagline = input.Tagline,
                WhatsAppNumber = input.WhatsAppNumber,
                SupportEmail = input.SupportEmail,
                Address = input.Address,
                CopyrightText = input.CopyrightText,
                RowVersion = input.RowVersion
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
        }

        this.SetFlashSuccess("Site and contact settings updated.");
        return Redirect("/admin/settings");
    }
}
