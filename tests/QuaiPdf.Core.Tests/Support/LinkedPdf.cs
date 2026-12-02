using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace QuaiPdf.Core.Tests.Support;

/// <summary>
/// Documents d'essai dont les pages sont désignées ailleurs que dans la liste des pages : signets, liens, destinations
/// nommées, action d'ouverture, champ de formulaire, structure d'un PDF balisé. Le contenu de chaque page porte une
/// marque (<c>SECRET-n</c>) : on vérifie qu'une page retirée ne reste pas cachée dans le fichier.
/// </summary>
internal static class LinkedPdf
{
    /// <summary>Marque écrite dans le contenu de la page <paramref name="page"/> (à partir de 0).</summary>
    public static string Secret(int page) => $"SECRET-{page}";

    /// <summary>Valeur du champ de formulaire posé sur la page 1.</summary>
    public const string FieldSecret = "SECRET-FIELD";

    /// <summary>
    /// <paramref name="pages"/> pages (largeurs de <see cref="SamplePdf"/>), sans aucune mention d'une page ailleurs.
    /// </summary>
    public static PdfDocument Create(int pages)
    {
        var document = new PdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = document.AddPage();
            page.Width = PdfSharp.Drawing.XUnit.FromPoint(SamplePdf.WidthOf(i));
            page.Height = PdfSharp.Drawing.XUnit.FromPoint(SamplePdf.Height);
            var content = new PdfDictionary(document);
            content.CreateStream(Encoding.ASCII.GetBytes($"% {Secret(i)}\n0 0 1 rg 10 10 20 40 re f\n"));
            document.Internals.AddObject(content);
            page.Elements["/Contents"] = content.Reference;
        }

