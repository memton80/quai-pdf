using System.Text;
using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf.Text;
using static QuaiPdf.Core.Pdf.PdfTextBoxes;

namespace QuaiPdf.Core.Pdf;

/// <summary>Un mot reconnu sur une page : son texte et sa place (pixels à 100 %, repère de la page affichée).</summary>
public sealed record PdfOcrWord(string Text, PdfRect Area);

/// <summary>Les mots reconnus d'une page.</summary>
public sealed record PdfOcrPage(int Page, IReadOnlyList<PdfOcrWord> Words);

/// <summary>
/// Texte des pages scannées, rendu cherchable et sélectionnable comme le fait Acrobat (« Reconnaître le texte ») : les
/// mots reconnus sont écrits sur la page en texte invisible (mode de rendu 3), chacun à sa place et étiré à sa largeur,
/// en Helvetica (police standard, rien à intégrer). L'image de la page ne change pas ; tout lecteur (Chrome, Edge,
/// Acrobat, et PDFium ici) y trouve ensuite du texte à chercher, sélectionner et copier. Les caractères que Helvetica
/// (WinAnsi) ne sait pas écrire deviennent « ? ».
/// </summary>
public static class PdfOcr
{
    private const string FontResource = "/QuaiOcr";

    /// <summary>Ajoute la couche de texte invisible des pages données ; une page sans mot est laissée telle quelle.</summary>
    public static byte[] AddTextLayer(byte[] content, IReadOnlyList<PdfOcrPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var useful = pages.Where(p => p.Words.Any(Usable)).ToList();
        if (useful.Count == 0)
        {
            throw new ArgumentException("Aucun mot à écrire.", nameof(pages));
        }

        return PdfOperations.Transform(content, document =>
        {
            var font = new PdfDictionary(document);
            font.Elements["/Type"] = new PdfName("/Font");
            font.Elements["/Subtype"] = new PdfName("/Type1");
            font.Elements["/BaseFont"] = new PdfName("/Helvetica");
            font.Elements["/Encoding"] = new PdfName("/WinAnsiEncoding");
            document.Internals.AddObject(font);

            foreach (var ocr in useful)
            {
                var page = PageAt(document, ocr.Page);
                AddFont(document, page, font);

                // L'ancien contenu est mis entre q … Q : un changement de repère qu'il laisserait derrière lui ne
                // déplace pas le texte ajouté.
                page.Contents.PrependContent().CreateStream("q\n"u8.ToArray());
                page.Contents.AppendContent().CreateStream(TextLayer(PageGeometry.Of(page), ocr.Words.Where(Usable)));
            }
        });
    }

    private static bool Usable(PdfOcrWord word) =>
        !string.IsNullOrWhiteSpace(word.Text) && word.Area.Width > 0 && word.Area.Height > 0 && Helvetica.Width(word.Text.Trim(), 1) > 0;

    /// <summary>
    /// Texte invisible : chaque mot dans son propre repère (matrice de texte), aligné sur le sens de la page affichée,
    /// haut comme son rectangle (la sélection de PDFium couvre alors le mot à l'écran) et étiré à sa largeur.
    /// </summary>
    private static byte[] TextLayer(PageGeometry geometry, IEnumerable<PdfOcrWord> words)
    {
        var stream = new MemoryStream();
        Write(stream, $"Q\nq\nBT\n3 Tr\n{FontResource} 1 Tf\n");
        var height = (Helvetica.Ascent + Helvetica.Descent) / 1000;
        foreach (var word in words)
        {
            var text = word.Text.Trim();
            var x = word.Area.X / PdfPageSize.PixelsPerPoint;
            var y = word.Area.Y / PdfPageSize.PixelsPerPoint;
            var w = word.Area.Width / PdfPageSize.PixelsPerPoint;
            var size = word.Area.Height / PdfPageSize.PixelsPerPoint / height;
            var baseline = y + (Helvetica.Ascent / 1000 * size);

            // Sens du texte et sens « vers le haut » de la page affichée, dans le repère du PDF.
            var (ox, oy) = geometry.ToUser(x, baseline);
            var (rx, ry) = geometry.ToUser(x + 1, baseline);
            var (ux, uy) = geometry.ToUser(x, baseline - 1);
            var stretch = w / Helvetica.Width(text, 1);
            Write(stream, Invariant(
                $"{(rx - ox) * stretch:0.####} {(ry - oy) * stretch:0.####} {(ux - ox) * size:0.####} {(uy - oy) * size:0.####} {ox:0.###} {oy:0.###} Tm\n"));
            Helvetica.WriteLiteral(stream, text);
            Write(stream, " Tj\n");
        }

        Write(stream, "ET\nQ\n");
        return stream.ToArray();
    }

    /// <summary>
    /// Ajoute la police aux ressources de la page, sans perdre celles qu'elle hérite de l'arbre des pages (une page sans
    /// <c>/Resources</c> propres reçoit une copie de celles de son parent).
    /// </summary>
    private static void AddFont(PdfDocument document, PdfPage page, PdfDictionary font)
    {
        if (PdfObjects.Resolve(page.Elements["/Resources"]) is not PdfDictionary resources)
        {
            resources = new PdfDictionary(document);
            if (Inherited(page) is { } parent)
            {
                foreach (var key in parent.Elements.Keys)
                {
                    resources.Elements[key] = parent.Elements[key];
                }
            }

            page.Elements["/Resources"] = resources;
        }

        if (PdfObjects.Resolve(resources.Elements["/Font"]) is not PdfDictionary fonts)
        {
            fonts = new PdfDictionary(document);
            resources.Elements["/Font"] = fonts;
        }

        fonts.Elements[FontResource] = font.Reference;
    }

    private static PdfDictionary? Inherited(PdfPage page)
    {
        var node = page.Elements.GetDictionary("/Parent");
        for (var depth = 0; node is not null && depth < PdfObjects.MaxDepth; depth++, node = node.Elements.GetDictionary("/Parent"))
        {
            if (PdfObjects.Resolve(node.Elements["/Resources"]) is PdfDictionary resources)
            {
                return resources;
            }
        }

        return null;
    }

    private static void Write(Stream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text));
}
