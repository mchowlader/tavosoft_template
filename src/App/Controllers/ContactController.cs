using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Contacts;
using TavoSoft.App.ViewModels.Contacts;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Contacts;

namespace TavoSoft.App.Controllers;

public sealed class ContactController : Controller
{
    [HttpGet("/about")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public About Us page.")]
    public IActionResult About() => View();

    [HttpGet("/contact")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public Contact Us page.")]
    public IActionResult Index() => View(new ContactFormViewModel());

    [HttpPost("/contact")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public Contact Us form submission.")]
    [EnableRateLimiting(RateLimitingExtensions.ContactPolicy)]
    public async Task<IActionResult> Submit(
        [Bind(Prefix = nameof(ContactFormViewModel.Input))] ContactFormInput input,
        [FromServices] SubmitContactHandler submitHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Index", new ContactFormViewModel { Input = input });
        }

        Result<Guid> result = await submitHandler.HandleAsync(
            new SubmitContactRequest
            {
                Name = input.Name,
                Email = input.Email,
                Phone = input.Phone,
                Message = input.Message,
                Website = input.Website
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View("Index", new ContactFormViewModel { Input = input });
        }

        this.SetFlashSuccess("Thank you for contacting us. A representative will reach out shortly.");
        return Redirect("/contact");
    }

    [HttpGet("/admin/contacts")]
    [RequirePermission(ContactsPermissions.View)]
    public async Task<IActionResult> AdminIndex(
        [FromServices] ListContactsHandler listHandler,
        int page = PagedRequest.DefaultPage,
        int pageSize = PagedRequest.DefaultPageSize,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        ContactQueryRequest query = new()
        {
            Page = Math.Max(1, page),
            PageSize = Math.Clamp(pageSize, 1, PagedRequest.MaxPageSize),
            Search = search
        };

        PagedResult<ContactMessageListItemDto> contactsPage = new([], 0, query.Page, query.PageSize);
        if (ModelState.IsValid)
        {
            Result<PagedResult<ContactMessageListItemDto>> result = await listHandler.HandleAsync(query, cancellationToken);
            if (result.IsSuccess)
            {
                contactsPage = result.Value;
            }
            else
            {
                ModelState.ApplyAppError(result.Error!, fieldPrefix: null);
            }
        }

        ContactsAdminIndexViewModel vm = new()
        {
            Page = query.Page,
            PageSize = query.PageSize,
            Search = search,
            ContactsPage = contactsPage
        };

        if (Request.IsHtmxRequest()
            && string.Equals(Request.Headers["HX-Target"].ToString(), "contacts-list-region", StringComparison.Ordinal))
        {
            return PartialView("_List", vm);
        }

        return View("AdminIndex", vm);
    }
}
