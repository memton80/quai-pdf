using PdfSharp.Pdf;

namespace QuaiPdf.Core.Tests.Support;

/// <summary>
/// Formulaire d'essai (AcroForm), écrit comme le ferait un logiciel de création : une page de 300 × 400 points avec un
/// champ texte, un champ texte de plusieurs lignes, une case, deux boutons radio, une liste déroulante, une liste, un
/// champ en lecture seule, un champ dans un groupe (« client.nom »), une signature et un bouton (qu'on ignore).
/// </summary>
internal static class FormPdf
{
    public static byte[] Create()
    {
        var document = LinkedPdf.Create(1);
        var page = document.Pages[0];
        page.MediaBox = new PdfRectangle(new PdfSharp.Drawing.XPoint(0, 0), new PdfSharp.Drawing.XPoint(300, 400));
        var fields = new PdfArray(document);
        var form = new PdfDictionary(document);
        form.Elements["/Fields"] = fields;
        form.Elements["/DA"] = new PdfString("/Helv 0 Tf 0 g");
        document.Internals.AddObject(form);
        document.Internals.Catalog.Elements["/AcroForm"] = form.Reference;

        var nom = Widget(document, page, 20, 350, 200, 20, "/Tx", "nom");
        nom.Elements["/TU"] = new PdfString("Nom complet");
        nom.Elements["/V"] = new PdfString("Dupont");
        nom.Elements["/MK"] = Mk(document);
        fields.Elements.Add(nom.Reference!);

        var notes = Widget(document, page, 20, 270, 200, 60, "/Tx", "remarques");
        notes.Elements["/Ff"] = new PdfInteger(1 << 12);
        notes.Elements["/DA"] = new PdfString("/Helv 10 Tf 0 0 1 rg");
        fields.Elements.Add(notes.Reference!);

        var accord = Widget(document, page, 20, 240, 14, 14, "/Btn", "accord");
        accord.Elements["/V"] = new PdfName("/Off");
        accord.Elements["/AS"] = new PdfName("/Off");
        accord.Elements["/AP"] = States(document, "/Oui");
        fields.Elements.Add(accord.Reference!);

        var choix = Field(document, "/Btn", "taille");
        choix.Elements["/Ff"] = new PdfInteger(1 << 15);
        choix.Elements["/V"] = new PdfName("/M");
        var kids = new PdfArray(document);
        foreach (var (state, x) in new[] { ("/S", 20), ("/M", 50) })
        {
            var kid = Widget(document, page, x, 210, 14, 14, null, null);
            kid.Elements["/Parent"] = choix.Reference;
            kid.Elements["/AP"] = States(document, state);
            kid.Elements["/AS"] = new PdfName(state == "/M" ? "/M" : "/Off");
            kids.Elements.Add(kid.Reference!);
        }

        choix.Elements["/Kids"] = kids;
        fields.Elements.Add(choix.Reference!);

        var pays = Widget(document, page, 20, 180, 120, 20, "/Ch", "pays");
        pays.Elements["/Ff"] = new PdfInteger(1 << 17);
        pays.Elements["/Opt"] = new PdfArray(document, new PdfArray(document, new PdfString("FR"), new PdfString("France")), new PdfArray(document, new PdfString("BE"), new PdfString("Belgique")));
        fields.Elements.Add(pays.Reference!);

        var couleur = Widget(document, page, 160, 140, 100, 50, "/Ch", "couleur");
        couleur.Elements["/Opt"] = new PdfArray(document, new PdfString("Rouge"), new PdfString("Vert"), new PdfString("Bleu"));
        fields.Elements.Add(couleur.Reference!);

        var fige = Widget(document, page, 20, 110, 120, 20, "/Tx", "reference");
        fige.Elements["/Ff"] = new PdfInteger(1);
        fige.Elements["/V"] = new PdfString("REF-42");
        fields.Elements.Add(fige.Reference!);

        var client = Field(document, null, "client");
        var clientNom = Widget(document, page, 20, 80, 120, 20, "/Tx", "nom");
        clientNom.Elements["/Parent"] = client.Reference;
        client.Elements["/Kids"] = new PdfArray(document, clientNom.Reference!);
        fields.Elements.Add(client.Reference!);

        fields.Elements.Add(Widget(document, page, 20, 40, 120, 30, "/Sig", "signature").Reference!);
        var bouton = Widget(document, page, 160, 40, 60, 20, "/Btn", "envoyer");
        bouton.Elements["/Ff"] = new PdfInteger(1 << 16);
        fields.Elements.Add(bouton.Reference!);

        return LinkedPdf.Save(document);
    }

    private static PdfDictionary Field(PdfDocument document, string? type, string name)
    {
        var field = new PdfDictionary(document);
        if (type is not null)
        {
            field.Elements["/FT"] = new PdfName(type);
        }

        field.Elements["/T"] = new PdfString(name);
        document.Internals.AddObject(field);
        return field;
    }

    private static PdfDictionary Widget(PdfDocument document, PdfPage page, double x, double y, double w, double h, string? type, string? name)
    {
        var widget = new PdfDictionary(document);
        widget.Elements["/Type"] = new PdfName("/Annot");
        widget.Elements["/Subtype"] = new PdfName("/Widget");
        widget.Elements["/F"] = new PdfInteger(4);
        widget.Elements["/Rect"] = new PdfArray(document, new PdfReal(x), new PdfReal(y), new PdfReal(x + w), new PdfReal(y + h));
        widget.Elements["/P"] = page.Reference;
        if (type is not null)
        {
            widget.Elements["/FT"] = new PdfName(type);
        }

        if (name is not null)
        {
            widget.Elements["/T"] = new PdfString(name);
        }

        document.Internals.AddObject(widget);
        LinkedPdf.AddAnnotation(page, widget);
        return widget;
    }

    private static PdfDictionary Mk(PdfDocument document)
    {
        var mk = new PdfDictionary(document);
        mk.Elements["/BG"] = new PdfArray(document, new PdfReal(0.9), new PdfReal(0.9), new PdfReal(1));
        mk.Elements["/BC"] = new PdfArray(document, new PdfReal(0));
        return mk;
    }

    /// <summary>Apparence normale d'une case : l'état coché (une croix) et /Off (rien).</summary>
    private static PdfDictionary States(PdfDocument document, string on)
    {
        var checkedForm = new PdfDictionary(document);
        checkedForm.Elements["/Type"] = new PdfName("/XObject");
        checkedForm.Elements["/Subtype"] = new PdfName("/Form");
        checkedForm.Elements["/BBox"] = new PdfArray(document, new PdfInteger(0), new PdfInteger(0), new PdfInteger(14), new PdfInteger(14));
        checkedForm.CreateStream("0 g 2 2 10 10 re f"u8.ToArray());
        document.Internals.AddObject(checkedForm);
        var offForm = new PdfDictionary(document);
        offForm.Elements["/Type"] = new PdfName("/XObject");
        offForm.Elements["/Subtype"] = new PdfName("/Form");
        offForm.Elements["/BBox"] = new PdfArray(document, new PdfInteger(0), new PdfInteger(0), new PdfInteger(14), new PdfInteger(14));
        offForm.CreateStream([]);
        document.Internals.AddObject(offForm);

        var normal = new PdfDictionary(document);
        normal.Elements[on] = checkedForm.Reference;
        normal.Elements["/Off"] = offForm.Reference;
        var appearance = new PdfDictionary(document);
        appearance.Elements["/N"] = normal;
        return appearance;
    }
}
