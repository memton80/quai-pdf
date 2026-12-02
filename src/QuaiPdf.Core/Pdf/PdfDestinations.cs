using PdfSharp.Pdf;
using static QuaiPdf.Core.Pdf.PdfObjects;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Destinations nommées du document (dictionnaire <c>/Dests</c> du catalogue, arbre de noms <c>/Names /Dests</c>) :
/// page désignée par une destination, retrait de celles qui visent une page orpheline.
/// </summary>
internal sealed class PdfDestinations
{
    private readonly PdfDictionary? _dests;
    private readonly PdfDictionary? _tree;
    private Dictionary<string, PdfItem>? _treeEntries;

    public PdfDestinations(PdfDictionary catalog)
    {
        _dests = catalog.Elements.GetDictionary("/Dests");
        _tree = catalog.Elements.GetDictionary("/Names")?.Elements.GetDictionary("/Dests");
    }

    /// <summary>Page visée par une destination (tableau, nom ou chaîne), ou <c>null</c>.</summary>
    public PdfDictionary? Page(PdfItem? destination) =>
        Explicit(destination) is { Elements.Count: > 0 } target && Resolve(target.Elements[0]) is PdfDictionary page && IsPage(page)
            ? page
            : null;

    /// <summary>
    /// Destination explicite (tableau : page, puis vue — <c>/XYZ</c>, <c>/Fit</c>…) d'une destination donnée telle quelle
    /// ou par son nom, ou <c>null</c>.
    /// </summary>
    public PdfArray? Explicit(PdfItem? destination)
    {
        var value = Resolve(destination) ?? destination switch
        {
            PdfName name => Resolve(_dests?.Elements[name.Value]),
            PdfString text => Lookup(text.Value),
            _ => null,
        };

        // Une destination nommée peut être un dictionnaire dont /D est le tableau.
        if (value is PdfDictionary entry && !IsPage(entry))
        {
            value = Resolve(entry.Elements["/D"]);
        }

        return value as PdfArray;
    }

    /// <summary>Retire les destinations nommées qui visent une page orpheline.</summary>
    public void Prune(Func<PdfItem?, bool> targetsOrphan)
    {
        if (_dests is not null)
        {
            foreach (var key in _dests.Elements.Keys.ToList())
            {
                if (targetsOrphan(_dests.Elements[key]))
                {
                    _dests.Elements.Remove(key);
                }
            }
        }

        var count = 0;
        if (_tree is not null)
        {
            PruneNode(_tree, 0);
        }

        void PruneNode(PdfDictionary node, int depth)
        {
            if (depth >= MaxDepth || count++ >= MaxItems)
            {
                return;
            }

            if (node.Elements.GetArray("/Names") is { } pairs)
            {
                for (var i = (pairs.Elements.Count & ~1) - 2; i >= 0; i -= 2)
                {
                    if (targetsOrphan(pairs.Elements[i + 1]))
                    {
                        pairs.Elements.RemoveAt(i + 1);
                        pairs.Elements.RemoveAt(i);
                    }
                }
            }

            foreach (var kid in Items(node.Elements["/Kids"]).Select(Resolve).OfType<PdfDictionary>())
            {
                PruneNode(kid, depth + 1);
            }
        }
    }

    private PdfObject? Lookup(string name)
    {
        if (_tree is null)
        {
            return null;
        }

        if (_treeEntries is null)
        {
            _treeEntries = [];
            var count = 0;
            Collect(_tree, 0);

            void Collect(PdfDictionary node, int depth)
            {
                if (depth >= MaxDepth || count++ >= MaxItems)
                {
                    return;
                }

                if (node.Elements.GetArray("/Names") is { } pairs)
                {
                    for (var i = 0; i + 1 < pairs.Elements.Count; i += 2)
                    {
                        if (pairs.Elements[i] is PdfString key)
                        {
                            _treeEntries.TryAdd(key.Value, pairs.Elements[i + 1]);
                        }
                    }
                }

                foreach (var kid in Items(node.Elements["/Kids"]).Select(Resolve).OfType<PdfDictionary>())
                {
                    Collect(kid, depth + 1);
                }
            }
        }

        return _treeEntries.TryGetValue(name, out var value) ? Resolve(value) : null;
    }
}
