using System.Text;

namespace TavoSoft.App.Common.Export;

/// <summary>
/// Streams RFC 4180 CSV output with UTF-8 BOM (for Bengali/Unicode Excel compatibility)
/// and automatic CSV formula-injection neutralization.
/// </summary>
public static class CsvExportWriter
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static async Task WriteAsync<T>(
        Stream destination,
        IReadOnlyList<CsvColumn<T>> columns,
        IAsyncEnumerable<T> rows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        await using StreamWriter writer = new(destination, Utf8WithBom, bufferSize: 16384, leaveOpen: true);

        await WriteLineAsync(writer, columns.Select(c => c.Header), cancellationToken);

        await foreach (T row in rows.WithCancellation(cancellationToken))
        {
            await WriteLineAsync(writer, columns.Select(c => c.ValueSelector(row)), cancellationToken);
        }

        await writer.FlushAsync(cancellationToken);
    }

    public static async Task WriteAsync<T>(
        Stream destination,
        IReadOnlyList<CsvColumn<T>> columns,
        IEnumerable<T> rows,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        await using StreamWriter writer = new(destination, Utf8WithBom, bufferSize: 16384, leaveOpen: true);

        await WriteLineAsync(writer, columns.Select(c => c.Header), cancellationToken);

        foreach (T row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteLineAsync(writer, columns.Select(c => c.ValueSelector(row)), cancellationToken);
        }

        await writer.FlushAsync(cancellationToken);
    }

    public static string EscapeCell(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        string safe = NeutralizeFormula(raw);

        bool mustQuote = safe.Contains(',', StringComparison.Ordinal)
            || safe.Contains('"', StringComparison.Ordinal)
            || safe.Contains('\r', StringComparison.Ordinal)
            || safe.Contains('\n', StringComparison.Ordinal);

        if (!mustQuote)
        {
            return safe;
        }

        return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static string NeutralizeFormula(string value)
    {
        char first = value[0];
        if (IsFormulaTrigger(first))
        {
            return $"'{value}";
        }

        ReadOnlySpan<char> trimmedStart = value.AsSpan().TrimStart();
        if (!trimmedStart.IsEmpty && IsFormulaTrigger(trimmedStart[0]))
        {
            return $"'{value}";
        }

        return value;
    }

    private static bool IsFormulaTrigger(char c) =>
        c is '=' or '+' or '-' or '@' or '\t' or '\r';

    private static async Task WriteLineAsync(
        StreamWriter writer,
        IEnumerable<string?> values,
        CancellationToken cancellationToken)
    {
        bool first = true;
        StringBuilder line = new();
        foreach (string? value in values)
        {
            if (!first)
            {
                line.Append(',');
            }

            line.Append(EscapeCell(value));
            first = false;
        }

        line.Append("\r\n");
        await writer.WriteAsync(line.ToString().AsMemory(), cancellationToken);
    }
}

public sealed record CsvColumn<T>(string Header, Func<T, string?> ValueSelector);
