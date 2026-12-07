using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Security;

public static class IdentitySecurityExtensions
{
    public const string StaffOnlyPolicy = "StaffOnly";

    public static IServiceCollection AddAppIdentityAndRbac(
        this IServiceCollection services,
        IHostEnvironment environment)
    {
        bool isTesting = environment.IsEnvironment("Testing");

        services.AddMemoryCache();

        services.AddIdentity<AppUser, AppRole>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Strong password policy: min 10 chars, mixed case + digit, common-password validator.
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddPasswordValidator<CommonPasswordValidator>()
            .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>();

        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            // Immediate revocation in tests; 15s sliding validation in runtime.
            options.ValidationInterval = isTesting ? TimeSpan.Zero : TimeSpan.FromSeconds(15);
        });

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.Path = "/";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.Name = isTesting ? "TavoSoft.Auth" : "__Host-TavoSoft.Auth";
            options.Cookie.SecurePolicy = isTesting
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;

            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.LoginPath = "/login";
            options.AccessDeniedPath = "/access-denied";

            options.Events.OnValidatePrincipal = async context =>
            {
                await SecurityStampValidator.ValidatePrincipalAsync(context);
                if (context.Principal is null)
                {
                    return;
                }

                string? rawUserId = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!Guid.TryParse(rawUserId, out Guid userId))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    return;
                }

                AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                bool isActive = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.IsActive)
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (!isActive)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
            };

            options.Events.OnRedirectToLogin = ctx =>
            {
                if (IsApiOrHtmxRequest(ctx.Request))
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }

                const string targetLogin = "/login";

                string originalTarget = ctx.Request.Path + ctx.Request.QueryString;
                string redirectUri = string.IsNullOrWhiteSpace(originalTarget) || originalTarget == "/"
                    ? targetLogin
                    : $"{targetLogin}?returnUrl={Uri.EscapeDataString(originalTarget)}";

                ctx.Response.Redirect(redirectUri);
                return Task.CompletedTask;
            };

            options.Events.OnRedirectToAccessDenied = ctx =>
            {
                if (IsApiOrHtmxRequest(ctx.Request))
                {
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }

                ctx.Response.Redirect(ctx.RedirectUri);
                return Task.CompletedTask;
            };
        });

        services.AddAntiforgery(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.Path = "/";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.Name = isTesting ? "TavoSoft.Antiforgery" : "__Host-TavoSoft.Antiforgery";
            options.Cookie.SecurePolicy = isTesting
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.HeaderName = "X-CSRF-TOKEN";
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(StaffOnlyPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(TavoSoftClaimTypes.UserType, nameof(UserType.Staff)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());

        services.AddSingleton<PermissionRegistry>();
        services.AddScoped<PermissionSyncService>();
        services.AddSingleton<IPermissionService, PermissionService>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

        services.AddScoped<IWebSignInService, WebSignInService>();
        services.AddScoped<IEmailSender, ConsoleEmailSender>();
        services.AddScoped<ISmsSender, ConsoleSmsSender>();

        return services;
    }

    private static bool IsApiOrHtmxRequest(HttpRequest request)
    {
        if (request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            || request.Path.StartsWithSegments("/test", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (request.Headers.ContainsKey("HX-Request"))
        {
            return true;
        }

        string accept = request.Headers.Accept.ToString();
        return accept.Contains("application/json", StringComparison.OrdinalIgnoreCase)
            || accept.Contains("application/problem+json", StringComparison.OrdinalIgnoreCase);
    }
}
