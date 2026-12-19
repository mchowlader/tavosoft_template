using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class GetThirdPartyApiLogDetailHandler(AppDbContext dbContext)
{
    public async Task<Result<ThirdPartyApiLogDetailDto>> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        ThirdPartyApiLogDetailDto? item = await (
            from log in dbContext.ThirdPartyApiLogs.AsNoTracking()
            where log.Id == id
            join user in dbContext.Users.AsNoTracking()
                on log.ActorUserId equals (Guid?)user.Id into userJoin
            from actor in userJoin.DefaultIfEmpty()
            select new ThirdPartyApiLogDetailDto(
                log.Id,
                log.OccurredAtUtc,
                log.Direction.ToString(),
                log.ApiName,
                log.Operation,
                log.HttpMethod,
                log.Endpoint,
                log.RequestHeaders,
                log.RequestPayload,
                log.ResponseStatusCode,
                log.ResponseHeaders,
                log.ResponsePayload,
                log.IsSuccess,
                log.TargetIdentifier,
                log.ExternalReferenceId,
                log.ErrorCode,
                log.ErrorMessage,
                log.DurationMs,
                log.CorrelationId,
                log.ActorUserId,
                actor != null ? actor.Email : null,
                log.ClientIp != null ? log.ClientIp.ToString() : null))
            .FirstOrDefaultAsync(cancellationToken);

        if (item is null)
        {
            return Result.Fail<ThirdPartyApiLogDetailDto>(
                AppError.NotFound("api_log.not_found", "Requested 3rd-party API log entry was not found."));
        }

        return Result.Ok(item);
    }
}
