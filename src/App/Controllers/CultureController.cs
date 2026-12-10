using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Security;

namespace TavoSoft.App.Controllers;

[AllowAnonymous]
[AllowAnonymousJustification("Public language switcher endpoint.")]
public sealed class CultureController : Controller
{
    private static readonly HashSet<string> SupportedCultures = new(StringComparer.OrdinalIgnoreCase)
    {
        "en",
        "bn"
    };

    [HttpPost("/culture/set")]
    public IActionResult SetLanguage([FromForm] string? culture, [FromForm] string? returnUrl)
    {
        string normalizedCulture = !string.IsNullOrWhiteSpace(culture) && SupportedCultures.Contains(culture)
            ? culture.ToLowerInvariant()
            : "en";

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture: "en", uiCulture: normalizedCulture)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                IsEssential = true,
                HttpOnly = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            });

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return LocalRedirect("~/");
    }
}
