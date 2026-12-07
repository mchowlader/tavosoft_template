namespace TavoSoft.Contracts.Features.Admin;

public sealed record AdminDashboardSummaryDto(
    int TotalStaffCount,
    int ActiveStaffCount,
    int TotalRolesCount,
    int AuditEventsLast24Hours,
    int ErrorLogsLast24Hours);
