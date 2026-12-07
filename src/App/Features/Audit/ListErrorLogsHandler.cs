using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class ListErrorLogsHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<ErrorLogItemDto>>> HandleAsync(
        ErrorLogQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<ErrorLogItemDto>>(AppError.Validation(errors));
        }

        if (request.FromDate.HasValue && request.ToDate.HasValue && request.FromDate.Value > request.ToDate.Value)
        {
            return Result.Fail<PagedResult<ErrorLogItemDto>>(AppError.Validation(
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
            return Result.Fail<PagedResult<ErrorLogItemDto>>(AppError.Validation(
                "Invalid date range.",
                new Dictionary<string, string[]>
                {
                    [nameof(request.FromDate)] = ["From Date cannot be later than To Date."]
                }));
        }

        IQueryable<ErrorLog> query = dbContext.ErrorLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.RequestId))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.RequestId.Trim())}%";
            query = query.Where(x => EF.Functions.ILike(x.RequestId, pattern, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(request.PathContains))
        {
            string pathPattern = $"%{SqlLikeHelper.EscapeLikePattern(request.PathContains.Trim())}%";
            query = query.Where(x => EF.Functions.ILike(x.RequestPath, pathPattern, "\\"));
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(x => x.OccurredAtUtc <= toUtc.Value);
        }

        PagedResult<ErrorLogItemDto> page = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .Select(x => new ErrorLogItemDto(
                x.Id,
                x.OccurredAtUtc,
                x.RequestId,
                x.HttpMethod,
                x.RequestPath,
                x.QueryString,
                x.UserId,
                x.ClientIp != null ? x.ClientIp.ToString() : null,
                x.ExceptionType,
                x.Message,
                x.StatusCode))
            .ToPagedResultAsync(request.ToPagedRequest(), cancellationToken);

        return Result.Ok(page);
    }
}
