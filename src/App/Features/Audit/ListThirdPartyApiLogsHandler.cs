using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class ListThirdPartyApiLogsHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<ThirdPartyApiLogItemDto>>> HandleAsync(
        ThirdPartyApiLogQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<ThirdPartyApiLogItemDto>>(AppError.Validation(errors));
        }

        if (request.FromDate.HasValue && request.ToDate.HasValue && request.FromDate.Value > request.ToDate.Value)
        {
            return Result.Fail<PagedResult<ThirdPartyApiLogItemDto>>(AppError.Validation(
                "Invalid date range.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.FromDate)] = ["From Date cannot be later than To Date."]
                }));
        }

        DateTimeOffset? fromUtc = request.FromUtc
            ?? (request.FromDate.HasValue ? DhakaTime.StartOfDayUtc(request.FromDate.Value) : null);
        DateTimeOffset? toUtc = request.ToUtc
            ?? (request.ToDate.HasValue ? DhakaTime.EndOfDayUtc(request.ToDate.Value) : null);

        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        {
            return Result.Fail<PagedResult<ThirdPartyApiLogItemDto>>(AppError.Validation(
                "Invalid date range.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.FromDate)] = ["From Date cannot be later than To Date."]
                }));
        }

        IQueryable<ThirdPartyApiLog> query = dbContext.ThirdPartyApiLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.ApiName))
        {
            string apiPattern = $"%{SqlLikeHelper.EscapeLikePattern(request.ApiName.Trim())}%";
            query = query.Where(x => EF.Functions.ILike(x.ApiName, apiPattern, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(request.Direction)
            && Enum.TryParse<ThirdPartyApiDirection>(request.Direction.Trim(), ignoreCase: true, out ThirdPartyApiDirection parsedDir))
        {
            query = query.Where(x => x.Direction == parsedDir);
        }

        if (request.IsSuccess.HasValue)
        {
            query = query.Where(x => x.IsSuccess == request.IsSuccess.Value);
        }

        if (request.ActorUserId.HasValue)
        {
            query = query.Where(x => x.ActorUserId == request.ActorUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(x =>
                (x.TargetIdentifier != null && EF.Functions.ILike(x.TargetIdentifier, pattern, "\\"))
                || (x.ExternalReferenceId != null && EF.Functions.ILike(x.ExternalReferenceId, pattern, "\\"))
                || EF.Functions.ILike(x.CorrelationId, pattern, "\\")
                || (x.ErrorCode != null && EF.Functions.ILike(x.ErrorCode, pattern, "\\"))
                || EF.Functions.ILike(x.Endpoint, pattern, "\\")
                || EF.Functions.ILike(x.Operation, pattern, "\\"));
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc <= toUtc.Value);
        }

        var projected = from log in query
                        join user in dbContext.Users.AsNoTracking()
                            on log.ActorUserId equals (Guid?)user.Id into userJoin
                        from actor in userJoin.DefaultIfEmpty()
                        orderby log.OccurredAtUtc descending, log.Id descending
                        select new ThirdPartyApiLogItemDto(
                            log.Id,
                            log.OccurredAtUtc,
                            log.Direction.ToString(),
                            log.ApiName,
                            log.Operation,
                            log.HttpMethod,
                            log.Endpoint,
                            log.ResponseStatusCode,
                            log.IsSuccess,
                            log.TargetIdentifier,
                            log.ExternalReferenceId,
                            log.ErrorCode,
                            log.ErrorMessage,
                            log.DurationMs,
                            log.CorrelationId,
                            log.ActorUserId,
                            actor != null ? actor.Email : null,
                            log.ClientIp != null ? log.ClientIp.ToString() : null);

        PagedResult<ThirdPartyApiLogItemDto> page = await projected
            .ToPagedResultAsync(request.ToPagedRequest(), cancellationToken);

        return Result.Ok(page);
    }
}
