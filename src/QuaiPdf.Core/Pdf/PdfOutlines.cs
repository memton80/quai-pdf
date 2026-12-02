using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using static QuaiPdf.Core.Pdf.PdfObjects;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Un signet lu dans un document : titre, page visée (indice, -1 si aucune), vue (<c>/XYZ</c>, <c>/Fit</c>…), ouvert
/// ou refermé, couleur et style, sous-signets.
/// </summary>
internal sealed record PdfOutlineEntry(
    string Title, int Page, IReadOnlyList<PdfItem> View, bool Open, IReadOnlyList<PdfItem>? Color, int? Style, IReadOnlyList<PdfOutlineEntry> Children);

/// <summary>
/// Plan du document (signets), manipulé dans les objets bruts du PDF (PDFsharp) : recopié avec les pages qu'on extrait
/// ou qu'on insère, relié quand un signet disparaît.
/// </summary>
internal static class PdfOutlines
{
    /// <summary>Plan d'un document, pages désignées par leur indice.</summary>
    public static IReadOnlyList<PdfOutlineEntry> Read(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var catalog = document.Internals.Catalog;
        if (catalog.Elements.GetDictionary("/Outlines") is not { } root)
        {
            return [];
        }

        var pages = new Dictionary<PdfObject, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < document.PageCount; i++)
        {
            pages.TryAdd(document.Pages[i], i);
        }

        var destinations = new PdfDestinations(catalog);
        var count = 0;
        return ReadChildren(root, 0);

        List<PdfOutlineEntry> ReadChildren(PdfDictionary parent, int depth)
        {
            var entries = new List<PdfOutlineEntry>();
            var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
            for (var item = parent.Elements.GetDictionary("/First");
                 item is not null && depth < MaxDepth && count++ < MaxItems && seen.Add(item);
                 item = item.Elements.GetDictionary("/Next"))
            {
                var target = destinations.Explicit(DestinationOf(item));
                var page = target is { Elements.Count: > 0 } && Resolve(target.Elements[0]) is { } dictionary
                    && pages.TryGetValue(dictionary, out var index) ? index : -1;
                entries.Add(new PdfOutlineEntry(
                    item.Elements.GetString("/Title"),
                    page,
                    View(target),
                    item.Elements.GetInteger("/Count") > 0,
                    item.Elements["/C"] is PdfArray { Elements.Count: 3 } color && color.Elements.All(IsNumber) ? [.. color.Elements] : null,
                    item.Elements["/F"] is PdfInteger style ? style.Value : null,
                    ReadChildren(item, depth + 1)));
            }

            return entries;
        }

        // Vue de la destination (après la page) : seulement des noms et des nombres, jamais d'objet désigné.
        static IReadOnlyList<PdfItem> View(PdfArray? target)
        {
            var view = target?.Elements.Skip(1).ToList() ?? [];
            return view is [PdfName, ..] && view.All(v => v is PdfName or PdfNull || IsNumber(v)) ? view : [new PdfName("/Fit")];
        }

