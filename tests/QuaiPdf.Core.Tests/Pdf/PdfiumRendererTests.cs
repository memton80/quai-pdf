using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>
/// Affichage des pages par PDFium. D'abord le bug qui l'a fait choisir : deux PDF dont les polices intégrées portent le
/// même nom (ONLYOFFICE les nomme toujours BAAAAA+…), ouverts ensemble ; le moteur de Windows dessinait l'un avec les
/// polices de l'autre (texte illisible). Puis tailles, images, mot de passe, annotations et formulaires.
/// </summary>
public sealed class PdfiumRendererTests
{
    private readonly PdfiumRenderer _renderer = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharedFontName_EachOpenDocumentKeepsItsOwnFont(bool solidFirst)
    {
        var solidContent = RawPdf.WithSharedFontName(solid: true);
        var dottedContent = RawPdf.WithSharedFontName(solid: false);
        using var first = await Load(solidFirst ? solidContent : dottedContent, null);
        using var second = await Load(solidFirst ? dottedContent : solidContent, null);
        var (solid, dotted) = solidFirst ? (first, second) : (second, first);

        // Comme en passant d'un onglet à l'autre : chaque page dessinée deux fois, en alternance.
        for (var round = 0; round < 2; round++)
        {
            foreach (var document in solidFirst ? [solid, dotted] : new[] { dotted, solid })
            {
                var ink = Ink(await RenderAt100(document, 0), RawPdf.GlyphLine);
                if (ReferenceEquals(document, solid))
                {
                    Assert.True(ink > 0.9, $"ligne de pavés pleins dessinée avec la police de l'autre document ({ink:P0} d'encre)");
                }
                else
                {
                    Assert.True(ink < 0.05, $"ligne de points dessinée avec la police de l'autre document ({ink:P0} d'encre)");
                }
            }
        }
    }

    [Fact]
    public async Task SharedFontName_InOneDocument_AfterInsertingTheOther()
    {
        // « Insérer des pages » d'un PDF ONLYOFFICE dans un autre : deux polices différentes, un seul nom.
        var merged = PdfOperations.Insert(RawPdf.WithSharedFontName(solid: false), 1, [RawPdf.WithSharedFontName(solid: true)]);
        using var rendered = await Load(merged, null);

        Assert.True(Ink(await RenderAt100(rendered, 0), RawPdf.GlyphLine) < 0.05, "page 1 : ligne de points attendue");
        Assert.True(Ink(await RenderAt100(rendered, 1), RawPdf.GlyphLine) > 0.9, "page 2 : ligne de pavés pleins attendue");
    }

    [Fact]
    public async Task Pages_HaveTheSizesComputedByPdfSharp_RotationIncluded()
    {
        var content = PdfOperations.Rotate(PdfOperations.Rotate(SamplePdf.Create(4), [1], 90), [2], 270);

        using var rendered = await Load(content, null);

        var expected = PdfOperations.PageSizes(content);
        Assert.Equal(expected.Count, rendered.Pages.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Width, rendered.Pages[i].Width, 0.5);
            Assert.Equal(expected[i].Height, rendered.Pages[i].Height, 0.5);
        }

