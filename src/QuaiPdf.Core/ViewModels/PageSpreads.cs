namespace QuaiPdf.Core.ViewModels;

/// <summary>Place d'une page dans la zone de lecture (pixels indépendants, à partir du coin haut gauche).</summary>
public readonly record struct PageSlot(double X, double Y, double Width, double Height)
{
    public double Bottom => Y + Height;
}

/// <summary>
/// Disposition des pages par rangées (une page, ou deux côte à côte comme un livre ouvert) : chaque rangée est centrée,
/// aussi haute que sa plus haute page, les pages alignées en haut. Calcul pur, sans interface, pour la disposition
/// virtualisée de l'application.
/// </summary>
public static class PageSpreads
{
    /// <param name="sizes">Taille affichée de chaque page.</param>
    /// <param name="columns">Pages par rangée (1 ou 2).</param>
    /// <param name="spacing">Espace entre deux pages, en largeur comme en hauteur.</param>
    public static (IReadOnlyList<PageSlot> Slots, double Width, double Height) Arrange(
        IReadOnlyList<(double Width, double Height)> sizes, int columns, double spacing)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        columns = Math.Max(1, columns);
        var rows = (sizes.Count + columns - 1) / columns;
        var rowWidths = new double[rows];
        var rowHeights = new double[rows];
        for (var i = 0; i < sizes.Count; i++)
        {
            var row = i / columns;
            rowWidths[row] += sizes[i].Width + (i % columns > 0 ? spacing : 0);
            rowHeights[row] = Math.Max(rowHeights[row], sizes[i].Height);
        }

        var width = rows == 0 ? 0 : rowWidths.Max();
        var slots = new PageSlot[sizes.Count];
        var y = 0.0;
        for (var row = 0; row < rows; row++)
        {
            var x = (width - rowWidths[row]) / 2;
            for (var i = row * columns; i < Math.Min(sizes.Count, (row + 1) * columns); i++)
            {
                slots[i] = new PageSlot(x, y, sizes[i].Width, sizes[i].Height);
                x += sizes[i].Width + spacing;
            }

            y += rowHeights[row] + (row < rows - 1 ? spacing : 0);
        }

        return (slots, width, y);
    }
}
