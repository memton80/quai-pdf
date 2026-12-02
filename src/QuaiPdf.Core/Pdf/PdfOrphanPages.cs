using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Pages qui ne font plus partie du document mais que d'autres objets désignent encore : page supprimée visée par un
/// signet ou un lien, page d'un autre PDF tirée par un lien d'une page extraite ou insérée (PDFsharp copie tout ce
/// qu'une page désigne). PDFsharp écrit tout objet désigné : sans ce nettoyage, le contenu d'une page « supprimée »
/// resterait dans le fichier enregistré, lisible par quiconque l'ouvre avec un éditeur de texte.
/// </summary>
/// <remarks>
/// Avant chaque écriture : les signets, liens, destinations nommées et l'action d'ouverture qui visent une de ces
/// pages sont retirés (les sous-signets d'un signet retiré remontent d'un niveau), les champs de formulaire qui n'avaient
/// de widget que sur elles aussi. Toute autre mention (structure d'un PDF balisé, articles…) est coupée. Ainsi ni ces
/// pages ni leurs annotations ne sont plus désignées, et PDFsharp ne les écrit pas.
/// </remarks>
internal static class PdfOrphanPages
{
    // Un plan, un arbre de noms ou de champs abîmé ou malveillant peut boucler ou être immense.
    private const int MaxItems = 100_000;
    private const int MaxDepth = 64;

    /// <summary>
    /// Détache les pages orphelines ; retourne leur nombre (0 : le document n'est pas modifié). Avec
    /// <paramref name="imported"/> (pages venues d'un autre PDF), une copie cachée d'une page importée elle aussi est
    /// d'abord remplacée par cette page : un lien entre deux pages extraites ensemble continue de marcher.
    /// </summary>
    public static int Detach(PdfDocument document, bool imported = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        var catalog = document.Internals.Catalog;
        var livePages = document.Pages.Cast<PdfPage>().ToList();
        var live = new HashSet<PdfObject>(livePages, ReferenceEqualityComparer.Instance);
        var orphanPages = FindOrphanPages(catalog, live);
        if (orphanPages.Count == 0)
        {
            return 0;
        }

        if (imported && RedirectCopies(catalog, orphanPages, livePages))
        {
            orphanPages = FindOrphanPages(catalog, live);
            if (orphanPages.Count == 0)
            {
                return 0;
            }
        }

        // Les annotations d'une page orpheline (widgets de formulaire, bulles…) peuvent être désignées ailleurs
        // (champs du formulaire, structure du document) : elles partent avec leur page.
        var orphans = new HashSet<PdfObject>(orphanPages, ReferenceEqualityComparer.Instance);
        foreach (var page in orphanPages)
        {
            foreach (var annotation in Items(page.Elements["/Annots"]).Select(Resolve).OfType<PdfDictionary>())
            {
                orphans.Add(annotation);
            }
        }

        var names = new NamedDestinations(catalog);
        bool TargetsOrphan(PdfItem? destination) =>
            names.Page(destination) is { } page && orphanPages.Contains(page);

        PruneOutlines(catalog, TargetsOrphan);
        foreach (var page in livePages)
        {
            PruneLinks(page, TargetsOrphan, orphans);
        }

        if (TargetsOrphan(ActionDestination(catalog.Elements["/OpenAction"])))
        {
            catalog.Elements.Remove("/OpenAction");
        }

        names.Prune(TargetsOrphan);
        PruneFields(catalog, orphans);
        Walk(catalog, target => !orphans.Contains(target), item => Resolve(item) is { } target && orphans.Contains(target) ? null : item);
        return orphanPages.Count;
    }

    /// <summary>
    /// PDFsharp importe une page avec tout ce qu'elle désigne : la page visée par un lien arrive une première fois,
    /// cachée, puis une seconde fois quand elle est importée à son tour ; les deux copies partagent le même contenu
    /// (objets déjà importés). Les mentions de la copie cachée sont reportées sur la page.
    /// </summary>
    private static bool RedirectCopies(PdfDictionary catalog, HashSet<PdfDictionary> orphanPages, List<PdfPage> livePages)
    {
        var pages = new Dictionary<PdfObject, PdfPage>(ReferenceEqualityComparer.Instance);
        foreach (var page in livePages)
        {
            if (Resolve(page.Elements["/Contents"]) is { } contents)
            {
                pages.TryAdd(contents, page);
            }
        }

        var copies = new Dictionary<PdfObject, PdfReference>(ReferenceEqualityComparer.Instance);
        foreach (var orphan in orphanPages)
        {
            if (Resolve(orphan.Elements["/Contents"]) is { } contents && pages.TryGetValue(contents, out var page)
                && page.Reference is { } reference && orphan.Elements["/Contents"] is PdfReference)
            {
                copies[orphan] = reference;
            }
        }

        if (copies.Count == 0)
        {
            return false;
        }

        Walk(catalog, target => !copies.ContainsKey(target), item =>
            Resolve(item) is { } target && copies.TryGetValue(target, out var page) ? page : item);
        return true;
    }

