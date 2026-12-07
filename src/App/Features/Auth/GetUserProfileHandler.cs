using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Auth;

namespace TavoSoft.App.Features.Auth;

public sealed class GetUserProfileHandler(AppDbContext dbContext)
{
    public async Task<Result<UserProfileDto>> HandleAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return Result.Fail<UserProfileDto>(AppError.Unauthorized("auth.unauthorized", "Authentication required."));
        }

        UserProfileDto? profile = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new UserProfileDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                u.UserType.ToString(),
                u.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        return profile is null
            ? Result.Fail<UserProfileDto>(AppError.NotFound("account.not_found", "User profile not found."))
            : Result.Ok(profile);
    }
}
