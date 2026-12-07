using TavoSoft.Contracts.Features.Admin;

namespace TavoSoft.App.ViewModels.Admin;

public sealed class AdminDashboardViewModel
{
    public AdminDashboardSummaryDto Summary { get; init; } = new(0, 0, 0, 0, 0);
    public bool CanViewStaff { get; init; }
    public bool CanViewRoles { get; init; }
    public bool CanViewAudit { get; init; }
    public bool CanViewLogs { get; init; }
}