        Assert.True(rendered.Pages[1].Width > rendered.Pages[1].Height, "page 2 tournée : paysage attendu");
    }

    [Fact]
    public async Task Render_HasTheRequestedWidth_OpaqueWhitePaper_AndTheDrawing()
    {
        // Page 1 de SamplePdf : 100 × 300 points, rectangle bleu de (10, 10) à (30, 50).
        using var rendered = await Load(SamplePdf.Create(1), null);

        var image = await Render(rendered, 0, 250) ?? throw new InvalidOperationException("Page non dessinée.");

        Assert.Equal(250, image.Width);
        Assert.Equal(750, image.Height);
        Assert.Equal(image.Width * image.Height * 4, image.Bgra.Length);
        Assert.All(Enumerable.Range(0, image.Width * image.Height), i => Assert.Equal(0xFF, image.Bgra[(i * 4) + 3]));
        Assert.Equal((0xFF, 0xFF, 0xFF), Pixel(image, image.Width - 5, image.Height - 5));
        var (b, g, r) = Pixel(image, (int)(20 * 2.5), (int)(30 * 2.5));
        Assert.True(b > 150 && r < 100, $"rectangle bleu attendu (b={b}, g={g}, r={r})");
    }

    [Fact]
    public async Task Render_IsCapped_ForHugeWidths()
    {
        using var rendered = await Load(SamplePdf.Create(1), null);

        var image = await Render(rendered, 0, 100_000) ?? throw new InvalidOperationException("Page non dessinée.");

        Assert.True((long)image.Width * image.Height <= 16_100_000, $"{image.Width} × {image.Height} pixels");
        Assert.Equal(3.0, image.Height / (double)image.Width, 0.01);
    }

    [Fact]
    public async Task Render_DrawsAnnotations_WithTheirAppearance()
    {
        var yellow = PdfColor.FromBytes(0xFF, 0xEE, 0x58);
        var area = new PdfRect(30, 40, 100, 20);
        var content = PdfHighlights.Add(AnnotatedPdf.Blank(), [new PdfHighlightSpan(0, [area])], yellow);
        using var rendered = await Load(content, null);

        var image = await RenderAt100(rendered, 0);

        var (b, g, r) = Pixel(image, (int)(area.X + (area.Width / 2)), (int)(area.Y + (area.Height / 2)));
        Assert.True(r > 200 && g > 200 && b < 150, $"surlignage jaune attendu (b={b}, g={g}, r={r})");
    }

    [Fact]
    public async Task Render_DrawsFormFields()
    {
        using var rendered = await Load(RawPdf.FormField(), null);

        var ink = Ink(await RenderAt100(rendered, 0), RawPdf.FieldArea);

        Assert.True(ink > 0.9, $"champ de formulaire non dessiné ({ink:P0} d'encre)");
    }

    [Fact]
    public async Task Load_Encrypted_NeedsThePassword()
    {
        var content = SamplePdf.Create(2, userPassword: "secret");

        await Assert.ThrowsAsync<PdfPasswordException>(() => Load(content, null));
        await Assert.ThrowsAsync<PdfPasswordException>(() => Load(content, "faux"));
        using var rendered = await Load(content, "secret");
        Assert.Equal(2, rendered.Pages.Count);
        Assert.NotNull(await Render(rendered, 1, 50));
    }

    [Fact]
    public async Task Load_Garbage_IsUnreadable()
    {
        var error = await Assert.ThrowsAsync<PdfFileException>(() => Load("ceci n'est pas un PDF"u8.ToArray(), null));
        Assert.Equal(PdfProblem.Unreadable, error.Problem);
    }

    [Fact]
    public async Task Render_AfterDispose_OrCancelled_GivesNothing()
    {
        var rendered = await Load(SamplePdf.Create(2), null);
        using (var cancelled = new CancellationTokenSource())
        {
            await cancelled.CancelAsync();
            Assert.Null(await rendered.RenderAsync(0, 100, cancelled.Token));
        }

        Assert.Null(await Render(rendered, 5, 100));
        Assert.NotNull(await Render(rendered, 1, 100));

        rendered.Dispose();
        Assert.Null(await Render(rendered, 0, 100));
        rendered.Dispose();
    }

    [Fact]
    public async Task Render_ManyPagesAtOnce_WhileTextIsRead_AndDocumentsClosed()
    {
        // Défilement rapide dans deux onglets pendant une sélection de texte ; un onglet fermé en plein rendu.
        var content = SamplePdf.CreateWithText(pages: [["Bonjour tout le monde"], ["Deuxième page"], ["Troisième page"]]);
        var kept = await Load(content, null);
        var closed = await Load(RawPdf.WithSharedFontName(solid: true), null);
        using var text = PdfTextDocument.Open(content, null);

        var renders = Enumerable.Range(0, 30)
            .Select(i => i % 3 == 0 ? Render(closed, 0, 800) : Render(kept, i % kept.Pages.Count, 300 + i))
            .ToList();
        var reading = Task.Run(
            () =>
            {
                for (var i = 0; i < 200; i++)
                {
                    _ = text.GetPage(i % text.PageCount).HitTest(SamplePdf.TextPoint(30, 30), 4);
                }
            },
            Token);
        closed.Dispose();
        await Task.WhenAll([.. renders, reading]);

        Assert.All(renders.Where((_, i) => i % 3 != 0), task => Assert.NotNull(task.Result));
        kept.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<IRenderedPdf> Load(byte[] content, string? password) => _renderer.LoadAsync(content, password, Token);

    private static Task<PdfPageImage?> Render(IRenderedPdf rendered, int page, double pixelWidth) => rendered.RenderAsync(page, pixelWidth, Token);

    private static async Task<PdfPageImage> RenderAt100(IRenderedPdf rendered, int page) =>
        await Render(rendered, page, rendered.Pages[page].Width) ?? throw new InvalidOperationException("Page non dessinée.");

    private static (byte B, byte G, byte R) Pixel(PdfPageImage image, int x, int y)
    {
        var i = ((y * image.Width) + x) * 4;
        return (image.Bgra[i], image.Bgra[i + 1], image.Bgra[i + 2]);
    }

    /// <summary>Part des pixels sombres d'un rectangle (pixels à 100 %, image dessinée à 100 %).</summary>
    private static double Ink(PdfPageImage image, PdfRect area)
    {
        int dark = 0, total = 0;
        for (var y = (int)Math.Ceiling(area.Y); y < Math.Min(image.Height, (int)area.Bottom); y++)
        {
            for (var x = (int)Math.Ceiling(area.X); x < Math.Min(image.Width, (int)area.Right); x++)
            {
                total++;
                var (b, g, r) = Pixel(image, x, y);
                if (b + g + r < 3 * 128)
                {
                    dark++;
                }
            }
        }

        return total == 0 ? 0 : dark / (double)total;
    }
}
