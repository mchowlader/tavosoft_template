using Microsoft.AspNetCore.Identity;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

public sealed class UpdateUserProfileHandler(
    UserManager<AppUser> userManager,
    IAuditWriter auditWriter)
{
    public async Task<Result<UserProfileDto>> HandleAsync(
        Guid currentUserId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<UserProfileDto>(AppError.Validation(errors));
        }

        if (currentUserId == Guid.Empty)
        {
            return Result.Fail<UserProfileDto>(AppError.Unauthorized("auth.unauthorized", "Authentication required."));
        }

        AppUser? user = await userManager.FindByIdAsync(currentUserId.ToString());
        if (user is null || !user.IsActive)
        {
            return Result.Fail<UserProfileDto>(AppError.NotFound("account.not_found", "User profile not found."));
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        IdentityResult updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Result.Fail<UserProfileDto>(AppError.Validation(
                "Profile update failed.",
                new Dictionary<string, string[]>
                {
                    [string.Empty] = updateResult.Errors.Select(e => e.Description).ToArray()
                }));
        }

        await auditWriter.WriteAsync(
            action: "account.profile.updated",
            entityType: "User",
            entityId: user.Id.ToString(),
            summary: "User updated profile information.",
            overrideActorUserId: user.Id,
            actorType: user.UserType.ToString(),
            cancellationToken: cancellationToken);

        return Result.Ok(new UserProfileDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            user.UserType.ToString(),
            user.CreatedAtUtc));
    }
}
