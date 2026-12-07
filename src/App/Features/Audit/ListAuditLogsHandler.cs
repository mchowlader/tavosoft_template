using System.Net;
using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class ListAuditLogsHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<AuditLogItemDto>>> HandleAsync(
        AuditLogQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<AuditLogItemDto>>(AppError.Validation(errors));
        }

        IPAddress? parsedIp = null;
        if (!string.IsNullOrWhiteSpace(request.ClientIp))
        {
            if (!IPAddress.TryParse(request.ClientIp.Trim(), out parsedIp))
            {
                return Result.Fail<PagedResult<AuditLogItemDto>>(AppError.Validation(
                    "Invalid ClientIp filter.",
                    new Dictionary<string, string[]>
                    {
                        [nameof(request.ClientIp)] = ["Enter a valid IPv4 or IPv6 address."]
                    }));
            }
        }

        if (request.FromDate.HasValue && request.ToDate.HasValue && request.FromDate.Value > request.ToDate.Value)
        {
            return Result.Fail<PagedResult<AuditLogItemDto>>(AppError.Validation(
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
            return Result.Fail<PagedResult<AuditLogItemDto>>(AppError.Validation(
                "Invalid date range.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.FromDate)] = ["From Date cannot be later than To Date."]
                }));
        }

        IQueryable<Data.Entities.AuditLog> query = dbContext.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            string actionFilter = request.Action.Trim();
            query = query.Where(x => x.Action == actionFilter);
        }

        if (request.ActorUserId.HasValue)
        {
            query = query.Where(x => x.ActorUserId == request.ActorUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            string entityFilter = request.EntityType.Trim();
            query = query.Where(x => x.EntityType == entityFilter);
        }

        if (parsedIp is not null)
        {
            query = query.Where(x => x.ClientIp != null && x.ClientIp.Equals(parsedIp));
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc <= toUtc.Value);
        }

        PagedResult<AuditLogItemDto> page = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .GroupJoin(
                dbContext.Users.AsNoTracking(),
                log => log.ActorUserId,
                user => (Guid?)user.Id,
                (log, users) => new { log, users })
            .SelectMany(
                x => x.users.DefaultIfEmpty(),
                (x, actor) => new AuditLogItemDto(
                    x.log.Id,
                    x.log.OccurredAtUtc,
                    x.log.ActorUserId,
                    x.log.ActorType,
                    x.log.Action,
                    x.log.EntityType,
                    x.log.EntityId,
                    x.log.ClientIp != null ? x.log.ClientIp.ToString() : null,
                    x.log.RequestId,
                    x.log.Summary,
                    actor != null ? actor.Email : null))
            .ToPagedResultAsync(request.ToPagedRequest(), cancellationToken);

        return Result.Ok(page);
    }
}
