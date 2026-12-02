using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Impression : place des pages sur la feuille, pages choisies, droit « imprimer », commande du document.</summary>
public sealed class PdfPrintTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Fit_PortraitPageOnPortraitPaper_IsCenteredWithoutDistortion()
    {
        // A4 (595 × 842) dans une zone imprimable de 4800 × 6600 (600 ppp).
        var placement = PdfPrintLayout.Fit(595, 842, 0, 0, 4800, 6600);

        Assert.Equal(0, placement.Rotate);
        Assert.Equal(6600, placement.Height);
        Assert.Equal(Math.Round(6600 * 595 / 842.0), placement.Width, 0);
        Assert.Equal((4800 - placement.Width) / 2, placement.X);
        Assert.Equal(0, placement.Y);
    }

    [Fact]
    public void Fit_LandscapePageOnPortraitPaper_IsTurned()
    {
        var placement = PdfPrintLayout.Fit(842, 595, 10, 20, 4800, 6600);

        Assert.Equal(1, placement.Rotate);
        Assert.True(placement.Height > placement.Width);
        Assert.InRange(placement.X, 10, 10 + 4800);
        Assert.Equal(6600, placement.Height);
        Assert.Equal(20, placement.Y);
    }

    [Fact]
    public void Fit_SquarePage_IsNotTurned()
    {
        Assert.Equal(0, PdfPrintLayout.Fit(500, 500, 0, 0, 4800, 6600).Rotate);
    }

    [Fact]
    public void Pages_FollowRangesClampedToDocument()
    {
        Assert.Equal([0, 1, 2, 4], PdfPrintLayout.Pages([(1, 3), (5, 5)], 6));
        Assert.Equal([2, 3], PdfPrintLayout.Pages([(4, 3)], 4));
        Assert.Equal([3], PdfPrintLayout.Pages([(9, 12)], 4));
        Assert.Empty(PdfPrintLayout.Pages([(1, 2)], 0));
    }

    [Fact]
    public void Printer_ReadsSizesAndPermission()
    {
        using var printer = PdfiumPrinter.Open(SamplePdf.Create(2), null);

        Assert.Equal(2, printer.Pages.Count);
        Assert.Equal(SamplePdf.WidthOf(1) * 96 / 72, printer.Pages[1].Width, 1);
        Assert.True(printer.CanPrint);

        using var forbidden = PdfiumPrinter.Open(NotPrintable(), null);
        Assert.False(forbidden.CanPrint);
    }

    [Fact]
    public void Printer_PrintsFormFieldsAndAnnotations()
    {
        var filled = PdfForms.SetValue(PdfForms.SetValue(FormPdf.Create(), "nom", "Élise Martin"), "accord", "Oui");
        var fields = PdfForms.Read(filled);
        var highlighted = PdfHighlights.Add(filled, [new PdfHighlightSpan(0, [new QuaiPdf.Core.Pdf.Text.PdfRect(300, 60, 60, 20)])], new PdfColor(0, 0, 0));

        using var printer = PdfiumPrinter.Open(highlighted, null);
        var (pixels, width, _) = printer.RenderGray(0);

        Assert.True(Ink(pixels, width, fields[0].Area!.Value) > 30, "valeur du champ texte absente de l'impression");
        Assert.True(Ink(pixels, width, fields[2].Area!.Value) > 20, "case cochée absente de l'impression");
        Assert.True(Ink(pixels, width, new QuaiPdf.Core.Pdf.Text.PdfRect(300, 60, 60, 20)) > 100, "surlignage absent de l'impression");
    }

    private static int Ink(byte[] pixels, int width, QuaiPdf.Core.Pdf.Text.PdfRect area)
    {
        var ink = 0;
        for (var y = (int)area.Y + 2; y < (int)area.Bottom - 2; y++)
        {
            for (var x = (int)area.X + 2; x < (int)area.Right - 2; x++)
            {
                ink += pixels[(y * width) + x] < 160 ? 1 : 0;
            }
        }

        return ink;
    }

    [Fact]
    public async Task PrintCommand_SendsShownContentAndCurrentPage()
    {
        var printer = new FakePrinter();
        using var document = await OpenAsync(SamplePdf.Create(3), printer);
        document.GoToPage(2);
        await document.RotateRightCommand.ExecuteAsync(null);

        await document.PrintCommand.ExecuteAsync(null);

        Assert.Equal((3, "rapport", 2, true), Assert.Single(printer.Jobs));
        Assert.False(document.IsBusy);
    }

    [Fact]
    public async Task PrintCommand_ForbiddenByAuthor_IsRefused()
    {
        var printer = new FakePrinter();
        var dialogs = new FakeDialogs();
        using var document = await OpenAsync(NotPrintable(), printer, dialogs);

        await document.PrintCommand.ExecuteAsync(null);

        Assert.Empty(printer.Jobs);
        Assert.Equal("Error_PrintForbidden", Assert.Single(dialogs.Errors).Message);
    }

    [Fact]
    public void PrintCommand_WithoutPrinter_IsDisabled()
    {
        using var document = new DocumentViewModel(new FakeRenderer(), new FakeDialogs(), new FakeFileDialogs(), new FakeStrings(), new FakeClipboard());

        Assert.False(document.PrintCommand.CanExecute(null));
    }

    private async Task<DocumentViewModel> OpenAsync(byte[] content, FakePrinter printer, FakeDialogs? dialogs = null)
    {
        var path = _temp.File("rapport.pdf");
        File.WriteAllBytes(path, content);
        var document = new DocumentViewModel(new FakeRenderer(), dialogs ?? new FakeDialogs(), new FakeFileDialogs(), new FakeStrings(), new FakeClipboard(), printer: printer);
        Assert.True(await document.OpenFileAsync(path));
        return document;
    }

    /// <summary>Document dont l'auteur interdit l'impression (mot de passe du propriétaire, pas d'ouverture).</summary>
    private static byte[] NotPrintable()
    {
        using var stream = new MemoryStream(SamplePdf.Create(1));
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
        document.SecuritySettings.OwnerPassword = "proprietaire";
        document.SecuritySettings.PermitPrint = false;
        document.SecuritySettings.PermitFullQualityPrint = false;
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }
}
