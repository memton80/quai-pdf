using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.Services;

/// <summary>Écrit l'image d'une page dans un fichier PNG (encodeur d'images de Windows, dans l'application).</summary>
public interface IImageWriter
{
    /// <param name="dpi">Résolution notée dans le fichier (points par pouce).</param>
    Task SavePngAsync(string path, PdfPageImage image, double dpi);
}
