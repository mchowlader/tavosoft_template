using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Common.Security;
using TavoSoft.App.Data;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Common.Validation;
using TavoSoft.Contracts.Features.Roles;

namespace TavoSoft.App.Features.Roles;

public sealed class ListRolesHandler(AppDbContext dbContext)
{
    public async Task<Result<PagedResult<RoleListItemDto>>> HandleAsync(
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Result.Fail<PagedResult<RoleListItemDto>>(AppError.Validation(errors));
        }

        var query = dbContext.Roles.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string pattern = $"%{SqlLikeHelper.EscapeLikePattern(request.Search.Trim())}%";
            query = query.Where(r => r.Name != null && EF.Functions.ILike(r.Name, pattern, "\\"));
        }

        PagedResult<RoleListItemDto> paged = await query
            .OrderByDescending(r => r.IsSystem)
            .ThenBy(r => r.Name)
            .Select(r => new RoleListItemDto(
                r.Id,
                r.Name ?? string.Empty,
                r.Description,
                r.IsSystem,
                r.RolePermissions.Count,
                dbContext.UserRoles.Count(ur => ur.RoleId == r.Id),
                r.CreatedAtUtc))
            .ToPagedResultAsync(request, cancellationToken);

        return Result.Ok(paged);
    }
}

public sealed class ListPermissionGroupsHandler(PermissionRegistry registry)
{
    public IReadOnlyList<PermissionGroupDto> Handle() =>
        registry.Groups
            .Select(g => new PermissionGroupDto(
                g.Feature,
                g.Permissions
                    .Select(p => new PermissionItemDto(p.Code, p.Feature, p.Action, p.Description))
                    .ToArray()))
            .ToArray();
}
