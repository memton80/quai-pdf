using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.Services;

/// <summary>Lit une image (PNG, JPEG, BMP, GIF…) en pixels BGRA, transparence comprise (décodeur de Windows).</summary>
public interface IImageReader
{
    /// <summary>Image réduite si besoin à <paramref name="maxSide"/> pixels de côté ; <c>null</c> si illisible.</summary>
    Task<PdfPageImage?> ReadAsync(string path, int maxSide);
}
