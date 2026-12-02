using System.Globalization;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Texte reconnu (OCR) écrit en couche invisible : relu par le vrai PDFium là où sont les mots, sans rien dessiner.</summary>
public sealed class PdfOcrTests
{
    private static readonly PdfOcrWord[] Words =
    [
        new("Facture", new PdfRect(40, 50, 90, 24)),
        new("n°", new PdfRect(140, 50, 26, 24)),
        new("2026-118", new PdfRect(172, 50, 100, 24)),
        new("Été", new PdfRect(40, 100, 50, 24)),
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void TextLayer_IsReadWhereTheWordsAre(int rotation)
    {
        var content = PdfOcr.AddTextLayer(AnnotatedPdf.Blank(rotation), [new PdfOcrPage(0, Words)]);

        using var text = PdfTextDocument.Open(content, null);
        var page = text.GetPage(0);
        var all = page.AllText();
        foreach (var word in Words)
        {
            Assert.Contains(word.Text, all, StringComparison.Ordinal);
        }

        // Le premier mot occupe, à l'écran, le rectangle reconnu (à l'approche des lettres près : PDFium mesure les glyphes).
        var rects = page.Rects(0, "Facture".Length - 1);
        var left = rects.Min(r => r.X);
        var top = rects.Min(r => r.Y);
        var right = rects.Max(r => r.Right);
        var bottom = rects.Max(r => r.Bottom);
        Assert.InRange(left, 39, 44);
        Assert.InRange(right, 126, 131);
        Assert.InRange(top, 48, 53);
        Assert.InRange(bottom, 66, 75); // « Facture » n'a pas de jambage : la boîte s'arrête à la ligne de base.

        // Un clic sur le mot y place le curseur.
        Assert.Equal(0, page.HitTest(new PdfPoint(45, 62), 3));
    }

    [Fact]
    public void TextLayer_DrawsNothing()
    {
        var content = PdfOcr.AddTextLayer(AnnotatedPdf.Blank(), [new PdfOcrPage(0, Words)]);

        using var text = PdfTextDocument.Open(content, null);
        var (pixels, _, _) = text.GetPage(0).RenderGray();
        Assert.All(pixels, p => Assert.Equal(255, p));
    }

    [Fact]
    public void TextLayer_IsFoundBySearch_AndKeepsExistingContent()
    {
        var scanned = SamplePdf.Create(2);
        var content = PdfOcr.AddTextLayer(scanned, [new PdfOcrPage(1, Words)]);

        Assert.Equal([0, 1], SamplePdf.Identify(content));
        using var text = PdfTextDocument.Open(content, null);
        Assert.Equal(0, text.GetPage(0).CharCount);
        var found = PdfTextSearch.Find(text.GetPage(1).AllText(), "ete", 10, CultureInfo.GetCultureInfo("fr-FR"));
        Assert.Single(found);

        // Le dessin d'origine de la page est toujours là (rectangle de SamplePdf).
        var (pixels, width, _) = text.GetPage(1).RenderGray();
        Assert.True(pixels[(40 * width) + 20] < 200);
    }

    [Fact]
    public void NothingUsable_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => PdfOcr.AddTextLayer(SamplePdf.Create(1), [new PdfOcrPage(0, [new PdfOcrWord(" ", new PdfRect(1, 1, 5, 5))])]));
    }
}
