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
                AboutContent = dto.AboutContent,
                LogoPath = dto.LogoPath,
                RowVersion = dto.RowVersion
            }
        };

        return View(vm);
    }

    [HttpPost("/admin/settings")]
    [RequirePermission(SettingsPermissions.Edit)]
    public async Task<IActionResult> Update(
        [Bind(Prefix = nameof(SiteSettingsViewModel.Input))] SiteSettingsInput input,
        [FromServices] GetSiteSettingsHandler getHandler,
        [FromServices] LogoStorageService logoStorage,
        [FromServices] UpdateSiteSettingsHandler updateHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
        }

        string? logoPath = input.LogoPath;
        if (input.LogoFile is not null && input.LogoFile.Length > 0)
        {
            SiteSettingsDto current = await getHandler.HandleAsync(cancellationToken);
            Result<string> uploadResult = await logoStorage.SaveLogoAsync(input.LogoFile, current.LogoPath, cancellationToken);
            if (uploadResult.IsFailure)
            {
                ModelState.ApplyAppError(uploadResult.Error!, fieldPrefix: nameof(SiteSettingsViewModel.Input));
                return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
            }

            logoPath = uploadResult.Value;
        }

        Result<SiteSettingsDto> result = await updateHandler.HandleAsync(
            new UpdateSiteSettingsRequest
            {
                BusinessName = input.BusinessName,
                Tagline = input.Tagline,
                WhatsAppNumber = input.WhatsAppNumber,
                SupportEmail = input.SupportEmail,
                Address = input.Address,
                AboutContent = input.AboutContent,
                LogoPath = logoPath,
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
