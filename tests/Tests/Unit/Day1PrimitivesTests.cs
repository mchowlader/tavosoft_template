using System.Text;
using TavoSoft.App.Common.Export;
using TavoSoft.Contracts.Common.Formatting;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class Day1PrimitivesTests
{
    [Fact]
    public async Task CsvExportWriter_WritesUtf8Bom_EscapesRfc4180_AndNeutralizesFormulas()
    {
        CsvColumn<SampleRow>[] columns =
        [
            new("Name", r => r.Name),
            new("Formula", r => r.Formula),
            new("Note", r => r.Note)
        ];

        SampleRow[] rows =
        [
            new("ঢাকা শাখা, \"মূল\"", "=CMD|' /C calc'!A0", "Line1\nLine2"),
            new("Normal", "  +SUM(A1:A2)", "@malicious"),
            new("EmptyNote", "-100", null)
        ];

        await using MemoryStream stream = new();
        await CsvExportWriter.WriteAsync(stream, columns, rows);

        byte[] bytes = stream.ToArray();
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        string csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("Name,Formula,Note\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("\"ঢাকা শাখা, \"\"মূল\"\"\",'=CMD|' /C calc'!A0,\"Line1\nLine2\"\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("Normal,'  +SUM(A1:A2),'@malicious\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("EmptyNote,'-100,\r\n", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CsvExportWriter_StreamsAsyncEnumerableRows()
    {
        CsvColumn<int>[] columns = [new("Id", i => i.ToString(System.Globalization.CultureInfo.InvariantCulture))];

        static async IAsyncEnumerable<int> GenerateAsync()
        {
            for (int i = 1; i <= 3; i++)
            {
                await Task.Yield();
                yield return i;
            }
        }

        await using MemoryStream stream = new();
        await CsvExportWriter.WriteAsync(stream, columns, GenerateAsync());

        string csv = Encoding.UTF8.GetString(stream.ToArray(), 3, (int)stream.Length - 3);
        Assert.Equal("Id\r\n1\r\n2\r\n3\r\n", csv);
    }

    [Theory]
    [InlineData("01712345678", "+8801712345678")]
    [InlineData("+880 1712-345678", "+8801712345678")]
    [InlineData("8801912345678", "+8801912345678")]
    [InlineData("০১৭১২-৩৪৫৬৭৮", "+8801712345678")]
    [InlineData("+৮৮০ ১৮১২ ৩৪৫৬৭৮", "+8801812345678")]
    public void BangladeshPhone_NormalizesValidNumbers(string input, string expected)
    {
        Assert.True(BangladeshPhone.TryNormalize(input, out string normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("01212345678")]
    [InlineData("0171234567")]
    [InlineData("017123456789")]
    [InlineData("+880171234567a")]
    public void BangladeshPhone_RejectsInvalidNumbers(string? input)
    {
        Assert.False(BangladeshPhone.TryNormalize(input, out string normalized));
        Assert.Equal(string.Empty, normalized);
        Assert.Null(BangladeshPhone.NormalizeOrNull(input));
    }

    [Theory]
    [InlineData(0, true, true, "৳0.00")]
    [InlineData(950.5, true, true, "৳950.50")]
    [InlineData(125000, true, true, "৳1,25,000.00")]
    [InlineData(12500000.75, true, true, "৳1,25,00,000.75")]
    [InlineData(-45200.5, true, true, "-৳45,200.50")]
    [InlineData(125000.4, false, false, "1,25,000")]
    public void BangladeshMoney_FormatsLakhCroreGroupingDeterministically(
        decimal amount,
        bool includeSymbol,
        bool includeDecimals,
        string expected)
    {
        Assert.Equal(expected, BangladeshMoney.FormatBdt(amount, includeSymbol, includeDecimals));
    }

    private sealed record SampleRow(string Name, string Formula, string? Note);
}
