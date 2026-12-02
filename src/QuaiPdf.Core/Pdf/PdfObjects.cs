using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace QuaiPdf.Core.Pdf;

/// <summary>Outils de lecture des objets PDF bruts (PDFsharp) : références, tableaux, pages, actions.</summary>
internal static class PdfObjects
{
    // Un plan, un arbre de noms ou de champs abîmé ou malveillant peut boucler ou être immense.
    public const int MaxItems = 100_000;
    public const int MaxDepth = 64;

    public static bool IsPage(PdfObject value) =>
        value is PdfDictionary dictionary && dictionary.Elements.GetName("/Type") == "/Page";

    /// <summary>L'objet désigné par une référence, l'objet lui-même sinon ; <c>null</c> pour une valeur simple.</summary>
    public static PdfObject? Resolve(PdfItem? item) => item switch
    {
        PdfReference reference => reference.Value,
        PdfObject value => value,
        _ => null,
    };

    /// <summary>Éléments d'un tableau (désigné ou non) ; aucun si ce n'est pas un tableau.</summary>
    public static IEnumerable<PdfItem> Items(PdfItem? item) =>
        Resolve(item) is PdfArray array ? array.Elements : [];

    /// <summary>Destination d'une action « aller à » (dictionnaire <c>/S /GoTo</c>), ou <c>null</c>.</summary>
    public static PdfItem? ActionDestination(PdfItem? action) =>
        Resolve(action) switch
        {
            PdfDictionary dictionary when dictionary.Elements.GetName("/S") == "/GoTo" => dictionary.Elements["/D"],
            PdfArray array => array,
            _ => null,
        };

    /// <summary>Destination d'un signet ou d'un lien : <c>/Dest</c>, sinon celle de son action <c>/A</c>.</summary>
    public static PdfItem? DestinationOf(PdfDictionary item) =>
        item.Elements["/Dest"] ?? ActionDestination(item.Elements["/A"]);
}
