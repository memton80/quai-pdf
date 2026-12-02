using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.Services;

/// <summary>Reconnaissance du texte d'une image de page (moteur OCR de Windows, dans l'application).</summary>
public interface IOcrService
{
    /// <summary>Langue de reconnaissance (« Français »…), ou <c>null</c> si Windows n'en a aucune d'installée.</summary>
    string? LanguageName { get; }

    /// <summary>Plus grand côté d'image que le moteur accepte, en pixels.</summary>
    int MaxImageDimension { get; }

    /// <summary>
    /// Mots de l'image, ramenés à la page affichée : rectangles en pixels à 100 % (ceux de l'image divisés par
    /// <paramref name="scale"/>).
    /// </summary>
    Task<IReadOnlyList<PdfOcrWord>> RecognizeAsync(PdfPageImage image, double scale, CancellationToken cancellationToken);
}
