using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Storage;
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
                CopyrightText = dto.CopyrightText,
                AllowPublicRegistration = dto.AllowPublicRegistration,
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
        [FromServices] IFileStorage fileStorage,
        [FromServices] UpdateSiteSettingsHandler updateHandler,
        CancellationToken cancellationToken)
    {
        SiteSettingsDto current = await getHandler.HandleAsync(cancellationToken);

        if (!ModelState.IsValid)
        {
            input.LogoPath = current.LogoPath;
            ModelState.Remove("Input.LogoPath");
            return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
        }

        string? newUploadedLogoPath = null;
        if (input.LogoFile is not null && (input.LogoFile.Length > 0 || !string.IsNullOrWhiteSpace(input.LogoFile.FileName)))
        {
            await using Stream logoStream = input.LogoFile.OpenReadStream();
            Result<StoredFileResult> uploadResult = await fileStorage.SaveAsync(
                new SaveFileRequest(
                    Content: logoStream,
                    FileName: input.LogoFile.FileName,
                    Category: "branding",
                    Visibility: StorageVisibility.Public,
                    Preset: FileValidationPreset.Image,
                    ErrorFieldName: "LogoFile",
                    FileNamePrefix: "logo",
                    ClassifyImageOrientation: true),
                cancellationToken);
            if (uploadResult.IsFailure)
            {
                input.LogoPath = current.LogoPath;
                ModelState.Remove("Input.LogoPath");
                ModelState.ApplyAppError(uploadResult.Error!, fieldPrefix: nameof(SiteSettingsViewModel.Input));
                return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
            }

            newUploadedLogoPath = uploadResult.Value.PublicUrl;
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
                CopyrightText = input.CopyrightText,
                AllowPublicRegistration = input.AllowPublicRegistration,
                LogoPath = newUploadedLogoPath,
                RowVersion = input.RowVersion
            },
            cancellationToken);

        if (result.IsFailure)
        {
            if (newUploadedLogoPath is not null)
            {
                fileStorage.DeleteIfExists(newUploadedLogoPath, StorageVisibility.Public);
            }

            SiteSettingsDto latest = await getHandler.HandleAsync(cancellationToken);
            input.LogoPath = latest.LogoPath;
            ModelState.Remove("Input.LogoPath");
            ModelState.ApplyAppError(result.Error!);
            return View("Index", new SiteSettingsViewModel { CanEdit = true, Input = input });
        }

        if (newUploadedLogoPath is not null
            && !string.Equals(current.LogoPath, newUploadedLogoPath, StringComparison.OrdinalIgnoreCase))
        {
            fileStorage.DeleteIfExists(current.LogoPath, StorageVisibility.Public);
        }

        this.SetFlashSuccess("Site and contact settings updated.");
        return Redirect("/admin/settings");
    }

    [HttpPost("/admin/settings/remove-logo")]
    [RequirePermission(SettingsPermissions.Edit)]
    public async Task<IActionResult> RemoveLogo(
        [FromForm] uint rowVersion,
        [FromServices] RemoveSiteLogoHandler removeHandler,
        [FromServices] IFileStorage fileStorage,
        CancellationToken cancellationToken)
    {
        Result<string?> result = await removeHandler.HandleAsync(
            new RemoveSiteLogoRequest { RowVersion = rowVersion },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
            return Redirect("/admin/settings");
        }

        if (!string.IsNullOrWhiteSpace(result.Value))
        {
            fileStorage.DeleteIfExists(result.Value, StorageVisibility.Public);
        }

        this.SetFlashSuccess("Brand logo removed.");
        return Redirect("/admin/settings");
    }
}
