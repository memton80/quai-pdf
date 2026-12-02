using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>
/// Une page supprimée (ou laissée de côté par « Extraire » / « Insérer ») ne reste jamais cachée dans le fichier, même
/// quand un signet, un lien, une destination nommée, un champ de formulaire ou la structure balisée la désignait.
/// </summary>
public sealed class PdfOrphanPagesTests
{
    [Fact]
    public void Secrets_FindsMarksOfEveryPage()
    {
        // Contrôle de l'outil de test lui-même.
        Assert.Equal(["SECRET-0", "SECRET-1", "SECRET-2"], LinkedPdf.Secrets(LinkedPdf.Save(LinkedPdf.Create(3))).Order());
    }

    [Fact]
    public void Delete_PageOfBookmark_LeavesNoTraceAndKeepsOtherBookmarks()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.SetOutline(
            document,
            LinkedPdf.Bookmark(document, "Un", LinkedPdf.Destination(document, 0)),
            LinkedPdf.Bookmark(document, "Deux", LinkedPdf.Destination(document, 1)),
            LinkedPdf.Bookmark(document, "Trois", LinkedPdf.Destination(document, 2)));
        var original = LinkedPdf.Save(document);
        Assert.Contains("SECRET-1", LinkedPdf.Secrets(original));

        var content = PdfOperations.Delete(original, [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        using var text = PdfTextDocument.Open(content, null);
        var outline = text.Outline();
        Assert.Equal(["Un", "Trois"], outline.Select(i => i.Title));
        Assert.Equal([0, 1], outline.Select(i => i.PageIndex));
        using var pdf = LinkedPdf.Open(content);
        Assert.Equal(2, pdf.Internals.Catalog.Elements.GetDictionary("/Outlines")!.Elements.GetInteger("/Count"));
    }

    [Fact]
    public void Delete_PageOfParentBookmark_PromotesItsChildren()
    {
        var document = LinkedPdf.Create(4);
        var chapter = LinkedPdf.Bookmark(document, "Chapitre", LinkedPdf.Destination(document, 1));
        LinkedPdf.Chain(
            chapter,
            LinkedPdf.Bookmark(document, "Section A", LinkedPdf.Destination(document, 2)),
            LinkedPdf.Bookmark(document, "Section B", action: LinkedPdf.GoTo(document, LinkedPdf.Destination(document, 3))));
        LinkedPdf.SetOutline(document, LinkedPdf.Bookmark(document, "Début", LinkedPdf.Destination(document, 0)), chapter);

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        using var text = PdfTextDocument.Open(content, null);
        var outline = text.Outline();
        Assert.Equal(["Début", "Section A", "Section B"], outline.Select(i => i.Title));
        Assert.Equal([0, 1, 2], outline.Select(i => i.PageIndex));
        Assert.All(outline, i => Assert.Empty(i.Children));
    }

    [Fact]
    public void Delete_PageOfChildBookmark_KeepsParent()
    {
        var document = LinkedPdf.Create(3);
        var chapter = LinkedPdf.Bookmark(document, "Chapitre", LinkedPdf.Destination(document, 0));
        LinkedPdf.Chain(
            chapter,
            LinkedPdf.Bookmark(document, "A", LinkedPdf.Destination(document, 1)),
            LinkedPdf.Bookmark(document, "B", LinkedPdf.Destination(document, 2)));
        LinkedPdf.SetOutline(document, chapter);

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        using var text = PdfTextDocument.Open(content, null);
        var root = Assert.Single(text.Outline());
        var child = Assert.Single(root.Children);
        Assert.Equal(("B", 1), (child.Title, child.PageIndex));
        using var pdf = LinkedPdf.Open(content);
        var outlines = pdf.Internals.Catalog.Elements.GetDictionary("/Outlines")!;
        Assert.Equal(2, outlines.Elements.GetInteger("/Count"));
        Assert.Equal(1, outlines.Elements.GetDictionary("/First")!.Elements.GetInteger("/Count"));
    }

    [Fact]
    public void Delete_EveryBookmarkedPage_RemovesOutline()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.SetOutline(document, LinkedPdf.Bookmark(document, "Seul", LinkedPdf.Destination(document, 1)));

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        using var pdf = LinkedPdf.Open(content);
        Assert.False(pdf.Internals.Catalog.Elements.ContainsKey("/Outlines"));
        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_LinkedPage_RemovesLinkAndPage(bool asAction)
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 1), asAction);
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 2), asAction);

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        using var pdf = LinkedPdf.Open(content);
        var links = pdf.Pages[0].Elements.GetArray("/Annots")!;
        var link = Assert.Single(links.Elements);
        // Le lien restant vise toujours la dernière page.
        var remaining = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)link).Value;
        var destination = asAction ? remaining.Elements.GetDictionary("/A")!.Elements.GetArray("/D")! : remaining.Elements.GetArray("/Dest")!;
        Assert.Same(pdf.Pages[1], ((PdfSharp.Pdf.Advanced.PdfReference)destination.Elements[0]).Value);
    }

    [Fact]
    public void Delete_PageOfNamedDestinations_RemovesThem()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddCatalogDestination(document, "ancien", 1);
        LinkedPdf.AddCatalogDestination(document, "garde", 2);
        LinkedPdf.SetNameTree(document, ("chapitre", 1), ("fin", 2));
        LinkedPdf.SetOutline(document, LinkedPdf.Bookmark(document, "Nommé", new PdfString("chapitre")));
        LinkedPdf.AddLink(document, 0, new PdfName("/ancien"));

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        using var pdf = LinkedPdf.Open(content);
        var catalog = pdf.Internals.Catalog;
        Assert.Equal(["/garde"], catalog.Elements.GetDictionary("/Dests")!.Elements.Keys);
        var names = catalog.Elements.GetDictionary("/Names")!.Elements.GetDictionary("/Dests")!.Elements.GetArray("/Names")!;
        Assert.Equal(2, names.Elements.Count);
        Assert.Equal("fin", ((PdfString)names.Elements[0]).Value);
        Assert.False(catalog.Elements.ContainsKey("/Outlines"));
        Assert.Empty(Annotations(pdf.Pages[0]));
    }

    [Fact]
    public void Delete_PageOfOpenAction_RemovesOpenAction()
    {
        var document = LinkedPdf.Create(2);
        document.Internals.Catalog.Elements["/OpenAction"] = LinkedPdf.Destination(document, 1);

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        using var pdf = LinkedPdf.Open(content);
        Assert.False(pdf.Internals.Catalog.Elements.ContainsKey("/OpenAction"));
    }

    [Fact]
    public void Delete_PageOfFormField_RemovesFieldAndItsValue()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.AddField(document, 1, "nom");
        var original = LinkedPdf.Save(document);
        Assert.Contains(LinkedPdf.FieldSecret, LinkedPdf.Secrets(original));

        var content = PdfOperations.Delete(original, [1]);

        var secrets = LinkedPdf.Secrets(content);
        Assert.DoesNotContain("SECRET-1", secrets);
        Assert.DoesNotContain(LinkedPdf.FieldSecret, secrets);
        using var pdf = LinkedPdf.Open(content);
        Assert.Empty(pdf.Internals.Catalog.Elements.GetDictionary("/AcroForm")!.Elements.GetArray("/Fields")!.Elements);
    }

    [Fact]
    public void Delete_PageOfTaggedDocument_LeavesNoTrace()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddStructure(document);

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        Assert.DoesNotContain("SECRET-1", LinkedPdf.Secrets(content));
        Assert.Equal([0, 2], SamplePdf.Identify(content));
    }

    [Fact]
    public void Delete_WithoutReferences_KeepsEverythingElse()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.SetOutline(
            document,
            LinkedPdf.Bookmark(document, "Un", LinkedPdf.Destination(document, 0)),
            LinkedPdf.Bookmark(document, "Trois", LinkedPdf.Destination(document, 2)));
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 2));

        var content = PdfOperations.Delete(LinkedPdf.Save(document), [1]);

        using var text = PdfTextDocument.Open(content, null);
        Assert.Equal([0, 1], text.Outline().Select(i => i.PageIndex));
        using var pdf = LinkedPdf.Open(content);
        Assert.Single(pdf.Pages[0].Elements.GetArray("/Annots")!.Elements);
    }

    [Fact]
    public void Extract_PageLinkingToOtherPage_DoesNotCarryItAlong()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 1));
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 2), asAction: true);

        var content = PdfOperations.Extract(LinkedPdf.Save(document), [0]);

        Assert.Equal(["SECRET-0"], LinkedPdf.Secrets(content));
        using var pdf = LinkedPdf.Open(content);
        Assert.Empty(Annotations(pdf.Pages[0]));
    }

    [Fact]
    public void Extract_LinkBetweenExtractedPages_StillWorks()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 2));

        var content = PdfOperations.Extract(LinkedPdf.Save(document), [0, 2]);

        Assert.Equal(["SECRET-0", "SECRET-2"], LinkedPdf.Secrets(content).Order());
        using var pdf = LinkedPdf.Open(content);
        var link = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)pdf.Pages[0].Elements.GetArray("/Annots")!.Elements[0]).Value;
        Assert.Same(pdf.Pages[1], ((PdfSharp.Pdf.Advanced.PdfReference)link.Elements.GetArray("/Dest")!.Elements[0]).Value);
    }

    [Fact]
    public void Insert_SourceHidingAPage_DoesNotCarryItAlong()
    {
        // PDF écrit par un autre outil : la page 2 a quitté la liste des pages, mais un lien la désigne encore.
        var source = LinkedPdf.Create(2);
        LinkedPdf.AddLink(source, 0, LinkedPdf.Destination(source, 1));
        source.Pages.RemoveAt(1);
        var hiding = LinkedPdf.Save(source);
        Assert.Contains("SECRET-1", LinkedPdf.Secrets(hiding));

        var content = PdfOperations.Insert(LinkedPdf.Save(LinkedPdf.Create(1)), 1, [hiding]);

        Assert.Equal(["SECRET-0"], LinkedPdf.Secrets(content));
        Assert.Equal(2, PdfOperations.PageCount(content));
    }

    [Fact]
    public void AnyOperation_OnDocumentHidingAPage_DropsIt()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.SetOutline(document, LinkedPdf.Bookmark(document, "Caché", LinkedPdf.Destination(document, 1)));
        document.Pages.RemoveAt(1);

        var content = PdfOperations.Rotate(LinkedPdf.Save(document), [0], 90);

        Assert.Equal(["SECRET-0"], LinkedPdf.Secrets(content));
    }

    private static List<PdfItem> Annotations(PdfPage page) => page.Elements.GetArray("/Annots")?.Elements.ToList() ?? [];
}
