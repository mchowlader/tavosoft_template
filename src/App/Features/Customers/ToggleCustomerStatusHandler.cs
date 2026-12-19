using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Customers;

namespace TavoSoft.App.Features.Customers;

/// <summary>
/// Enables or disables a Customer account (strictly UserType.Customer) and revokes active sessions on disable.
/// </summary>
public sealed class ToggleCustomerStatusHandler(
    AppDbContext dbContext,
    UserManager<AppUser> userManager,
    TransactionRunner transactionRunner,
    IAuditWriter auditWriter,
    IClock clock)
{
    public async Task<Result> HandleAsync(
        Guid actorUserId,
        ToggleCustomerStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail(AppError.Validation(errors));
        }

        if (actorUserId == Guid.Empty)
        {
            return Result.Fail(AppError.Forbidden(
                "auth.actor_required",
                "Authenticated actor context is required."));
        }

        DateTimeOffset now = clock.UtcNow;

        Result txResult = await transactionRunner.ExecuteAsync(async ct =>
        {
            AppUser? user = await userManager.FindByIdAsync(request.CustomerUserId.ToString());
            if (user is null || user.UserType != UserType.Customer)
            {
                return Result.Fail(AppError.NotFound("customers.not_found", "Customer account not found."));
            }

            user.IsActive = request.IsActive;
            user.LockoutEnd = request.IsActive ? null : DateTimeOffset.MaxValue;

            IdentityResult updateResult = await userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            }

            IdentityResult stampResult = await userManager.UpdateSecurityStampAsync(user);
            if (!stampResult.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", stampResult.Errors.Select(e => e.Description)));
            }

            if (!request.IsActive)
            {
                await dbContext.UserActionTokens
                    .Where(t => t.UserId == user.Id && t.UsedAtUtc == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAtUtc, now), ct);
            }

            return Result.Ok();
        }, cancellationToken);

        if (txResult.IsFailure)
        {
            return txResult;
        }

        await auditWriter.WriteAsync(
            action: request.IsActive ? "customer.enabled" : "customer.disabled",
            entityType: "User",
            entityId: request.CustomerUserId.ToString(),
            summary: request.IsActive
                ? "Customer account enabled."
                : "Customer account disabled and active sessions revoked.",
            overrideActorUserId: actorUserId,
            cancellationToken: cancellationToken);

        return Result.Ok();
    }
}
