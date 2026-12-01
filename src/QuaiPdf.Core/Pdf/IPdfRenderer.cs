namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Moteur d'affichage des pages (<see cref="PdfiumRenderer"/>, PDFium). Seul juge de ce qui s'affiche : un fichier
/// que PDFsharp ne sait pas réécrire peut tout de même être lu.
/// </summary>
public interface IPdfRenderer
{
    /// <summary>Prépare l'affichage d'un contenu PDF.</summary>
    /// <exception cref="PdfPasswordException">Mot de passe absent ou incorrect.</exception>
    /// <exception cref="PdfFileException">Contenu illisible.</exception>
    Task<IRenderedPdf> LoadAsync(byte[] content, string? password, CancellationToken cancellationToken = default);
}

/// <summary>Un contenu PDF prêt à être affiché ; les pages sont dessinées à la demande.</summary>
public interface IRenderedPdf : IDisposable
{
    /// <summary>Taille de chaque page, rotation comprise.</summary>
    IReadOnlyList<PdfPageSize> Pages { get; }

    /// <summary>
    /// Image d'une page à la largeur voulue (pixels physiques, plafonnée pour borner la mémoire), en arrière-plan ;
    /// <c>null</c> si la demande est abandonnée ou si ce contenu a été remplacé entre-temps.
    /// </summary>
    Task<PdfPageImage?> RenderAsync(int index, double pixelWidth, CancellationToken cancellationToken = default);
}

/// <summary>Image d'une page : pixels BGRA opaques (fond blanc), ligne après ligne, 4 octets par pixel.</summary>
public sealed record PdfPageImage(byte[] Bgra, int Width, int Height);
