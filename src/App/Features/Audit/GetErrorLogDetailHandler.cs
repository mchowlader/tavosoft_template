using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Features.Audit;

namespace TavoSoft.App.Features.Audit;

public sealed class GetErrorLogDetailHandler(AppDbContext dbContext)
{
    public async Task<Result<ErrorLogDetailDto>> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            return Result.Fail<ErrorLogDetailDto>(AppError.NotFound("logs.not_found", "Error log entry not found."));
        }

        ErrorLogDetailDto? item = await dbContext.ErrorLogs
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new ErrorLogDetailDto(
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
                x.StackTrace,
                x.StatusCode))
            .FirstOrDefaultAsync(cancellationToken);

        return item is null
            ? Result.Fail<ErrorLogDetailDto>(AppError.NotFound("logs.not_found", "Error log entry not found."))
            : Result.Ok(item);
    }
}
