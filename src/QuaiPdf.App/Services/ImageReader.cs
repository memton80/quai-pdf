using System.Runtime.InteropServices.WindowsRuntime;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Services;
using Windows.Graphics.Imaging;

namespace QuaiPdf.App.Services;

/// <summary>
/// Lecture d'une image (PNG, JPEG, BMP, GIF, TIFF…) par le décodeur de Windows (<c>BitmapDecoder</c>) : pixels BGRA,
/// transparence gardée (alpha non prémultiplié), réduite si elle est trop grande.
/// </summary>
internal sealed class ImageReader : IImageReader
{
    public async Task<PdfPageImage?> ReadAsync(string path, int maxSide)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        BitmapDecoder decoder;
        try
        {
            decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Pas une image que Windows sait lire.
            return null;
        }

        var width = decoder.PixelWidth;
        var height = decoder.PixelHeight;
        if (width == 0 || height == 0)
        {
            return null;
        }

        var scale = Math.Min(1, maxSide / (double)Math.Max(width, height));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(width * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(height * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.ColorManageToSRgb);
        return new PdfPageImage(data.DetachPixelData(), (int)transform.ScaledWidth, (int)transform.ScaledHeight);
    }
}
