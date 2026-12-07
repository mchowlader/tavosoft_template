namespace TavoSoft.App.Common.Ui;

public sealed record AdminNavItem(
    string Title,
    string Href,
    string Icon,
    string? RequiredPermission,
    int Order,
    bool ShowInMobileBottomNav = false);

/// <summary>
/// Central registry populated by features to build permission-filtered navigation menus.
/// </summary>
public sealed class MenuRegistry
{
    private readonly List<AdminNavItem> _items = [];
    private readonly Lock _lock = new();

    public void Register(AdminNavItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        lock (_lock)
        {
            if (_items.Any(existing => string.Equals(existing.Href, item.Href, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            _items.Add(item);
        }
    }

    public IReadOnlyList<AdminNavItem> GetAllOrdered()
    {
        lock (_lock)
        {
            return _items
                .OrderBy(i => i.Order)
                .ThenBy(i => i.Title, StringComparer.Ordinal)
                .ToArray();
        }
    }
}
