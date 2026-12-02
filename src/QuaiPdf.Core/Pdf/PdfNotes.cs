using System.Text;
using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf.Text;
using static QuaiPdf.Core.Pdf.PdfTextBoxes;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Une note du document (annotation <c>/Text</c>, le « post-it » d'Acrobat), qu'elle vienne de Quai PDF, d'Acrobat,
/// d'Edge ou de Firefox. <see cref="Index"/> est sa place dans la liste <c>/Annots</c> de la page.
/// </summary>
/// <param name="Area">Icône de la note, en pixels à 100 %, repère de la page affichée.</param>
/// <param name="CanEdit">Son texte peut changer et elle peut être supprimée (son auteur ne l'a pas verrouillée).</param>
public sealed record PdfNote(int Page, int Index, PdfRect Area, string Text, bool CanEdit)
{
    public bool Contains(PdfPoint point) => Area.Contains(point);
}

/// <summary>
/// Notes posées sur les pages (annotations <c>/Text</c>, ISO 32000-1, 12.5.6.4) : ajout, modification du texte et
/// suppression, avec PDFsharp, comme les autres opérations. Une note ajoutée a toujours une apparence (une petite
/// feuille jaune lignée) : Chrome et Edge ne dessinent que l'apparence. Elle garde sa taille et reste droite quel que
/// soit le zoom ou la rotation de la page (drapeaux <c>NoZoom</c> et <c>NoRotate</c>, comme Acrobat).
/// </summary>
public static class PdfNotes
{
    /// <summary>Côté de l'icône, en points.</summary>
    public const double IconSize = 20;

    public const int MaxTextLength = 10_000;

    private const int FlagNoZoom = 1 << 3;
    private const int FlagNoRotate = 1 << 4;

    /// <summary>Ajoute une note dont l'icône a son coin haut gauche en <paramref name="topLeft"/> (pixels à 100 %).</summary>
    public static byte[] Add(byte[] content, int page, PdfPoint topLeft, string text)
    {
        var normalized = Validate(text);
        return PdfOperations.Transform(content, document =>
        {
            var pdfPage = PageAt(document, page);
            var geometry = PageGeometry.Of(pdfPage);
            var x = topLeft.X / PdfPageSize.PixelsPerPoint;
            var y = topLeft.Y / PdfPageSize.PixelsPerPoint;

            // Icône là où l'on a cliqué, quelle que soit la rotation de la page.
            var (left, bottom, right, top) = geometry.ToUser(x, y, IconSize, IconSize);
            var annotation = new PdfDictionary(document);
            annotation.Elements["/Type"] = new PdfName("/Annot");
            annotation.Elements["/Subtype"] = new PdfName("/Text");
            annotation.Elements["/NM"] = new PdfString($"quaipdf-{Guid.NewGuid():N}");
            annotation.Elements["/CreationDate"] = new PdfString(DateString());
            annotation.Elements["/M"] = new PdfString(DateString());
            annotation.Elements["/F"] = new PdfInteger(FlagPrint | FlagNoZoom | FlagNoRotate);
            annotation.Elements["/Name"] = new PdfName("/Comment");
            annotation.Elements["/Open"] = new PdfBoolean(false);
            annotation.Elements["/C"] = new PdfArray(document, new PdfReal(1), new PdfReal(0.85), new PdfReal(0.2));
            annotation.Elements["/Rect"] = Numbers(document, left, bottom, right, top);
            annotation.Elements["/Contents"] = new PdfString(normalized, PdfStringEncoding.Unicode);
            if (pdfPage.Reference is { } pageReference)
            {
                annotation.Elements["/P"] = pageReference;
            }

            var appearance = new PdfDictionary(document);
            appearance.Elements["/N"] = Icon(document).Reference!;
            annotation.Elements["/AP"] = appearance;
            document.Internals.AddObject(annotation);
            Annotations(document, pdfPage, create: true)!.Elements.Add(annotation.Reference!);
        });
    }

    /// <summary>Change le texte d'une note ; le reste (auteur, dates de création, place, icône) est gardé.</summary>
    /// <exception cref="InvalidOperationException">Ce n'est pas une note, ou son auteur l'a verrouillée.</exception>
    public static byte[] Update(byte[] content, int page, int index, string text)
    {
        var normalized = Validate(text);
        return PdfOperations.Transform(content, document =>
        {
            var annotation = NoteAt(document, PageAt(document, page), index);
            if ((annotation.Elements.GetInteger("/F") & (FlagReadOnly | FlagLockedContents)) != 0)
            {
                throw new InvalidOperationException("L'auteur de cette note en a verrouillé le texte.");
            }

            annotation.Elements["/Contents"] = new PdfString(normalized, PdfStringEncoding.Unicode);
            annotation.Elements["/M"] = new PdfString(DateString());

            // Le texte enrichi d'Acrobat ne correspondrait plus.
            annotation.Elements.Remove("/RC");
        });
    }

    /// <summary>Supprime une note, avec sa bulle (<c>/Popup</c>) et les réponses qui s'y rattachent (<c>/IRT</c>).</summary>
    /// <exception cref="InvalidOperationException">Ce n'est pas une note, ou son auteur l'a verrouillée.</exception>
    public static byte[] Delete(byte[] content, int page, int index)
    {
        return PdfOperations.Transform(content, document =>
        {
            var pdfPage = PageAt(document, page);
            var annotation = NoteAt(document, pdfPage, index);
            if ((annotation.Elements.GetInteger("/F") & (FlagReadOnly | FlagLocked)) != 0)
            {
                throw new InvalidOperationException("L'auteur de cette note l'a verrouillée.");
            }

            Remove(document, pdfPage, annotation);
        });
    }

    /// <summary>Texte d'une note : fins de ligne unifiées, sans espaces autour.</summary>
    public static string Clean(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();

    private static string Validate(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = Clean(text);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("Une note a besoin d'un texte.", nameof(text));
        }

        return normalized.Length <= MaxTextLength ? normalized : normalized[..MaxTextLength];
    }

    private static PdfDictionary NoteAt(PdfDocument document, PdfPage page, int index)
    {
        var annotations = Annotations(document, page, create: false);
        if (annotations is null || index < 0 || index >= annotations.Elements.Count
            || PdfObjects.Resolve(annotations.Elements[index]) is not PdfDictionary annotation
            || annotation.Elements.GetName("/Subtype") != "/Text")
        {
            throw new InvalidOperationException("Cette note n'existe plus dans le document.");
        }

        return annotation;
    }

    /// <summary>Icône : une feuille jaune bordée de brun, trois lignes d'écriture (comme celle d'Acrobat).</summary>
    private static PdfDictionary Icon(PdfDocument document)
    {
        var form = new PdfDictionary(document);
        form.Elements["/Type"] = new PdfName("/XObject");
        form.Elements["/Subtype"] = new PdfName("/Form");
        form.Elements["/FormType"] = new PdfInteger(1);
        form.Elements["/BBox"] = new PdfArray(document, new PdfInteger(0), new PdfInteger(0), new PdfInteger(20), new PdfInteger(20));
        form.Elements["/Resources"] = new PdfDictionary(document);
        form.CreateStream(Encoding.ASCII.GetBytes(
            "1 0.85 0.2 rg 0.45 0.33 0.05 RG 1 w\n0.5 0.5 19 19 re B\n0.8 w 4 14.5 m 16 14.5 l 4 10.5 m 16 10.5 l 4 6.5 m 12 6.5 l S\n"));
        document.Internals.AddObject(form);
        return form;
    }
}
