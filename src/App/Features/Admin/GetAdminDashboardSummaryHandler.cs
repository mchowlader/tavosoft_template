using Microsoft.EntityFrameworkCore;
using TavoSoft.App.Common.Time;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Contracts.Features.Admin;

namespace TavoSoft.App.Features.Admin;

public sealed class GetAdminDashboardSummaryHandler(AppDbContext dbContext, IClock clock)
{
    public async Task<AdminDashboardSummaryDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset cutoff = clock.UtcNow.AddHours(-24);

        int totalStaff = await dbContext.Users
            .AsNoTracking()
            .CountAsync(u => u.UserType == UserType.Staff, cancellationToken);

        int activeStaff = await dbContext.Users
            .AsNoTracking()
            .CountAsync(u => u.UserType == UserType.Staff && u.IsActive, cancellationToken);

        int totalRoles = await dbContext.Roles
            .AsNoTracking()
            .CountAsync(cancellationToken);

        int auditLast24 = await dbContext.AuditLogs
            .AsNoTracking()
            .CountAsync(a => a.OccurredAtUtc >= cutoff, cancellationToken);

        int errorsLast24 = await dbContext.ErrorLogs
            .AsNoTracking()
            .CountAsync(e => e.OccurredAtUtc >= cutoff, cancellationToken);

        return new AdminDashboardSummaryDto(
            totalStaff,
            activeStaff,
            totalRoles,
            auditLast24,
            errorsLast24);
    }
}
