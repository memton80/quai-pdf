using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Signets recopiés avec les pages : « Extraire » garde ceux des pages extraites, « Insérer » apporte ceux du PDF inséré.</summary>
public sealed class PdfOutlineCopyTests
{
    [Fact]
    public void Extract_KeepsBookmarksOfExtractedPages()
    {
        // Introduction (p. 1) > Contexte (p. 2) ; Conclusion (p. 3).
        var content = PdfOperations.Extract(SamplePdf.CreateWithOutline(), [1, 2]);

        var outline = Outline(content);
        Assert.Equal([("Contexte", 0), ("Conclusion", 1)], outline.Select(i => (i.Title, i.PageIndex)));
        Assert.All(outline, i => Assert.Empty(i.Children));
    }

    [Fact]
    public void Extract_InNewOrder_BookmarksFollowTheirPages()
    {
        var content = PdfOperations.Extract(SamplePdf.CreateWithOutline(), [2, 0, 1]);

        var outline = Outline(content);
        Assert.Equal([("Introduction", 1), ("Conclusion", 0)], outline.Select(i => (i.Title, i.PageIndex)));
        Assert.Equal(("Contexte", 2), (outline[0].Children[0].Title, outline[0].Children[0].PageIndex));
    }

    [Fact]
    public void Extract_PageWithoutBookmark_HasNoOutline()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.SetOutline(document, LinkedPdf.Bookmark(document, "Un", LinkedPdf.Destination(document, 0)));

        var content = PdfOperations.Extract(LinkedPdf.Save(document), [1]);

        Assert.Empty(Outline(content));
        using var pdf = LinkedPdf.Open(content);
        Assert.False(pdf.Internals.Catalog.Elements.ContainsKey("/Outlines"));
    }

    [Fact]
    public void Extract_KeepsTitleViewStateAndNamedDestinations()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.SetNameTree(document, ("annexe", 1));
        var chapter = LinkedPdf.Bookmark(
            document,
            "Été — résumé ✓",
            new PdfArray(document, LinkedPdf.Ref(document, 0), new PdfName("/XYZ"), new PdfInteger(0), new PdfInteger(250), new PdfReal(1.5)));
        LinkedPdf.Chain(chapter, LinkedPdf.Bookmark(document, "Annexe", new PdfString("annexe")));
        chapter.Elements["/Count"] = new PdfInteger(-1); // refermé
        LinkedPdf.SetOutline(document, chapter);

        var content = PdfOperations.Extract(LinkedPdf.Save(document), [0, 1]);

        var outline = Outline(content);
        var root = Assert.Single(outline);
        Assert.Equal(("Été — résumé ✓", 0), (root.Title, root.PageIndex));
        Assert.Equal(("Annexe", 1), (root.Children[0].Title, root.Children[0].PageIndex));
        using var pdf = LinkedPdf.Open(content);
        var item = pdf.Internals.Catalog.Elements.GetDictionary("/Outlines")!.Elements.GetDictionary("/First")!;
        Assert.Equal(-1, item.Elements.GetInteger("/Count"));
        var destination = item.Elements.GetArray("/Dest")!;
        Assert.Equal("/XYZ", ((PdfName)destination.Elements[1]).Value);
        Assert.Equal(250, ((PdfInteger)destination.Elements[3]).Value);
    }

    [Fact]
    public void Insert_BringsBookmarksAtTheirPlace()
    {
        var target = SamplePdf.CreateWithOutline();
        var source = LinkedPdf.Create(2);
        var annex = LinkedPdf.Bookmark(source, "Annexe", LinkedPdf.Destination(source, 0));
        LinkedPdf.Chain(annex, LinkedPdf.Bookmark(source, "Tableau", LinkedPdf.Destination(source, 1)));
        LinkedPdf.SetOutline(source, annex);

        // Après « Contexte » (p. 2), avant « Conclusion » (p. 3).
        var content = PdfOperations.Insert(target, 2, [LinkedPdf.Save(source)]);

        var outline = Outline(content);
        Assert.Equal([("Introduction", 0), ("Annexe", 2), ("Conclusion", 4)], outline.Select(i => (i.Title, i.PageIndex)));
        Assert.Equal(("Tableau", 3), (outline[1].Children[0].Title, outline[1].Children[0].PageIndex));
        Assert.Equal(("Contexte", 1), (outline[0].Children[0].Title, outline[0].Children[0].PageIndex));
    }

    [Fact]
    public void Insert_IntoDocumentWithoutOutline_CreatesIt()
    {
        var content = PdfOperations.Insert(SamplePdf.Create(2), 1, [SamplePdf.CreateWithOutline()]);

        var outline = Outline(content);
        Assert.Equal([("Introduction", 1), ("Conclusion", 3)], outline.Select(i => (i.Title, i.PageIndex)));
    }

    [Fact]
    public void Insert_SeveralSources_KeepTheirOrder()
    {
        var first = LinkedPdf.Create(1);
        LinkedPdf.SetOutline(first, LinkedPdf.Bookmark(first, "Premier", LinkedPdf.Destination(first, 0)));
        var second = LinkedPdf.Create(1);
        LinkedPdf.SetOutline(second, LinkedPdf.Bookmark(second, "Second", LinkedPdf.Destination(second, 0)));

        var content = PdfOperations.Insert(SamplePdf.CreateWithOutline(), 99, [LinkedPdf.Save(first), LinkedPdf.Save(second)]);

        Assert.Equal(
            [("Introduction", 0), ("Conclusion", 2), ("Premier", 3), ("Second", 4)],
            Outline(content).Select(i => (i.Title, i.PageIndex)));
    }

    [Fact]
    public void Insert_SourceWithoutOutline_KeepsTargetOutline()
    {
        var content = PdfOperations.Insert(SamplePdf.CreateWithOutline(), 0, [SamplePdf.Create(1)]);

        Assert.Equal([("Introduction", 1), ("Conclusion", 3)], Outline(content).Select(i => (i.Title, i.PageIndex)));
    }

    private static IReadOnlyList<PdfOutlineItem> Outline(byte[] content)
    {
        using var text = PdfTextDocument.Open(content, null);
        return text.Outline();
    }
}
