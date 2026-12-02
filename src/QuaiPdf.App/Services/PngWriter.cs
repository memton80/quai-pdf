using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Services;
using Windows.Graphics.Imaging;

namespace QuaiPdf.App.Services;

/// <summary>
/// Image d'une page en PNG, par l'encodeur d'images de Windows (<c>BitmapEncoder</c>) : rien à embarquer. Écrite
/// dans un fichier temporaire puis mise à sa place, comme les PDF : jamais d'image à moitié écrite.
/// </summary>
internal sealed class PngWriter : IImageWriter
{
    public async Task SavePngAsync(string path, PdfPageImage image, double dpi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(image);
        var full = Path.GetFullPath(path);
        var temp = Path.Combine(Path.GetDirectoryName(full) ?? throw new IOException("Dossier introuvable."), $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, file.AsRandomAccessStream());
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)image.Width, (uint)image.Height, dpi, dpi, image.Bgra);
                await encoder.FlushAsync();
            }

            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
