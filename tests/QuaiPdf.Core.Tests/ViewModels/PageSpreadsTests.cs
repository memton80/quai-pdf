using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

public sealed class PageSpreadsTests
{
    [Fact]
    public void OneColumn_StacksCenteredPages()
    {
        var (slots, width, height) = PageSpreads.Arrange([(100, 200), (60, 80)], 1, 10);

        Assert.Equal((100, 290), (width, height));
        Assert.Equal(new PageSlot(0, 0, 100, 200), slots[0]);
        Assert.Equal(new PageSlot(20, 210, 60, 80), slots[1]);
    }

    [Fact]
    public void TwoColumns_PairsPagesLikeAnOpenBook()
    {
        var (slots, width, height) = PageSpreads.Arrange([(100, 200), (100, 150), (80, 100)], 2, 10);

        Assert.Equal((210, 310), (width, height));
        Assert.Equal(new PageSlot(0, 0, 100, 200), slots[0]);
        Assert.Equal(new PageSlot(110, 0, 100, 150), slots[1]);

        // Dernière page seule sur sa rangée, centrée.
        Assert.Equal(new PageSlot(65, 210, 80, 100), slots[2]);
    }

    [Fact]
    public void NoPages_TakeNoRoom()
    {
        var (slots, width, height) = PageSpreads.Arrange([], 2, 10);

        Assert.Empty(slots);
        Assert.Equal((0, 0), (width, height));
    }
}
