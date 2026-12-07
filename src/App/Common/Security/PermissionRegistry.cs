using System.Reflection;
using System.Text.RegularExpressions;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Discovers all feature permissions at startup via IPermissionDefinition.
/// Code is the Single Source of Truth for permission definitions.
/// </summary>
public sealed partial class PermissionRegistry
{
    [GeneratedRegex(@"^[a-z][a-z0-9_]*\.[a-z][a-z0-9_]*$", RegexOptions.Compiled)]
    private static partial Regex PermissionCodeRegex();

    private readonly Dictionary<string, PermissionDescriptor> _byCode;

    public IReadOnlyList<PermissionDescriptor> All { get; }
    public IReadOnlyList<PermissionGroupDescriptor> Groups { get; }

    public PermissionRegistry()
        : this(typeof(AppAssembly).Assembly)
    {
    }

    public PermissionRegistry(params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        Dictionary<string, PermissionDescriptor> discovered = new(StringComparer.Ordinal);

        foreach (Assembly assembly in assemblies)
        {
            Type[] definitionTypes = assembly
                .GetTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false }
                         && typeof(IPermissionDefinition).IsAssignableFrom(t))
                .ToArray();

            foreach (Type defType in definitionTypes)
            {
                MethodInfo? method = defType.GetMethod(
                    nameof(IPermissionDefinition.GetPermissions),
                    BindingFlags.Public | BindingFlags.Static);

                if (method?.Invoke(null, null) is not IReadOnlyList<PermissionDescriptor> list)
                {
                    continue;
                }

                foreach (PermissionDescriptor item in list)
                {
                    if (!PermissionCodeRegex().IsMatch(item.Code))
                    {
                        throw new InvalidOperationException(
                            $"Invalid permission code '{item.Code}' in {defType.Name}. Expected 'feature.action' lowercase format.");
                    }

                    if (!discovered.TryAdd(item.Code, item))
                    {
                        throw new InvalidOperationException(
                            $"Duplicate permission code '{item.Code}' declared in {defType.Name}.");
                    }
                }
            }
        }

        _byCode = discovered;
        All = discovered.Values
            .OrderBy(p => p.Feature, StringComparer.Ordinal)
            .ThenBy(p => p.Action, StringComparer.Ordinal)
            .ToArray();

        Groups = All
            .GroupBy(p => p.Feature, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new PermissionGroupDescriptor(
                g.Key,
                g.OrderBy(p => p.Action, StringComparer.Ordinal).ToArray()))
            .ToArray();
    }

    public bool IsValid(string code) =>
        !string.IsNullOrWhiteSpace(code) && _byCode.ContainsKey(code);
}
