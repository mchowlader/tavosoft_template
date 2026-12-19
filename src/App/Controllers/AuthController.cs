using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Common.Ui;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Auth;
using TavoSoft.App.Features.Settings;
using TavoSoft.App.ViewModels.Auth;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Controllers;

public sealed class AuthController : Controller
{
    [HttpGet("/")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public platform landing page.")]
    public async Task<IActionResult> Index(
        [FromServices] GetOwnerBootstrapStatusHandler bootstrapStatusHandler,
        CancellationToken cancellationToken)
    {
        OwnerBootstrapStatusDto status = await bootstrapStatusHandler.HandleAsync(cancellationToken);
        return View(new LandingViewModel { IsBootstrapped = status.IsBootstrapped });
    }

    [HttpGet("/setup")]
    [AllowAnonymous]
    [AllowAnonymousJustification("One-time initial Owner setup when no Owner exists.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Setup(
        [FromServices] GetOwnerBootstrapStatusHandler bootstrapStatusHandler,
        CancellationToken cancellationToken)
    {
        OwnerBootstrapStatusDto status = await bootstrapStatusHandler.HandleAsync(cancellationToken);
        if (status.IsBootstrapped)
        {
            return NotFound();
        }

        return View(new SetupViewModel());
    }

    [HttpPost("/setup")]
    [AllowAnonymous]
    [AllowAnonymousJustification("One-time initial Owner setup when no Owner exists.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Setup(
        [Bind(Prefix = "Input")] SetupInput input,
        [FromServices] GetOwnerBootstrapStatusHandler bootstrapStatusHandler,
        [FromServices] BootstrapOwnerHandler bootstrapOwnerHandler,
        [FromServices] IWebSignInService webSignInService,
        CancellationToken cancellationToken)
    {
        OwnerBootstrapStatusDto status = await bootstrapStatusHandler.HandleAsync(cancellationToken);
        if (status.IsBootstrapped)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(new SetupViewModel { Input = input });
        }

        BootstrapOwnerRequest request = new()
        {
            FullName = input.FullName,
            Email = input.Email,
            Password = input.Password
        };

        Result<Guid> result = await bootstrapOwnerHandler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new SetupViewModel { Input = input });
        }

        await webSignInService.SignInByUserIdAsync(result.Value, isPersistent: false, cancellationToken);
        this.SetFlashSuccess("Owner account created.");
        return Redirect("/admin");
    }

    [HttpGet("/register")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public visitor/customer self-registration page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Register(
        [FromServices] GetSiteSettingsHandler siteSettingsHandler,
        CancellationToken cancellationToken)
    {
        SiteSettingsDto site = await siteSettingsHandler.HandleAsync(cancellationToken);
        if (!site.AllowPublicRegistration)
        {
            return NotFound();
        }

        if (User.Identity?.IsAuthenticated == true)
        {
            return Redirect("/account");
        }

        return View(new RegisterViewModel());
    }

    [HttpPost("/register")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public visitor/customer self-registration page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Register(
        [Bind(Prefix = "Input")] RegisterInput input,
        [FromServices] GetSiteSettingsHandler siteSettingsHandler,
        [FromServices] RegisterVisitorHandler registerVisitorHandler,
        CancellationToken cancellationToken)
    {
        SiteSettingsDto site = await siteSettingsHandler.HandleAsync(cancellationToken);
        if (!site.AllowPublicRegistration)
        {
            return NotFound();
        }
        if (!ModelState.IsValid)
        {
            return View(new RegisterViewModel { Input = input });
        }

        RegisterVisitorRequest request = new()
        {
            FullName = input.FullName,
            Email = input.Email,
            PhoneNumber = input.PhoneNumber,
            Password = input.Password
        };

        Result<Guid> result = await registerVisitorHandler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new RegisterViewModel { Input = input });
        }

        this.SetFlashSuccess("Account created. Sign in to continue.");
        return Redirect("/login");
    }