    /// <summary>Pages désignées par un objet du document mais absentes de ses pages.</summary>
    private static HashSet<PdfDictionary> FindOrphanPages(PdfDictionary catalog, HashSet<PdfObject> live)
    {
        var orphans = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        Walk(catalog, target =>
        {
            if (IsPage(target) && !live.Contains(target))
            {
                orphans.Add((PdfDictionary)target);
                return false;
            }

            return true;
        });
        return orphans;
    }

    /// <summary>
    /// Parcourt tout ce que désigne <paramref name="root"/>. <paramref name="enter"/> dit si un objet désigné est
    /// visité ; <paramref name="rewrite"/>, appliqué à chaque valeur, la remplace (<c>null</c> : la retire de son
    /// conteneur, clé de dictionnaire ou élément de tableau).
    /// </summary>
    private static void Walk(PdfDictionary root, Func<PdfObject, bool> enter, Func<PdfItem, PdfItem?>? rewrite = null)
    {
        var seen = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance) { root };
        var pending = new Stack<PdfObject>();
        pending.Push(root);
        while (pending.TryPop(out var current))
        {
            switch (current)
            {
                case PdfDictionary dictionary:
                    foreach (var key in dictionary.Elements.Keys.ToList())
                    {
                        if (dictionary.Elements[key] is not { } value)
                        {
                            continue;
                        }

                        var replaced = rewrite is null ? value : rewrite(value);
                        if (replaced is null)
                        {
                            dictionary.Elements.Remove(key);
                            continue;
                        }

                        if (!ReferenceEquals(replaced, value))
                        {
                            dictionary.Elements[key] = replaced;
                        }

                        Visit(replaced);
                    }

                    break;
                case PdfArray array:
                    for (var i = array.Elements.Count - 1; i >= 0; i--)
                    {
                        var value = array.Elements[i];
                        var replaced = rewrite is null ? value : rewrite(value);
                        if (replaced is null)
                        {
                            array.Elements.RemoveAt(i);
                            continue;
                        }

                        if (!ReferenceEquals(replaced, value))
                        {
                            array.Elements[i] = replaced;
                        }

                        Visit(replaced);
                    }

                    break;
            }
        }

