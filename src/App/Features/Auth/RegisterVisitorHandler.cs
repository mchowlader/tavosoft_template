using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.App.Features.Settings;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;
using TavoSoft.Contracts.Features.Settings;

namespace TavoSoft.App.Features.Auth;

/// <summary>
/// Public Visitor/Customer self-registration. Hardcodes UserType.Customer and never assigns roles.
/// </summary>
public sealed class RegisterVisitorHandler(
    UserManager<AppUser> userManager,
    IPasswordHasher<AppUser> passwordHasher,
    IEmailOutbox emailOutbox,
    IAuditWriter auditWriter,
    IClock clock,
    GetSiteSettingsHandler siteSettingsHandler)
{
    private static readonly AppUser DummyUser = new() { Id = Guid.Empty, Email = "dummy@example.invalid" };

    public async Task<Result<Guid>> HandleAsync(
        RegisterVisitorRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        SiteSettingsDto site = await siteSettingsHandler.HandleAsync(cancellationToken);
        if (!site.AllowPublicRegistration)
        {
            return Result.Fail<Guid>(AppError.Forbidden(
                "auth.registration_disabled",
                "Public registration is disabled for this workspace."));
        }

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(errors));
        }

        string email = request.Email.Trim();
        AppUser user = new()
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            FullName = request.FullName.Trim(),
            UserType = UserType.Customer,
            IsActive = true,
            CreatedAtUtc = clock.UtcNow
        };

        // Validate password rules BEFORE checking duplicate email so callers cannot probe existing accounts via password feedback.
        List<string> passwordErrors = [];
        foreach (IPasswordValidator<AppUser> validator in userManager.PasswordValidators)
        {
            IdentityResult validation = await validator.ValidateAsync(userManager, user, request.Password);
            if (!validation.Succeeded)
            {
                passwordErrors.AddRange(validation.Errors.Select(e => e.Description));
            }
        }

        if (passwordErrors.Count > 0)
        {
            return Result.Fail<Guid>(AppError.Validation(
                "Validation failed.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.Password)] = passwordErrors.Distinct(StringComparer.Ordinal).ToArray()
                }));
        }

        // Check duplicate with constant-time PBKDF2 work without revealing whether the existing account is Staff or Customer.
        AppUser? existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            _ = passwordHasher.HashPassword(DummyUser, request.Password);

            await auditWriter.WriteAsync(
                action: "auth.register.duplicate_attempt",
                entityType: "User",
                entityId: "redacted",
                summary: "Registration attempted for an already registered email.",
                actorType: "Anonymous",
                cancellationToken: cancellationToken);

            return Result.Fail<Guid>(AppError.Conflict(
                "auth.registration_unavailable",
                "Could not complete registration with the provided details."));
        }

        IdentityResult createResult;
        try
        {
            createResult = await userManager.CreateAsync(user, request.Password);
        }
        catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))
        {
            return Result.Fail<Guid>(AppError.Conflict(
                "auth.registration_unavailable",
                "Could not complete registration with the provided details."));
        }

        if (!createResult.Succeeded)
        {
            return Result.Fail<Guid>(AppError.Validation(
                "Validation failed.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.Password)] = createResult.Errors.Select(e => e.Description).ToArray()
                }));
        }

        await emailOutbox.EnqueueAndTrySendAsync(
            EmailTemplateBuilder.BuildNotificationEmail(
                toEmail: email,
                subject: "Welcome to TavoSoft",
                greeting: $"Hello {user.FullName},",
                bodyLine: "Your TavoSoft account has been created successfully. You can now sign in with your email and password."),
            cancellationToken);

        await auditWriter.WriteAsync(
            action: "auth.register",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: "Visitor registered new Customer account.",
            overrideActorUserId: user.Id,
            actorType: nameof(UserType.Customer),
            cancellationToken: CancellationToken.None);

        return Result.Ok(user.Id);
    }
}