        return document;
    }

    public static PdfReference Ref(PdfDocument document, int page) => document.Pages[page].Reference!;

    public static PdfArray Destination(PdfDocument document, int page) =>
        new(document, Ref(document, page), new PdfName("/Fit"));

    /// <summary>Signet (indirect) ; ses liens (parent, voisins, enfants) sont posés par <see cref="Chain"/>.</summary>
    public static PdfDictionary Bookmark(PdfDocument document, string title, PdfItem? destination = null, PdfDictionary? action = null)
    {
        var item = new PdfDictionary(document);
        item.Elements["/Title"] = new PdfString(title);
        if (destination is not null)
        {
            item.Elements["/Dest"] = destination;
        }

        if (action is not null)
        {
            item.Elements["/A"] = action;
        }

        document.Internals.AddObject(item);
        return item;
    }

    /// <summary>Range <paramref name="children"/> sous <paramref name="parent"/> (ouvert : compte positif).</summary>
    public static void Chain(PdfDictionary parent, params PdfDictionary[] children)
    {
        parent.Elements["/First"] = children[0].Reference;
        parent.Elements["/Last"] = children[^1].Reference;
        for (var i = 0; i < children.Length; i++)
        {
            children[i].Elements["/Parent"] = parent.Reference;
            if (i > 0)
            {
                children[i].Elements["/Prev"] = children[i - 1].Reference;
            }

            if (i < children.Length - 1)
            {
                children[i].Elements["/Next"] = children[i + 1].Reference;
            }
        }

        parent.Elements["/Count"] = new PdfInteger(children.Sum(c => 1 + Math.Max(0, c.Elements.GetInteger("/Count"))));
    }

    /// <summary>Pose le plan : racine <c>/Outlines</c> avec ces signets de premier niveau.</summary>
    public static void SetOutline(PdfDocument document, params PdfDictionary[] items)
    {
        var root = new PdfDictionary(document);
        root.Elements["/Type"] = new PdfName("/Outlines");
        document.Internals.AddObject(root);
        Chain(root, items);
        document.Internals.Catalog.Elements["/Outlines"] = root.Reference;
    }

    public static PdfDictionary GoTo(PdfDocument document, PdfItem destination)
    {
        var action = new PdfDictionary(document);
        action.Elements["/S"] = new PdfName("/GoTo");
        action.Elements["/D"] = destination;
        return action;
    }

    /// <summary>Lien (indirect) sur la page <paramref name="on"/>, vers une destination.</summary>
    public static PdfDictionary AddLink(PdfDocument document, int on, PdfItem destination, bool asAction = false)
    {
        var link = new PdfDictionary(document);
        link.Elements["/Type"] = new PdfName("/Annot");
        link.Elements["/Subtype"] = new PdfName("/Link");
        link.Elements["/Rect"] = new PdfArray(document, new PdfInteger(10), new PdfInteger(10), new PdfInteger(50), new PdfInteger(30));
        if (asAction)
        {
            link.Elements["/A"] = GoTo(document, destination);
        }
        else
        {
            link.Elements["/Dest"] = destination;
        }

        document.Internals.AddObject(link);
        AddAnnotation(document.Pages[on], link);
        return link;
    }

    /// <summary>Lien (indirect) sur la page <paramref name="on"/>, vers une adresse (action <c>/URI</c>).</summary>
    public static PdfDictionary AddUriLink(PdfDocument document, int on, string uri)
    {
        var action = new PdfDictionary(document);
        action.Elements["/S"] = new PdfName("/URI");
        action.Elements["/URI"] = new PdfString(uri);
        var link = new PdfDictionary(document);
        link.Elements["/Type"] = new PdfName("/Annot");
        link.Elements["/Subtype"] = new PdfName("/Link");
        link.Elements["/Rect"] = new PdfArray(document, new PdfInteger(10), new PdfInteger(100), new PdfInteger(90), new PdfInteger(120));
        link.Elements["/A"] = action;
        document.Internals.AddObject(link);
        AddAnnotation(document.Pages[on], link);
        return link;
    }

    public static void AddAnnotation(PdfPage page, PdfDictionary annotation)
    {
        if (page.Elements.GetArray("/Annots") is { } annotations)
        {
            annotations.Elements.Add(annotation.Reference!);
        }
        else
        {
            page.Elements["/Annots"] = new PdfArray(page.Owner, annotation.Reference!);
        }
    }

    /// <summary>Destination nommée dans le dictionnaire <c>/Dests</c> du catalogue (PDF 1.1).</summary>
    public static void AddCatalogDestination(PdfDocument document, string name, int page)
    {
        if (document.Internals.Catalog.Elements.GetDictionary("/Dests") is not { } dests)
        {
            dests = new PdfDictionary(document);
            document.Internals.AddObject(dests);
            document.Internals.Catalog.Elements["/Dests"] = dests.Reference;
        }

        dests.Elements["/" + name] = Destination(document, page);
    }

    /// <summary>Destinations nommées dans l'arbre de noms <c>/Names /Dests</c> (une seule feuille), triées.</summary>
    public static void SetNameTree(PdfDocument document, params (string Name, int Page)[] entries)
    {
        var names = new PdfArray(document);
        foreach (var (name, page) in entries.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            names.Elements.Add(new PdfString(name));
            var entry = new PdfDictionary(document);
            entry.Elements["/D"] = Destination(document, page);
            names.Elements.Add(entry);
        }

        var tree = new PdfDictionary(document);
        tree.Elements["/Names"] = names;
        var root = new PdfDictionary(document);
        root.Elements["/Dests"] = tree;
        document.Internals.Catalog.Elements["/Names"] = root;
    }

    /// <summary>Champ texte (widget fusionné) sur la page <paramref name="on"/>, avec <see cref="FieldSecret"/> pour valeur.</summary>
    public static PdfDictionary AddField(PdfDocument document, int on, string name)
    {
        var field = new PdfDictionary(document);
        field.Elements["/Type"] = new PdfName("/Annot");
        field.Elements["/Subtype"] = new PdfName("/Widget");
        field.Elements["/FT"] = new PdfName("/Tx");
        field.Elements["/T"] = new PdfString(name);
        field.Elements["/V"] = new PdfString(FieldSecret);
        field.Elements["/Rect"] = new PdfArray(document, new PdfInteger(10), new PdfInteger(100), new PdfInteger(90), new PdfInteger(120));
        document.Internals.AddObject(field);
        field.Elements["/P"] = Ref(document, on);
        AddAnnotation(document.Pages[on], field);

        if (document.Internals.Catalog.Elements.GetDictionary("/AcroForm") is not { } form)
        {
            form = new PdfDictionary(document);
            form.Elements["/Fields"] = new PdfArray(document);
            document.Internals.AddObject(form);
            document.Internals.Catalog.Elements["/AcroForm"] = form.Reference;
        }

        form.Elements.GetArray("/Fields")!.Elements.Add(field.Reference!);
        return field;
    }

    /// <summary>Structure balisée minimale : un élément <c>/P</c> par page, rattaché à sa page par <c>/Pg</c>.</summary>
    public static void AddStructure(PdfDocument document)
    {
        var root = new PdfDictionary(document);
        root.Elements["/Type"] = new PdfName("/StructTreeRoot");
        document.Internals.AddObject(root);
        var kids = new PdfArray(document);
        for (var i = 0; i < document.PageCount; i++)
        {
            var element = new PdfDictionary(document);
            element.Elements["/Type"] = new PdfName("/StructElem");
            element.Elements["/S"] = new PdfName("/P");
            element.Elements["/P"] = root.Reference;
            element.Elements["/Pg"] = Ref(document, i);
            element.Elements["/K"] = new PdfInteger(0);
            document.Internals.AddObject(element);
            kids.Elements.Add(element.Reference!);
        }

        root.Elements["/K"] = kids;
        document.Internals.Catalog.Elements["/StructTreeRoot"] = root.Reference;
    }

    public static byte[] Save(PdfDocument document)
    {
        using (document)
        {
            using var output = new MemoryStream();
            document.Save(output, false);
            return output.ToArray();
        }
    }

    /// <summary>
    /// Marques <c>SECRET-…</c> présentes dans le fichier : contenu des objets écrits (flux décompressés, chaînes),
    /// relus par PDFsharp — une marque cachée dans un objet que plus rien ne désigne est trouvée aussi.
    /// </summary>
    public static IReadOnlySet<string> Secrets(byte[] content)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        using var stream = new MemoryStream(content);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        foreach (var item in document.Internals.GetAllObjects())
        {
            Scan(item, 0);
        }

        return found;

        void Scan(PdfItem? item, int depth)
        {
            if (depth > 16)
            {
                return;
            }

            switch (item)
            {
                case PdfString text:
                    AddFrom(text.Value);
                    break;
                case PdfDictionary dictionary:
                    if (dictionary.Stream is { } data)
                    {
                        AddFrom(Encoding.Latin1.GetString(data.UnfilteredValue));
                    }

                    foreach (var value in dictionary.Elements.Values)
                    {
                        if (value is not PdfReference)
                        {
                            Scan(value, depth + 1);
                        }
                    }

                    break;
                case PdfArray array:
                    foreach (var value in array.Elements)
                    {
                        if (value is not PdfReference)
                        {
                            Scan(value, depth + 1);
                        }
                    }

                    break;
            }
        }

        void AddFrom(string text)
        {
            for (var index = text.IndexOf("SECRET-", StringComparison.Ordinal); index >= 0; index = text.IndexOf("SECRET-", index + 1, StringComparison.Ordinal))
            {
                var end = index + "SECRET-".Length;
                while (end < text.Length && char.IsAsciiLetterOrDigit(text[end]))
                {
                    end++;
                }

                found.Add(text[index..end]);
            }
        }
    }

    /// <summary>Ouvre un contenu pour l'examiner.</summary>
    public static PdfDocument Open(byte[] content) =>
        PdfReader.Open(new MemoryStream(content), PdfDocumentOpenMode.Modify);
}
