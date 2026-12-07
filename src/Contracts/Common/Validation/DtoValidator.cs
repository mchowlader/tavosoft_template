using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace TavoSoft.Contracts.Common.Validation;

/// <summary>
/// Single-source-of-truth recursive DataAnnotations validator shared by UI, server Handlers, and future MAUI clients.
/// </summary>
public static class DtoValidator
{
    private const int MaxDepth = 8;

    private static readonly IReadOnlyDictionary<string, string[]> EmptyErrors =
        new Dictionary<string, string[]>(StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, string[]> Validate(object instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        Dictionary<string, List<string>> grouped = new(StringComparer.Ordinal);
        HashSet<object> visited = new(ReferenceEqualityComparer.Instance);

        ValidateObjectRecursive(instance, prefix: string.Empty, depth: 0, visited, grouped);

        if (grouped.Count == 0)
        {
            return EmptyErrors;
        }

        return grouped.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value.ToArray(),
            StringComparer.Ordinal);
    }

    private static void ValidateObjectRecursive(
        object instance,
        string prefix,
        int depth,
        HashSet<object> visited,
        Dictionary<string, List<string>> grouped)
    {
        if (depth > MaxDepth || !visited.Add(instance))
        {
            return;
        }

        List<ValidationResult> results = [];
        ValidationContext context = new(instance);

        bool isValid = Validator.TryValidateObject(
            instance,
            context,
            results,
            validateAllProperties: true);

        if (!isValid && results.Count == 0)
        {
            AddError(grouped, prefix, "Validation failed.");
        }

        foreach (ValidationResult result in results)
        {
            string message = string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? "Invalid value."
                : result.ErrorMessage;

            string[] members = result.MemberNames.Any()
                ? result.MemberNames.Select(m => m ?? string.Empty).ToArray()
                : [string.Empty];

            foreach (string member in members)
            {
                string key = CombinePath(prefix, member);
                AddError(grouped, key, message);
            }
        }

        PropertyInfo[] properties = instance.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (PropertyInfo property in properties)
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            object? value = property.GetValue(instance);
            if (value is null || IsSimpleType(value.GetType()))
            {
                continue;
            }

            string propPath = CombinePath(prefix, property.Name);

            if (value is IEnumerable enumerable and not string)
            {
                int index = 0;
                foreach (object? item in enumerable)
                {
                    if (item is not null && !IsSimpleType(item.GetType()))
                    {
                        string itemPath = string.Create(CultureInfo.InvariantCulture, $"{propPath}[{index}]");
                        ValidateObjectRecursive(item, itemPath, depth + 1, visited, grouped);
                    }

                    index++;
                }
            }
            else
            {
                ValidateObjectRecursive(value, propPath, depth + 1, visited, grouped);
            }
        }
    }

    private static bool IsSimpleType(Type type)
    {
        Type effective = Nullable.GetUnderlyingType(type) ?? type;
        return effective.IsPrimitive
            || effective.IsEnum
            || effective == typeof(string)
            || effective == typeof(decimal)
            || effective == typeof(Guid)
            || effective == typeof(DateTime)
            || effective == typeof(DateTimeOffset)
            || effective == typeof(DateOnly)
            || effective == typeof(TimeOnly)
            || effective == typeof(TimeSpan)
            || effective == typeof(Uri);
    }

    private static string CombinePath(string prefix, string member)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            return member;
        }

        if (string.IsNullOrEmpty(member))
        {
            return prefix;
        }

        return $"{prefix}.{member}";
    }

    private static void AddError(Dictionary<string, List<string>> grouped, string key, string message)
    {
        if (!grouped.TryGetValue(key, out List<string>? list))
        {
            list = [];
            grouped[key] = list;
        }

        list.Add(message);
    }
}
