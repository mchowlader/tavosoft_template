using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Contacts;

namespace TavoSoft.App.Features.Contacts;

public sealed class ListContactsHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<ContactMessageListItemDto>>> HandleAsync(
        ContactQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<ContactMessageListItemDto>>(AppError.Validation(errors));
        }

        int page = Math.Max(1, request.Page);
        int pageSize = Math.Clamp(request.PageSize, 1, PagedRequest.MaxPageSize);

        var query = dbContext.ContactMessages.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(c =>
                EF.Functions.ILike(c.Name, pattern)
                || EF.Functions.ILike(c.Email, pattern)
                || EF.Functions.ILike(c.Message, pattern));
        }

        int totalCount = await query.CountAsync(cancellationToken);
        long offset = (long)(page - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            return Result.Ok(new PagedResult<ContactMessageListItemDto>([], totalCount, page, pageSize));
        }

        List<ContactMessageListItemDto> items = await query
            .OrderByDescending(c => c.CreatedAtUtc)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(c => new ContactMessageListItemDto(
                c.Id,
                c.Name,
                c.Email,
                c.Phone,
                c.Message,
                c.ClientIp,
                c.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Result.Ok(new PagedResult<ContactMessageListItemDto>(items, totalCount, page, pageSize));
    }
}