        static bool IsNumber(PdfItem item) => item is PdfInteger or PdfReal or PdfLongInteger;
    }

    /// <summary>
    /// Ajoute des signets au plan de <paramref name="document"/> (créé au besoin), avant le signet de premier niveau
    /// <paramref name="insertAt"/> (à la fin si hors de la liste). <paramref name="pageOf"/> donne la page du document
    /// qui correspond à la page d'un signet ; un signet sans page dans le document disparaît, ses sous-signets prennent
    /// sa place. Retourne le nombre de signets de premier niveau ajoutés.
    /// </summary>
    public static int Add(PdfDocument document, IReadOnlyList<PdfOutlineEntry> entries, Func<int, PdfPage?> pageOf, int insertAt = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pageOf);
        var created = Build(entries);
        if (created.Count == 0)
        {
            return 0;
        }

        var catalog = document.Internals.Catalog;
        if (catalog.Elements.GetDictionary("/Outlines") is not { Reference: not null } root)
        {
            root = new PdfDictionary(document);
            root.Elements["/Type"] = new PdfName("/Outlines");
            document.Internals.AddObject(root);
            catalog.Elements["/Outlines"] = root.Reference;
        }

        var children = TopLevel(root);
        children.InsertRange(Math.Clamp(insertAt, 0, children.Count), created);
        Link(root, children);
        return created.Count;

        List<PdfDictionary> Build(IReadOnlyList<PdfOutlineEntry> list)
        {
            var built = new List<PdfDictionary>();
            foreach (var entry in list)
            {
                var children = Build(entry.Children);
                var page = entry.Page >= 0 ? pageOf(entry.Page) : null;
                if (page?.Reference is null && (entry.Page >= 0 || children.Count == 0))
                {
                    // Page restée de côté (ou signet qui ne mène nulle part, sans sous-signets) : ses sous-signets remontent.
                    built.AddRange(children);
                    continue;
                }

                var item = new PdfDictionary(document);
                item.Elements["/Title"] = new PdfString(entry.Title, PdfStringEncoding.Unicode);
                if (page?.Reference is { } reference)
                {
                    var destination = new PdfArray(document, reference);
                    foreach (var value in entry.View)
                    {
                        destination.Elements.Add(value.Clone());
                    }

                    item.Elements["/Dest"] = destination;
                }

                if (entry.Color is { } color)
                {
                    item.Elements["/C"] = new PdfArray(document, [.. color.Select(c => c.Clone())]);
                }

                if (entry.Style is { } style)
                {
                    item.Elements["/F"] = new PdfInteger(style);
                }

                if (!entry.Open && children.Count > 0)
                {
                    item.Elements["/Count"] = new PdfInteger(-1);
                }

                document.Internals.AddObject(item);
                Link(item, children);
                built.Add(item);
            }

            return built;
        }
    }

    /// <summary>
    /// Place qu'un signet visant la page <paramref name="page"/> prend parmi les signets de premier niveau : devant le
    /// premier qui vise une page plus loin.
    /// </summary>
    public static int TopLevelIndexFor(PdfDocument document, int page)
    {
        ArgumentNullException.ThrowIfNull(document);
        var entries = Read(document);
        var index = 0;
        for (; index < entries.Count; index++)
        {
            if (entries[index].Page >= page)
            {
                break;
            }
        }

        return index;
    }

    /// <summary>Signets de premier niveau du plan (ceux qu'on peut relier).</summary>
    private static List<PdfDictionary> TopLevel(PdfDictionary root)
    {
        var items = new List<PdfDictionary>();
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        for (var item = root.Elements.GetDictionary("/First");
             item is not null && items.Count < MaxItems && seen.Add(item);
             item = item.Elements.GetDictionary("/Next"))
        {
            items.Add(item);
        }

        return items;
    }

    /// <summary>Rattache <paramref name="children"/> à <paramref name="parent"/> (premier, dernier, voisins, compte).</summary>
    public static void Link(PdfDictionary parent, List<PdfDictionary> children)
    {
        if (children.Any(c => c.Reference is null) || parent.Reference is null)
        {
            // Signets écrits directement (hors norme) : laissés tels quels, leurs mentions de pages orphelines seront coupées.
            return;
        }

        if (children.Count == 0)
        {
            parent.Elements.Remove("/First");
            parent.Elements.Remove("/Last");
            parent.Elements.Remove("/Count");
            return;
        }

        parent.Elements["/First"] = children[0].Reference;
        parent.Elements["/Last"] = children[^1].Reference;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            child.Elements["/Parent"] = parent.Reference;
            SetOrRemove(child, "/Prev", i > 0 ? children[i - 1].Reference : null);
            SetOrRemove(child, "/Next", i < children.Count - 1 ? children[i + 1].Reference : null);
        }

        // Compte (ISO 32000-1, 12.3.3) : descendants visibles, négatif si l'entrée est refermée ; la racine est ouverte.
        var visible = children.Sum(c => 1 + Math.Max(0, c.Elements.GetInteger("/Count")));
        var closed = parent.Elements.GetName("/Type") != "/Outlines" && parent.Elements.GetInteger("/Count") < 0;
        parent.Elements["/Count"] = new PdfInteger(closed ? -visible : visible);

        static void SetOrRemove(PdfDictionary item, string key, PdfReference? value)
        {
            if (value is null)
            {
                item.Elements.Remove(key);
            }
            else
            {
                item.Elements[key] = value;
            }
        }
    }
}
