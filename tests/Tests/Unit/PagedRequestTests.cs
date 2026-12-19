using TavoSoft.Contracts.Common;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class PagedRequestTests
{
    [Theory]
    [InlineData(0, 0, 1, PagedRequest.DefaultPageSize)]
    [InlineData(-5, -10, 1, PagedRequest.DefaultPageSize)]
    [InlineData(3, 500, 3, 100)]
    [InlineData(2, 50, 2, 50)]
    public void NormalizedValues_ClampPageAndPageSizeSafely(
        int inputPage,
        int inputPageSize,
        int expectedPage,
        int expectedPageSize)
    {
        PagedRequest req = new() { Page = inputPage, PageSize = inputPageSize };

        Assert.Equal(expectedPage, req.NormalizedPage);
        Assert.Equal(expectedPageSize, req.NormalizedPageSize);
    }

    [Fact]
    public void GetOffset_Uses64BitMath_WithoutOverflowingNegative()
    {
        PagedRequest req = new() { Page = int.MaxValue, PageSize = 100 };

        long offset = req.GetOffset();

        Assert.True(offset > int.MaxValue);
        Assert.Equal(((long)int.MaxValue - 1L) * 100L, offset);
    }

    [Fact]
    public void PagedResult_ComputesNavigationFlagsAccuratelyIncludingEmptyHighPage()
    {
        PagedResult<string> empty = new([], 0, 1, 20);
        Assert.Equal(0, empty.TotalPages);
        Assert.False(empty.HasPrevious);
        Assert.False(empty.HasNext);

        // Regression test (#14): empty dataset on Page > 1 must NOT report HasPrevious = true.
        PagedResult<string> emptyPageFive = new([], 0, 5, 20);
        Assert.Equal(0, emptyPageFive.TotalPages);
        Assert.False(emptyPageFive.HasPrevious);
        Assert.False(emptyPageFive.HasNext);

        PagedResult<string> middle = new(["a", "b"], 55, 2, 20);
        Assert.Equal(3, middle.TotalPages);
        Assert.True(middle.HasPrevious);
        Assert.True(middle.HasNext);

        PagedResult<string> last = new(["z"], 55, 3, 20);
        Assert.Equal(3, last.TotalPages);
        Assert.True(last.HasPrevious);
        Assert.False(last.HasNext);
    }
}
