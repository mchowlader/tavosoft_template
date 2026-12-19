using System.Globalization;
using System.Text;

namespace TavoSoft.Contracts.Common.Formatting;

/// <summary>
/// Locale-independent Bangladesh mobile number normalizer (+8801XXXXXXXXX).
/// Supports local (01X), country-prefixed (8801X / +8801X), punctuation, and Bengali digits.
/// </summary>
public static class BangladeshPhone
{
    public static bool TryNormalize(string? input, out string normalizedE164)
    {
        normalizedE164 = string.Empty;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        StringBuilder digits = new(16);
        foreach (char ch in input)
        {
            if (ch is >= '0' and <= '9')
            {
                digits.Append(ch);
            }
            else if (ch is >= '\u09E6' and <= '\u09EF')
            {
                digits.Append((char)('0' + (ch - '\u09E6')));
            }
            else if (ch is ' ' or '-' or '(' or ')' or '+' or '.')
            {
                continue;
            }
            else
            {
                return false;
            }
        }

        string raw = digits.ToString();

        string local11;
        if (raw.Length == 11 && raw.StartsWith("01", StringComparison.Ordinal))
        {
            local11 = raw;
        }
        else if (raw.Length == 13 && raw.StartsWith("8801", StringComparison.Ordinal))
        {
            local11 = raw[2..];
        }
        else
        {
            return false;
        }

        // Valid Bangladesh mobile operator prefixes: 013 through 019.
        char thirdDigit = local11[2];
        if (thirdDigit is < '3' or > '9')
        {
            return false;
        }

        normalizedE164 = $"+88{local11}";
        return true;
    }

    public static string? NormalizeOrNull(string? input) =>
        TryNormalize(input, out string normalized) ? normalized : null;
}

/// <summary>
/// Deterministic Bangladesh Taka (BDT) currency formatter using Lakh/Crore (3,2,2...) grouping,
/// independent of host OS/ICU locale settings.
/// </summary>
public static class BangladeshMoney
{
    private static readonly NumberFormatInfo BdtNumberFormat = CreateBdtNumberFormat();

    public static string FormatBdt(
        decimal amount,
        bool includeSymbol = true,
        bool includeDecimals = true)
    {
        bool isNegative = amount < 0m;
        decimal abs = Math.Abs(amount);
        decimal rounded = includeDecimals
            ? Math.Round(abs, 2, MidpointRounding.AwayFromZero)
            : Math.Round(abs, 0, MidpointRounding.AwayFromZero);

        string format = includeDecimals ? "N2" : "N0";
        string formattedNumber = rounded.ToString(format, BdtNumberFormat);
        string prefix = includeSymbol ? "৳" : string.Empty;

        return isNegative ? $"-{prefix}{formattedNumber}" : $"{prefix}{formattedNumber}";
    }

    private static NumberFormatInfo CreateBdtNumberFormat()
    {
        NumberFormatInfo nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        nfi.NumberGroupSizes = [3, 2];
        nfi.NumberGroupSeparator = ",";
        nfi.NumberDecimalSeparator = ".";
        return nfi;
    }
}
