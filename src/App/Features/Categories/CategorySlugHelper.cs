using System.Text;

namespace TavoSoft.App.Features.Categories;

public static class CategorySlugHelper
{
    public static string ResolveSlug(string? rawSlug, string name, Guid categoryId)
    {
        if (!string.IsNullOrWhiteSpace(rawSlug))
        {
            return rawSlug.Trim().ToLowerInvariant();
        }

        string trimmedName = (name ?? string.Empty).Trim().ToLowerInvariant();
        StringBuilder sb = new(trimmedName.Length);
        bool lastWasHyphen = false;

        foreach (char ch in trimmedName)
        {
            if (ch is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                sb.Append(ch);
                lastWasHyphen = false;
            }
            else if (!lastWasHyphen && sb.Length > 0)
            {
                sb.Append('-');
                lastWasHyphen = true;
            }
        }

        string candidate = sb.ToString().Trim('-');
        if (candidate.Length == 0)
        {
            return $"cat-{categoryId.ToString("N")[..8]}";
        }

        return candidate.Length <= 120 ? candidate : candidate[..120].TrimEnd('-');
    }

    public static string AppendUniqueSuffix(string baseSlug, Guid categoryId)
    {
        string suffix = $"-{categoryId.ToString("N")[..6]}";
        int maxBaseLen = 120 - suffix.Length;
        string trimmedBase = baseSlug.Length <= maxBaseLen ? baseSlug : baseSlug[..maxBaseLen].TrimEnd('-');
        return $"{trimmedBase}{suffix}";
    }
}
