using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Staff;

namespace TavoSoft.App.Features.Staff;

public sealed class ListStaffHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<StaffListItemDto>>> HandleAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<StaffListItemDto>>(AppError.Validation(errors));
        }

        IQueryable<AppUser> query = dbContext.Users
            .AsNoTracking()
            .Where(u => u.UserType == UserType.Staff);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(u =>
                EF.Functions.ILike(u.FullName, pattern, "\\")
                || (u.Email != null && EF.Functions.ILike(u.Email, pattern, "\\")));
        }

        IOrderedQueryable<AppUser> ordered = request.SortBy?.ToLowerInvariant() switch
        {
            "name" when request.SortDesc => query.OrderByDescending(u => u.FullName).ThenByDescending(u => u.Id),
            "name" => query.OrderBy(u => u.FullName).ThenBy(u => u.Id),
            "created" when !request.SortDesc => query.OrderBy(u => u.CreatedAtUtc).ThenBy(u => u.Id),
            _ => query.OrderByDescending(u => u.CreatedAtUtc).ThenByDescending(u => u.Id)
        };

        PagedResult<StaffProjection> paged = await ordered
            .Select(u => new StaffProjection(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.IsActive,
                u.PasswordHash != null,
                u.CreatedAtUtc))
            .ToPagedResultAsync(request, cancellationToken);

        Guid[] pageUserIds = paged.Items.Select(x => x.Id).ToArray();
        Dictionary<Guid, List<string>> roleMap = [];

        if (pageUserIds.Length > 0)
        {
            var assignments = await dbContext.UserRoles
                .AsNoTracking()
                .Where(ur => pageUserIds.Contains(ur.UserId))
                .Join(
                    dbContext.Roles.AsNoTracking(),
                    ur => ur.RoleId,
                    r => r.Id,
                    (ur, r) => new { ur.UserId, RoleName = r.Name ?? string.Empty })
                .ToListAsync(cancellationToken);

            foreach (var item in assignments)
            {
                if (!roleMap.TryGetValue(item.UserId, out List<string>? list))
                {
                    list = [];
                    roleMap[item.UserId] = list;
                }

                list.Add(item.RoleName);
            }
        }

        StaffListItemDto[] dtoItems = paged.Items
            .Select(x => new StaffListItemDto(
                x.Id,
                x.FullName,
                x.Email,
                x.IsActive,
                x.HasAcceptedInvite,
                x.CreatedAtUtc,
                roleMap.TryGetValue(x.Id, out List<string>? names)
                    ? names.OrderBy(n => n, StringComparer.Ordinal).ToArray()
                    : []))
            .ToArray();

        return Result.Ok(new PagedResult<StaffListItemDto>(dtoItems, paged.TotalCount, paged.Page, paged.PageSize));
    }

    private sealed record StaffProjection(
        Guid Id,
        string FullName,
        string Email,
        bool IsActive,
        bool HasAcceptedInvite,
        DateTimeOffset CreatedAtUtc);
}