        void Visit(PdfItem value)
        {
            var target = value switch
            {
                PdfReference reference => reference.Value,
                PdfDictionary or PdfArray => (PdfObject)value,
                _ => null,
            };

            if (target is not null && !seen.Contains(target) && enter(target))
            {
                seen.Add(target);
                pending.Push(target);
            }
        }
    }

    // ----- Plan (signets) -----

    /// <summary>Retire les signets qui visent une page orpheline ; leurs sous-signets prennent leur place.</summary>
    private static void PruneOutlines(PdfDictionary catalog, Func<PdfItem?, bool> targetsOrphan)
    {
        if (catalog.Elements.GetDictionary("/Outlines") is not { } root)
        {
            return;
        }

        var count = 0;
        var removed = false;
        var children = Keep(root, 0);
        if (!removed)
        {
            return;
        }

        if (children.Count == 0)
        {
            catalog.Elements.Remove("/Outlines");
            return;
        }

        Link(root, children);

        // Signets gardés, sous-signets compris, une fois leur parent retiré.
        List<PdfDictionary> Keep(PdfDictionary parent, int depth)
        {
            var kept = new List<PdfDictionary>();
            var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
            for (var item = parent.Elements.GetDictionary("/First");
                 item is not null && depth < MaxDepth && count++ < MaxItems && seen.Add(item);
                 item = item.Elements.GetDictionary("/Next"))
            {
                var grandChildren = Keep(item, depth + 1);
                var destination = item.Elements["/Dest"] ?? ActionDestination(item.Elements["/A"]);
                if (destination is not null && targetsOrphan(destination))
                {
                    removed = true;
                    kept.AddRange(grandChildren);
                }
                else
                {
                    if (removed)
                    {
                        Link(item, grandChildren);
                    }

                    kept.Add(item);
                }
            }

            return kept;
        }
    }

    /// <summary>Rattache <paramref name="children"/> à <paramref name="parent"/> (premier, dernier, voisins, compte).</summary>
    private static void Link(PdfDictionary parent, List<PdfDictionary> children)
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

    // ----- Liens -----

    /// <summary>Retire d'une page les liens vers une page orpheline (ils partent avec elle).</summary>
    private static void PruneLinks(PdfPage page, Func<PdfItem?, bool> targetsOrphan, HashSet<PdfObject> orphans)
    {
        if (page.Elements.GetArray("/Annots") is not { } annotations)
        {
            return;
        }

        for (var i = annotations.Elements.Count - 1; i >= 0; i--)
        {
            if (Resolve(annotations.Elements[i]) is PdfDictionary annotation
                && annotation.Elements.GetName("/Subtype") == "/Link"
                && (annotation.Elements["/Dest"] ?? ActionDestination(annotation.Elements["/A"])) is { } destination
                && targetsOrphan(destination))
            {
                annotations.Elements.RemoveAt(i);
                orphans.Add(annotation);
            }
        }
    }

    /// <summary>Destination d'une action « aller à » (dictionnaire <c>/S /GoTo</c>), ou <c>null</c>.</summary>
    private static PdfItem? ActionDestination(PdfItem? action) =>
        Resolve(action) switch
        {
            PdfDictionary dictionary when dictionary.Elements.GetName("/S") == "/GoTo" => dictionary.Elements["/D"],
            PdfArray array => array,
            _ => null,
        };

    // ----- Formulaire -----

    /// <summary>Retire les champs dont tous les widgets étaient sur des pages orphelines (avec leur valeur).</summary>
    private static void PruneFields(PdfDictionary catalog, HashSet<PdfObject> orphans)
    {
        if (catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields") is not { } fields)
        {
            return;
        }

        var count = 0;
        Prune(fields, 0);

        // Retire d'une liste les champs orphelins ; retourne vrai si elle s'est vidée.
        bool Prune(PdfArray list, int depth)
        {
            var hadItems = list.Elements.Count > 0;
            for (var i = list.Elements.Count - 1; i >= 0; i--)
            {
                if (Resolve(list.Elements[i]) is not PdfDictionary field || depth >= MaxDepth || count++ >= MaxItems)
                {
                    continue;
                }

                var emptied = orphans.Contains(field)
                    || (field.Elements.GetArray("/Kids") is { } kids && Prune(kids, depth + 1));
                if (emptied)
                {
                    list.Elements.RemoveAt(i);
                    orphans.Add(field);
                }
            }

            return hadItems && list.Elements.Count == 0;
        }
    }

    // ----- Outils -----

    private static bool IsPage(PdfObject value) =>
        value is PdfDictionary dictionary && dictionary.Elements.GetName("/Type") == "/Page";

    private static PdfObject? Resolve(PdfItem? item) => item switch
    {
        PdfReference reference => reference.Value,
        PdfObject value => value,
        _ => null,
    };

    private static IEnumerable<PdfItem> Items(PdfItem? item) =>
        Resolve(item) is PdfArray array ? array.Elements : [];

    /// <summary>
    /// Destinations nommées du document (dictionnaire <c>/Dests</c> du catalogue, arbre de noms <c>/Names /Dests</c>) :
    /// page désignée par une destination, retrait de celles qui visent une page orpheline.
    /// </summary>
    private sealed class NamedDestinations
    {
        private readonly PdfDictionary? _dests;
        private readonly PdfDictionary? _tree;
        private Dictionary<string, PdfItem>? _treeEntries;

        public NamedDestinations(PdfDictionary catalog)
        {
            _dests = catalog.Elements.GetDictionary("/Dests");
            _tree = catalog.Elements.GetDictionary("/Names")?.Elements.GetDictionary("/Dests");
        }

        /// <summary>Page visée par une destination (tableau, nom ou chaîne), ou <c>null</c>.</summary>
        public PdfDictionary? Page(PdfItem? destination)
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

            return value is PdfArray { Elements.Count: > 0 } target && Resolve(target.Elements[0]) is PdfDictionary page && IsPage(page)
                ? page
                : null;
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
}
