using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Embeds UserType directly from the database AppUser record into the authentication cookie.
/// </summary>
public sealed class AppUserClaimsPrincipalFactory(
    UserManager<AppUser> userManager,
    IOptions<IdentityOptions> optionsAccessor)
    : UserClaimsPrincipalFactory<AppUser>(userManager, optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        ClaimsIdentity identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(TavoSoftClaimTypes.UserType, user.UserType.ToString()));
        return identity;
    }
}
