using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Formulaires : champs lus par PDFsharp, valeurs écrites avec leur apparence, dessinées par le vrai PDFium.</summary>
public sealed class PdfFormsTests
{
    [Fact]
    public void Read_ListsFillableFieldsWithTheirKindValueAndPlace()
    {
        var fields = PdfForms.Read(FormPdf.Create());

        Assert.Equal(["nom", "remarques", "accord", "taille", "pays", "couleur", "reference", "client.nom"], fields.Select(f => f.Name));
        var nom = fields[0];
        Assert.Equal(("Nom complet", PdfFieldKind.Text, "Dupont", 0), (nom.Label, nom.Kind, nom.Value, nom.Page));
        Assert.Equal(20 * 96 / 72.0, nom.Area!.Value.X, 1);
        Assert.Equal((400 - 370) * 96 / 72.0, nom.Area.Value.Y, 1);
        Assert.True(fields[1].IsMultiline);
        Assert.Equal((PdfFieldKind.CheckBox, string.Empty), (fields[2].Kind, fields[2].Value));
        Assert.Equal(["Oui"], fields[2].Options.Select(o => o.Export));
        Assert.Equal((PdfFieldKind.Radio, "M"), (fields[3].Kind, fields[3].Value));
        Assert.Equal(["S", "M"], fields[3].Options.Select(o => o.Export));
        Assert.Equal(PdfFieldKind.ComboBox, fields[4].Kind);
        Assert.Equal([("FR", "France"), ("BE", "Belgique")], fields[4].Options.Select(o => (o.Export, o.Display)));
        Assert.Equal(PdfFieldKind.ListBox, fields[5].Kind);
        Assert.True(fields[6].IsReadOnly);
        Assert.Equal("client.nom", fields[7].Label);
    }

    [Fact]
    public void Read_DocumentWithoutForm_IsEmpty()
    {
        Assert.Empty(PdfForms.Read(SamplePdf.Create(1)));
    }

    [Fact]
    public void SetText_WritesValueAndVisibleAppearance()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "nom", "Élise Martin");

        Assert.Equal("Élise Martin", PdfForms.Read(content)[0].Value);
        var area = PdfForms.Read(content)[0].Area!.Value;
        Assert.True(Ink(content, area) > 30, "valeur du champ non dessinée");
    }

    [Fact]
    public void SetMultilineText_WrapsInTheField()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "remarques", "Une remarque assez longue pour passer à la ligne\nEt une seconde ligne");

        var field = PdfForms.Read(content)[1];
        Assert.StartsWith("Une remarque", field.Value, StringComparison.Ordinal);
        var top = field.Area!.Value with { Height = field.Area.Value.Height / 3 };
        var bottom = top with { Y = top.Y + (2 * top.Height) };
        Assert.True(Ink(content, top) > 20, "première ligne absente");
        Assert.True(Ink(content, bottom) > 0 || Ink(content, top with { Y = top.Y + top.Height }) > 20, "lignes suivantes absentes");
    }

    [Fact]
    public void CheckBox_ChecksAndUnchecks()
    {
        var checkedContent = PdfForms.SetValue(FormPdf.Create(), "accord", "Oui");
        Assert.Equal("Oui", PdfForms.Read(checkedContent)[2].Value);
        Assert.Equal("/Oui", AnnotatedPdf.Read(checkedContent, 0, 2, w => w.Elements.GetName("/AS")));
        Assert.True(Ink(checkedContent, PdfForms.Read(checkedContent)[2].Area!.Value) > 20, "coche non dessinée");

        var unchecked_ = PdfForms.SetValue(checkedContent, "accord", string.Empty);
        Assert.Equal(string.Empty, PdfForms.Read(unchecked_)[2].Value);
        Assert.Equal("/Off", AnnotatedPdf.Read(unchecked_, 0, 2, w => w.Elements.GetName("/AS")));
    }

    [Fact]
    public void Radio_SelectsOneButton()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "taille", "S");

        Assert.Equal("S", PdfForms.Read(content)[3].Value);
        Assert.Equal("/S", AnnotatedPdf.Read(content, 0, 3, w => w.Elements.GetName("/AS")));
        Assert.Equal("/Off", AnnotatedPdf.Read(content, 0, 4, w => w.Elements.GetName("/AS")));
        Assert.Throws<InvalidOperationException>(() => PdfForms.SetValue(content, "taille", "XL"));
    }

    [Fact]
    public void Choice_WritesExportValueAndShowsDisplayText()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "pays", "BE");

        Assert.Equal("BE", PdfForms.Read(content)[4].Value);
        using var stream = new MemoryStream(content);
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var form = document.Internals.Catalog.Elements.GetDictionary("/AcroForm")!;
        var pays = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)form.Elements.GetArray("/Fields")!.Elements[4]).Value;
        Assert.Equal(1, pays.Elements.GetArray("/I")!.Elements.GetInteger(0));
        var appearance = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)pays.Elements.GetDictionary("/AP")!.Elements["/N"]!).Value;
        Assert.Contains("(Belgique)", System.Text.Encoding.Latin1.GetString(appearance.Stream.UnfilteredValue), StringComparison.Ordinal);
    }

    [Fact]
    public void ListBox_HighlightsTheChoice()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "couleur", "Vert");

        Assert.Equal("Vert", PdfForms.Read(content)[5].Value);
        Assert.True(Ink(content, PdfForms.Read(content)[5].Area!.Value) > 30);
    }

    [Fact]
    public void ReadOnlyOrUnknownField_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => PdfForms.SetValue(FormPdf.Create(), "reference", "x"));
        Assert.Throws<InvalidOperationException>(() => PdfForms.SetValue(FormPdf.Create(), "inconnu", "x"));
    }

    [Fact]
    public void FieldInAGroup_IsFilledByItsFullName()
    {
        var content = PdfForms.SetValue(FormPdf.Create(), "client.nom", "Martin");

        Assert.Equal("Martin", PdfForms.Read(content)[7].Value);
        Assert.Equal("Dupont", PdfForms.Read(content)[0].Value);
    }

    /// <summary>
    /// Pixels marqués (pas blancs) d'une zone de la page telle qu'elle s'imprime (PDFium, page aplatie comme dans
    /// Chrome) : ce que montrent aussi les lecteurs qui dessinent les champs.
    /// </summary>
    private static int Ink(byte[] content, PdfRect area)
    {
        using var printer = PdfiumPrinter.Open(content, null);
        var (pixels, width, height) = printer.RenderGray(0);
        var ink = 0;
        for (var y = Math.Max(0, (int)area.Y + 2); y < Math.Min(height, (int)area.Bottom - 2); y++)
        {
            for (var x = Math.Max(0, (int)area.X + 2); x < Math.Min(width, (int)area.Right - 2); x++)
            {
                ink += pixels[(y * width) + x] < 160 ? 1 : 0;
            }
        }

        return ink;
    }
}
