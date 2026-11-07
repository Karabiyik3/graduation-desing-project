using Xunit;
using YusufErp.Contracts.Common;

namespace YusufErp.Api.Tests;

public sealed class PaginationTests
{
    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(int.MaxValue, 100)]
    public void Invalid_or_overflowing_pages_are_rejected(int page, int size)
    {
        var request = new PageRequest(page, size);
        Assert.NotEmpty(request.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => request.GetOffset());
    }

    [Fact]
    public void Valid_page_produces_bounded_offset()
    {
        var request = new PageRequest(3, 20);
        Assert.Empty(request.Validate());
        Assert.Equal(40, request.GetOffset());
    }
}