    [HttpGet("/login")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Unified platform sign-in page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public IActionResult Login([FromQuery] string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            bool isStaff = User.IsStaffUser();
            string defaultTarget = isStaff ? "/admin" : "/account";
            string target = Url.SafeLocalReturnUrl(returnUrl, defaultTarget);
            if (!isStaff && target.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
            {
                target = "/account";
            }

            return LocalRedirect(target);
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("/login")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Unified platform sign-in page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Login(
        [Bind(Prefix = "Input")] LoginInput input,
        [FromForm] string? returnUrl,
        [FromServices] AuthenticateUserHandler authenticateUserHandler,
        [FromServices] IWebSignInService webSignInService,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(new LoginViewModel { Input = input, ReturnUrl = returnUrl });
        }

        LoginRequest request = new()
        {
            Email = input.Email,
            Password = input.Password,
            RememberMe = input.RememberMe
        };

        Result<AuthenticatedUserDto> authResult = await authenticateUserHandler.HandleAsync(
            request,
            expectedUserType: null,
            cancellationToken);

        if (authResult.IsFailure)
        {
            ModelState.ApplyAppError(authResult.Error!, fieldPrefix: nameof(LoginViewModel.Input));
            return View(new LoginViewModel { Input = input, ReturnUrl = returnUrl });
        }

        bool signedIn = await webSignInService.SignInByUserIdAsync(
            authResult.Value.UserId,
            input.RememberMe,
            cancellationToken);

        if (!signedIn)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(new LoginViewModel { Input = input, ReturnUrl = returnUrl });
        }

        bool isStaff = string.Equals(authResult.Value.UserType, nameof(UserType.Staff), StringComparison.Ordinal);
        string defaultTarget = isStaff ? "/admin" : "/account";
        string safeTarget = Url.SafeLocalReturnUrl(returnUrl, defaultTarget);
        if (!isStaff && safeTarget.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
        {
            safeTarget = "/account";
        }

        return LocalRedirect(safeTarget);
    }

    [HttpGet("/forgot-password")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public password reset request page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    [HttpPost("/forgot-password")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public password reset request page.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> ForgotPassword(
        [Bind(Prefix = "Input")] ForgotPasswordInput input,
        [FromServices] ForgotPasswordHandler forgotPasswordHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(new ForgotPasswordViewModel { Input = input });
        }

        Result result = await forgotPasswordHandler.HandleAsync(
            new ForgotPasswordRequest { Email = input.Email },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new ForgotPasswordViewModel { Input = input });
        }

        return View(new ForgotPasswordViewModel { Input = input, RequestSubmitted = true });
    }

    [HttpGet("/reset-password")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public password reset completion page via one-time token.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public IActionResult ResetPassword([FromQuery] string? token = null)
    {
        ResetPasswordInput input = new();
        if (!string.IsNullOrWhiteSpace(token))
        {
            input.Token = token.Trim();
        }

        return View(new ResetPasswordViewModel { Input = input });
    }

    [HttpPost("/reset-password")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Public password reset completion page via one-time token.")]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> ResetPassword(
        [Bind(Prefix = "Input")] ResetPasswordInput input,
        [FromServices] ResetPasswordHandler resetPasswordHandler,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(new ResetPasswordViewModel { Input = input });
        }

        Result result = await resetPasswordHandler.HandleAsync(
            new ResetPasswordRequest
            {
                Token = input.Token,
                NewPassword = input.NewPassword
            },
            cancellationToken);

        if (result.IsFailure)
        {
            ModelState.ApplyAppError(result.Error!);
            return View(new ResetPasswordViewModel { Input = input });
        }

        this.SetFlashSuccess("Password updated. Sign in with your new password.");
        return Redirect("/login");
    }

    [HttpGet("/logout")]
    [Authorize]
    public IActionResult Logout() => Redirect("/");

    [HttpPost("/logout")]
    [Authorize]
    [ActionName("Logout")]
    public async Task<IActionResult> LogoutPost([FromServices] IWebSignInService webSignInService)
    {
        await webSignInService.SignOutAsync();
        this.SetFlashSuccess("Signed out.");
        return Redirect("/login");
    }

    [HttpGet("/access-denied")]
    [AllowAnonymous]
    [AllowAnonymousJustification("Friendly HTTP 403 access denied page.")]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }
}
