using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Storage;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.About;
using TavoSoft.App.ViewModels.About;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.About;

namespace TavoSoft.App.Controllers;

public sealed class AboutAdminController : Controller
{
    [HttpGet("/admin/about")]
    [RequirePermission(AboutPermissions.View)]
    public async Task<IActionResult> Index(
        [FromServices] ListAboutSectionsHandler listHandler,
        [FromServices] IPermissionService permissionService,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        IReadOnlySet<string> perms = await permissionService.GetEffectivePermissionsAsync(User.GetCurrentUserId(), cancellationToken);

        AboutSectionQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Search = search
        };

        PagedResult<AboutSectionListItemDto> sectionsPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<AboutSectionListItemDto>> result = await listHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                sectionsPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            }
        }

        AboutAdminIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            SectionsPage = sectionsPage,
            CanCreate = perms.Contains(AboutPermissions.Create),
            CanEdit = perms.Contains(AboutPermissions.Edit),
            CanDelete = perms.Contains(AboutPermissions.Delete)
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "about-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View(vm);
    }

    [HttpGet("/admin/about/create")]
    [RequirePermission(AboutPermissions.Create)]
    public IActionResult Create() => View("Create", new AboutSectionFormViewModel { IsEdit = false });

    [HttpPost("/admin/about/create")]
    [RequirePermission(AboutPermissions.Create)]
    public async Task<IActionResult> Create(
        [Bind(Prefix = nameof(AboutSectionFormViewModel.Input))] AboutSectionFormInput input,
        [FromServices] IFileStorage fileStorage,
        [FromServices] CreateAboutSectionHandler createHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Create", new AboutSectionFormViewModel { IsEdit = false, Input = input });
        }

        string? uploadedPath = null;
        if (input.ImageFile is not null && (input.ImageFile.Length > 0 || !string.IsNullOrWhiteSpace(input.ImageFile.FileName)))
        {
            await using Stream imageStream = input.ImageFile.OpenReadStream();
            Result<StoredFileResult> upload = await fileStorage.SaveAsync(
                new SaveFileRequest(
                    Content: imageStream,
                    FileName: input.ImageFile.FileName,
                    Category: "about",
                    Visibility: StorageVisibility.Public,
                    Preset: FileValidationPreset.Image,
                    ErrorFieldName: "ImageFile",
                    FileNamePrefix: "about"),
                cancellationToken);
            if (upload.IsFailure)
            {
                ModelState.ApplyAppError(upload.Error!, fieldPrefix: nameof(AboutSectionFormViewModel.Input));
                return View("Create", new AboutSectionFormViewModel { IsEdit = false, Input = input });
            }

            uploadedPath = upload.Value.PublicUrl;
        }

        Result<Guid> result = await createHandler.HandleAsync(
            new CreateAboutSectionRequest
            {
                Title = input.Title,
                Badge = input.Badge,
                Body = input.Body,
                ImagePath = uploadedPath,
                ImageAlignment = input.ImageAlignment,
                DisplayOrder = input.DisplayOrder,
                IsActive = input.IsActive
            },
            cancellationToken);

        if (result.IsFailure)
        {
            fileStorage.DeleteIfExists(uploadedPath, StorageVisibility.Public);
            ModelState.ApplyAppError(result.Error!);
            return View("Create", new AboutSectionFormViewModel { IsEdit = false, Input = input });
        }

        this.SetFlashSuccess($"About section '{input.Title.Trim()}' created.");
        return Redirect("/admin/about");
    }

    [HttpGet("/admin/about/{id:guid}/edit")]
    [RequirePermission(AboutPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [FromServices] GetAboutSectionHandler getHandler,
        CancellationToken cancellationToken)
    {
        Result<AboutSectionDetailDto> result = await getHandler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return NotFound();
        }

        AboutSectionDetailDto d = result.Value;
        return View("Edit", new AboutSectionFormViewModel
        {
            IsEdit = true,
            SectionId = d.Id,
            CurrentImagePath = d.ImagePath,
            Input = new AboutSectionFormInput
            {
                Title = d.Title,
                Badge = d.Badge,
                Body = d.Body,
                ImageAlignment = d.ImageAlignment,
                DisplayOrder = d.DisplayOrder,
                IsActive = d.IsActive,
                RowVersion = d.RowVersion
            }
        });
    }

    [HttpPost("/admin/about/{id:guid}/edit")]
    [RequirePermission(AboutPermissions.Edit)]
    public async Task<IActionResult> Edit(
        Guid id,
        [Bind(Prefix = nameof(AboutSectionFormViewModel.Input))] AboutSectionFormInput input,
        [FromServices] GetAboutSectionHandler getHandler,
        [FromServices] IFileStorage fileStorage,
        [FromServices] UpdateAboutSectionHandler updateHandler,
        CancellationToken cancellationToken)
    {
        Result<AboutSectionDetailDto> current = await getHandler.HandleAsync(id, cancellationToken);
        if (current.IsFailure)
        {
            return NotFound();
        }

        AboutSectionFormViewModel Failed() => new()
        {
            IsEdit = true,
            SectionId = id,
            CurrentImagePath = current.Value.ImagePath,
            Input = input
        };

        if (!ModelState.IsValid)
        {
            return View("Edit", Failed());
        }

        string? uploadedPath = null;
        if (input.ImageFile is not null && (input.ImageFile.Length > 0 || !string.IsNullOrWhiteSpace(input.ImageFile.FileName)))
        {
            await using Stream imageStream = input.ImageFile.OpenReadStream();
            Result<StoredFileResult> upload = await fileStorage.SaveAsync(
                new SaveFileRequest(
                    Content: imageStream,
                    FileName: input.ImageFile.FileName,
                    Category: "about",
                    Visibility: StorageVisibility.Public,
                    Preset: FileValidationPreset.Image,
                    ErrorFieldName: "ImageFile",
                    FileNamePrefix: "about"),
                cancellationToken);
            if (upload.IsFailure)
            {
                ModelState.ApplyAppError(upload.Error!, fieldPrefix: nameof(AboutSectionFormViewModel.Input));
                return View("Edit", Failed());
            }

            uploadedPath = upload.Value.PublicUrl;
        }

        Result<UpdateAboutSectionResult> result = await updateHandler.HandleAsync(
            new UpdateAboutSectionRequest
            {
                Id = id,
                Title = input.Title,
                Badge = input.Badge,
                Body = input.Body,
                ImagePath = uploadedPath,
                ImageAlignment = input.ImageAlignment,
                DisplayOrder = input.DisplayOrder,
                IsActive = input.IsActive,
                RemoveImage = input.RemoveImage,
                RowVersion = input.RowVersion
            },
            cancellationToken);

        if (result.IsFailure)
        {
            fileStorage.DeleteIfExists(uploadedPath, StorageVisibility.Public);
            if (result.Error!.Kind == ErrorKind.NotFound)
            {
                return NotFound();
            }

            ModelState.ApplyAppError(result.Error!);
            return View("Edit", Failed());
        }

        fileStorage.DeleteIfExists(result.Value.ReplacedOrRemovedImagePath, StorageVisibility.Public);

        this.SetFlashSuccess($"About section '{result.Value.Section.Title}' updated.");
        return Redirect("/admin/about");
    }

    [HttpPost("/admin/about/delete")]
    [RequirePermission(AboutPermissions.Delete)]
    public async Task<IActionResult> Delete(
        [FromForm] Guid id,
        [FromForm] uint rowVersion,
        [FromServices] IFileStorage fileStorage,
        [FromServices] DeleteAboutSectionHandler deleteHandler,
        CancellationToken cancellationToken)
    {
        Result<string?> result = await deleteHandler.HandleAsync(
            new DeleteAboutSectionRequest { Id = id, RowVersion = rowVersion },
            cancellationToken);

        if (result.IsFailure)
        {
            this.SetFlashError(result.Error!.Message);
        }
        else
        {
            fileStorage.DeleteIfExists(result.Value, StorageVisibility.Public);
            this.SetFlashSuccess("About section deleted.");
        }

        return Redirect("/admin/about");
    }
}
