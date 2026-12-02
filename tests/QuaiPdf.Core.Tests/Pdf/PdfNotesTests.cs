using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Notes (annotations /Text) : écrites par PDFsharp, relues et dessinées par le vrai PDFium.</summary>
public sealed class PdfNotesTests
{
    private const double Tolerance = 1;

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Add_IsReadBackWhereItWasPut(int rotation)
    {
        var content = PdfNotes.Add(AnnotatedPdf.Blank(rotation), 0, new PdfPoint(50, 60), "  Relire ce paragraphe\r\nAvant lundi ✓  ");

        var note = Assert.Single(Notes(content));
        Assert.Equal("Relire ce paragraphe\nAvant lundi ✓", note.Text);
        Assert.True(note.CanEdit);
        Assert.Equal(50, note.Area.X, Tolerance);
        Assert.Equal(60, note.Area.Y, Tolerance);
        Assert.Equal(PdfNotes.IconSize * 96 / 72, note.Area.Width, Tolerance);
        Assert.True(note.Contains(new PdfPoint(55, 65)));
    }

    [Fact]
    public void Add_HasAVisibleIcon()
    {
        var content = PdfNotes.Add(AnnotatedPdf.Blank(), 0, new PdfPoint(50, 60), "Note");

        using var text = PdfTextDocument.Open(content, null);
        var (pixels, width, _) = text.GetPage(0).RenderGray();
        var inked = 0;
        for (var y = 62; y < 84; y++)
        {
            for (var x = 52; x < 74; x++)
            {
                inked += pixels[(y * width) + x] < 250 ? 1 : 0;
            }
        }

        Assert.True(inked > 200, $"icône de la note peu visible ({inked} pixels)");
    }

    [Fact]
    public void Update_ChangesOnlyTheText()
    {
        var content = PdfNotes.Add(AnnotatedPdf.Blank(), 0, new PdfPoint(50, 60), "Avant");
        var name = AnnotatedPdf.Read(content, 0, 0, a => a.Elements.GetString("/NM"));

        var updated = PdfNotes.Update(content, 0, 0, "Après");

        var note = Assert.Single(Notes(updated));
        Assert.Equal("Après", note.Text);
        Assert.Equal(50, note.Area.X, Tolerance);
        Assert.Equal(name, AnnotatedPdf.Read(updated, 0, 0, a => a.Elements.GetString("/NM")));
    }

    [Fact]
    public void Delete_RemovesNoteAndPopup()
    {
        var content = AnnotatedPdf.WithPopupAndReply(PdfNotes.Add(AnnotatedPdf.Blank(), 0, new PdfPoint(50, 60), "Note"));

        var remaining = AnnotatedPdf.Subtypes(PdfNotes.Delete(content, 0, 0));

        Assert.DoesNotContain("/Popup", remaining);
        Assert.Empty(Notes(PdfNotes.Delete(content, 0, 0)));
    }

    [Fact]
    public void EmptyText_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => PdfNotes.Add(AnnotatedPdf.Blank(), 0, new PdfPoint(5, 5), "  \n "));
    }

    [Fact]
    public void OtherAnnotations_AreNotNotes()
    {
        var content = PdfHighlights.Add(AnnotatedPdf.Blank(), [new PdfHighlightSpan(0, [new PdfRect(30, 40, 100, 20)])], new PdfColor(1, 1, 0));

        Assert.Empty(Notes(content));
        Assert.Throws<InvalidOperationException>(() => PdfNotes.Update(content, 0, 0, "x"));
        Assert.Throws<InvalidOperationException>(() => PdfNotes.Delete(content, 0, 0));
    }

    [Fact]
    public void LockedNote_IsShownButNotChanged()
    {
        var content = PdfNotes.Add(AnnotatedPdf.Blank(), 0, new PdfPoint(50, 60), "Figée");
        using (var stream = new MemoryStream(content))
        using (var document = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify))
        {
            var annotation = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)document.Pages[0].Elements.GetArray("/Annots")!.Elements[0]).Value;
            annotation.Elements["/F"] = new PdfInteger(PdfTextBoxes.FlagPrint | PdfTextBoxes.FlagLocked);
            using var output = new MemoryStream();
            document.Save(output, false);
            content = output.ToArray();
        }

        Assert.False(Assert.Single(Notes(content)).CanEdit);
        Assert.Throws<InvalidOperationException>(() => PdfNotes.Delete(content, 0, 0));
    }

    private static IReadOnlyList<PdfNote> Notes(byte[] content)
    {
        using var text = PdfTextDocument.Open(content, null);
        return text.GetPage(0).Notes();
    }
}
