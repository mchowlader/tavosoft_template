namespace TavoSoft.App.Data;

public static class SqlLikeHelper
{
    /// <summary>
    /// Escapes SQL LIKE/ILIKE wildcard characters using '\' as the escape character.
    /// </summary>
    public static string EscapeLikePattern(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        return input
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }
}
