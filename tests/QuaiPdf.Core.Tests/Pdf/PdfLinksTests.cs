using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Liens des pages lus par le vrai PDFium : annotations /Link (page, adresse) et adresses écrites dans le texte.</summary>
public sealed class PdfLinksTests
{
    private const double Scale = 96.0 / 72;

    [Fact]
    public void Links_InternalLink_GivesTargetPageAndPosition()
    {
        var document = LinkedPdf.Create(3);
        var destination = new PdfArray(document, LinkedPdf.Ref(document, 2), new PdfName("/XYZ"), new PdfInteger(0), new PdfInteger(200), new PdfInteger(0));
        LinkedPdf.AddLink(document, 0, destination);
        using var text = PdfTextDocument.Open(LinkedPdf.Save(document), null);

        var link = Assert.Single(text.GetPage(0).Links());

        Assert.Equal((0, 2, (string?)null), (link.Page, link.TargetPage, link.Uri));
        Assert.Equal(200, link.TargetPdfPoint!.Value.Y, 3);
        var area = Assert.Single(link.Areas);
        Assert.Equal(10 * Scale, area.X, 1);
        Assert.Equal((SamplePdf.Height - 30) * Scale, area.Y, 1);
        Assert.Equal(40 * Scale, area.Width, 1);
        Assert.Equal(20 * Scale, area.Height, 1);
        Assert.True(link.Contains(new PdfPoint(area.X + 5, area.Y + 5)));

        // Position visée ramenée à la page affichée : 200 pt du bas d'une page de 300 pt.
        var shown = text.GetPage(2).FromPdf(0, 200)!.Value;
        Assert.Equal((SamplePdf.Height - 200) * Scale, shown.Y, 1);
    }

    [Fact]
    public void Links_GoToActionAndFitDestination_GivePageWithoutPosition()
    {
        var document = LinkedPdf.Create(2);
        LinkedPdf.AddLink(document, 0, LinkedPdf.Destination(document, 1), asAction: true);
        using var text = PdfTextDocument.Open(LinkedPdf.Save(document), null);

        var link = Assert.Single(text.GetPage(0).Links());

        Assert.Equal(1, link.TargetPage);
        Assert.Null(link.TargetPdfPoint);
    }

    [Fact]
    public void Links_UriAction_GivesAddress()
    {
        var document = LinkedPdf.Create(1);
        LinkedPdf.AddUriLink(document, 0, "https://exemple.fr/page?a=1");
        using var text = PdfTextDocument.Open(LinkedPdf.Save(document), null);

        var link = Assert.Single(text.GetPage(0).Links());

        Assert.Equal((-1, "https://exemple.fr/page?a=1"), (link.TargetPage, link.Uri));
    }

    [Fact]
    public void Links_AddressWrittenInText_IsALink()
    {
        var content = SamplePdf.CreateWithText(pages: [["Voir https://exemple.fr/doc pour la suite"]]);
        using var text = PdfTextDocument.Open(content, null);

        var link = Assert.Single(text.GetPage(0).Links());

        Assert.Equal("https://exemple.fr/doc", link.Uri);
        // Sur la ligne de texte (ligne de base à 700 pt, corps de 24 pt).
        var area = link.Areas[0];
        Assert.InRange(area.Y, (SamplePdf.TextPageHeight - 724) * Scale, (SamplePdf.TextPageHeight - 690) * Scale);
    }

    [Fact]
    public void Links_PageWithoutLinks_IsEmpty()
    {
        using var text = PdfTextDocument.Open(SamplePdf.Create(1), null);

        Assert.Empty(text.GetPage(0).Links());
    }
}
