using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.ViewModels.Account;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Controllers;

[Authorize]
public sealed class AccountController : Controller
{
    [HttpGet("/account")]
    public async Task<IActionResult> Profile(
        [FromServices] GetUserProfileHandler getProfileHandler,
        [FromServices] IWebSignInService webSignInService,
        CancellationToken cancellationToken)
    {
        return await LoadProfileViewAsync(
            getProfileHandler,
            webSignInService,
            submittedProfileForm: null,
            profileSummaryError: null,
            passwordSummaryError: null,
            cancellationToken);
    }

    [HttpPost("/account/profile")]
    public async Task<IActionResult> UpdateProfile(
        [Bind(Prefix = nameof(AccountProfileViewModel.ProfileForm))] ProfileInput profileForm,
        [FromServices] UpdateUserProfileHandler updateProfileHandler,
        [FromServices] GetUserProfileHandler getProfileHandler,
        [FromServices] IWebSignInService webSignInService,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await LoadProfileViewAsync(
                getProfileHandler,
                webSignInService,
                submittedProfileForm: profileForm,
                profileSummaryError: null,
                passwordSummaryError: null,
                cancellationToken);
        }

        Guid userId = User.GetCurrentUserId();
        Result<UserProfileDto> result = await updateProfileHandler.HandleAsync(
            userId,
            new UpdateProfileRequest
            {
                FullName = profileForm.FullName,
                PhoneNumber = profileForm.PhoneNumber
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: nameof(AccountProfileViewModel.ProfileForm));
            return await LoadProfileViewAsync(
                getProfileHandler,
                webSignInService,
                submittedProfileForm: profileForm,
                profileSummaryError: result.Error!.ExtractSummaryError(),
                passwordSummaryError: null,
                cancellationToken);
        }

        this.SetFlashSuccess("Profile updated successfully.");
        return Redirect("/account");
    }

    [HttpPost("/account/password")]
    public async Task<IActionResult> ChangePassword(
        [Bind(Prefix = nameof(AccountProfileViewModel.PasswordForm))] PasswordInput passwordForm,
        [FromServices] ChangePasswordHandler changePasswordHandler,
        [FromServices] GetUserProfileHandler getProfileHandler,
        [FromServices] IWebSignInService webSignInService,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return await LoadProfileViewAsync(
                getProfileHandler,
                webSignInService,
                submittedProfileForm: null,
                profileSummaryError: null,
                passwordSummaryError: null,
                cancellationToken);
        }

        Guid userId = User.GetCurrentUserId();
        Result result = await changePasswordHandler.HandleAsync(
            userId,
            new ChangePasswordRequest
            {
                CurrentPassword = passwordForm.CurrentPassword,
                NewPassword = passwordForm.NewPassword
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!, fieldPrefix: nameof(AccountProfileViewModel.PasswordForm));
            return await LoadProfileViewAsync(
                getProfileHandler,
                webSignInService,
                submittedProfileForm: null,
                profileSummaryError: null,
                passwordSummaryError: result.Error!.ExtractSummaryError(),
                cancellationToken);
        }

        // Refresh the current browser's cookie with the rotated SecurityStamp while revoking other devices.
        await webSignInService.RefreshSignInAsync(userId, cancellationToken);
        this.SetFlashSuccess("Password changed and active sessions on other devices revoked.");
        return Redirect("/account");
    }

    private async Task<IActionResult> LoadProfileViewAsync(
        GetUserProfileHandler getProfileHandler,
        IWebSignInService webSignInService,
        ProfileInput? submittedProfileForm,
        string? profileSummaryError,
        string? passwordSummaryError,
        CancellationToken cancellationToken)
    {
        Guid userId = User.GetCurrentUserId();
        Result<UserProfileDto> result = await getProfileHandler.HandleAsync(userId, cancellationToken);
        if (result.IsFailure)
        {
            await webSignInService.SignOutAsync();
            return Redirect("/login");
        }

        ProfileInput profileForm = submittedProfileForm ?? new ProfileInput
        {
            FullName = result.Value.FullName,
            PhoneNumber = result.Value.PhoneNumber
        };

        return View("Profile", new AccountProfileViewModel
        {
            Profile = result.Value,
            ProfileForm = profileForm,
            ProfileSummaryError = profileSummaryError,
            PasswordSummaryError = passwordSummaryError
        });
    }
}
