using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Images posées (signature) : tampons relus et dessinés par le vrai PDFium, droits, transparents, supprimables.</summary>
public sealed class PdfStampsTests
{
    /// <summary>Image de 40 × 20 : moitié gauche noire opaque, moitié droite transparente.</summary>
    private static PdfPageImage HalfBlack()
    {
        var bgra = new byte[40 * 20 * 4];
        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                bgra[((y * 40) + x) * 4 + 3] = 255;
            }
        }

        return new PdfPageImage(bgra, 40, 20);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Add_IsDrawnUprightWhereItWasPut_AndKeepsTransparency(int rotation)
    {
        var area = new PdfRect(60, 80, 160, 80);

        var content = PdfStamps.Add(AnnotatedPdf.Blank(rotation), 0, area, HalfBlack());

        using var text = PdfTextDocument.Open(content, null);
        var stamp = Assert.Single(text.GetPage(0).Stamps());
        Assert.True(stamp.CanDelete);
        Near(area.X, stamp.Area.X);
        Near(area.Y, stamp.Area.Y);
        Near(area.Width, stamp.Area.Width);
        Near(area.Height, stamp.Area.Height);

        var (pixels, width, _) = text.GetPage(0).RenderGray();
        Assert.True(pixels[(120 * width) + 100] < 50, "moitié gauche de l'image pas noire");
        Assert.True(pixels[(120 * width) + 180] > 240, "moitié droite de l'image pas transparente");
    }

    [Fact]
    public void Add_KeepsTheImageProportions()
    {
        // Rectangle trop haut pour une image deux fois plus large que haute : centrée verticalement.
        var content = PdfStamps.Add(AnnotatedPdf.Blank(), 0, new PdfRect(60, 80, 100, 100), HalfBlack());

        using var text = PdfTextDocument.Open(content, null);
        var stamp = Assert.Single(text.GetPage(0).Stamps());
        Near(100, stamp.Area.Width);
        Near(50, stamp.Area.Height);
        Near(105, stamp.Area.Y);
    }

    [Fact]
    public void Add_IsPrinted()
    {
        var content = PdfStamps.Add(AnnotatedPdf.Blank(), 0, new PdfRect(60, 80, 160, 80), HalfBlack());

        using var printer = PdfiumPrinter.Open(content, null);
        var (pixels, width, _) = printer.RenderGray(0);
        Assert.True(pixels[(120 * width) + 100] < 50);
    }

    [Fact]
    public void Delete_RemovesTheStamp()
    {
        var content = PdfStamps.Add(AnnotatedPdf.Blank(), 0, new PdfRect(60, 80, 160, 80), HalfBlack());

        var deleted = PdfStamps.Delete(content, 0, 0);

        using var text = PdfTextDocument.Open(deleted, null);
        Assert.Empty(text.GetPage(0).Stamps());
        Assert.Throws<InvalidOperationException>(() => PdfStamps.Delete(deleted, 0, 0));
    }

    /// <summary>À un pixel près : PDFium arrondit un peu différemment selon le système.</summary>
    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - 1, expected + 1);

    [Fact]
    public void EmptyImageOrArea_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => PdfStamps.Add(AnnotatedPdf.Blank(), 0, new PdfRect(0, 0, 10, 10), new PdfPageImage([], 0, 0)));
        Assert.Throws<ArgumentException>(() => PdfStamps.Add(AnnotatedPdf.Blank(), 0, new PdfRect(0, 0, 0, 10), HalfBlack()));
    }
}
