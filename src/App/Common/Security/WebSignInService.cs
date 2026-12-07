using Microsoft.AspNetCore.Identity;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

public interface IWebSignInService
{
    Task<bool> SignInByUserIdAsync(Guid userId, bool isPersistent, CancellationToken cancellationToken = default);
    Task RefreshSignInAsync(Guid userId, CancellationToken cancellationToken = default);
    Task SignOutAsync();
}

/// <summary>
/// Thin web cookie sign-in wrapper around ASP.NET Core Identity SignInManager so Controllers stay thin and never touch AppDbContext.
/// </summary>
public sealed class WebSignInService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager) : IWebSignInService
{
    public async Task<bool> SignInByUserIdAsync(
        Guid userId,
        bool isPersistent,
        CancellationToken cancellationToken = default)
    {
        AppUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive)
        {
            return false;
        }

        await signInManager.SignInAsync(user, isPersistent);
        return true;
    }

    public async Task RefreshSignInAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        AppUser? user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null && user.IsActive)
        {
            await signInManager.RefreshSignInAsync(user);
        }
    }

    public Task SignOutAsync() => signInManager.SignOutAsync();
}
