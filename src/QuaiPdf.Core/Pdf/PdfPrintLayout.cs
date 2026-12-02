namespace QuaiPdf.Core.Pdf;

/// <summary>Place d'une page sur la feuille : rectangle (unités de l'imprimante) et quart de tour à appliquer.</summary>
/// <param name="Rotate">Quarts de tour dans le sens horaire (0 ou 1), comme le paramètre de PDFium.</param>
public readonly record struct PdfPrintPlacement(int X, int Y, int Width, int Height, int Rotate);

/// <summary>
/// Mise en page de l'impression, comme Chrome et SumatraPDF : chaque page est agrandie ou réduite pour tenir dans la
/// zone imprimable, centrée, sans être déformée ; une page à l'italienne sur une feuille à la française (ou l'inverse)
/// est tournée d'un quart de tour pour occuper la feuille.
/// </summary>
public static class PdfPrintLayout
{
    /// <param name="pageWidth">Largeur de la page affichée (rotation comprise), en n'importe quelle unité.</param>
    /// <param name="pageHeight">Hauteur de la page affichée.</param>
    /// <param name="areaX">Zone imprimable de la feuille, en unités de l'imprimante.</param>
    public static PdfPrintPlacement Fit(double pageWidth, double pageHeight, int areaX, int areaY, int areaWidth, int areaHeight)
    {
        if (pageWidth <= 0 || pageHeight <= 0 || areaWidth <= 0 || areaHeight <= 0)
        {
            return new PdfPrintPlacement(areaX, areaY, Math.Max(0, areaWidth), Math.Max(0, areaHeight), 0);
        }

        // Orientation différente de celle de la feuille : un quart de tour.
        var rotate = pageWidth > pageHeight != areaWidth > areaHeight && pageWidth != pageHeight && areaWidth != areaHeight ? 1 : 0;
        var (width, height) = rotate == 1 ? (pageHeight, pageWidth) : (pageWidth, pageHeight);
        var scale = Math.Min(areaWidth / width, areaHeight / height);
        var w = Math.Max(1, (int)Math.Round(width * scale));
        var h = Math.Max(1, (int)Math.Round(height * scale));
        return new PdfPrintPlacement(areaX + ((areaWidth - w) / 2), areaY + ((areaHeight - h) / 2), w, h, rotate);
    }

    /// <summary>
    /// Pages à imprimer (indices à partir de 0, dans l'ordre demandé) depuis les plages de la boîte d'impression
    /// (numéros à partir de 1, bornes comprises) ; une plage hors du document est ramenée dedans.
    /// </summary>
    public static IReadOnlyList<int> Pages(IEnumerable<(int From, int To)> ranges, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var pages = new List<int>();
        foreach (var (from, to) in ranges)
        {
            var start = Math.Clamp(Math.Min(from, to), 1, Math.Max(1, pageCount));
            var end = Math.Clamp(Math.Max(from, to), 1, Math.Max(1, pageCount));
            for (var page = start; page <= end && pageCount > 0 && pages.Count < 100_000; page++)
            {
                pages.Add(page - 1);
            }
        }

        return pages;
    }
}
