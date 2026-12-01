using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using QuaiPdf.Core.Pdf;

namespace QuaiPdf.App.Services;

/// <summary>Images des pages dessinées par PDFium, pour l'écran.</summary>
internal static class PageImages
{
    /// <summary>
    /// Image affichable d'une page : les pixels de PDFium (BGRA opaques) sont copiés tels quels, sans encodage.
    /// À appeler depuis le fil d'interface.
    /// </summary>
    public static WriteableBitmap ToBitmap(PdfPageImage page)
    {
        var bitmap = new WriteableBitmap(page.Width, page.Height);
        page.Bgra.CopyTo(bitmap.PixelBuffer);
        bitmap.Invalidate();
        return bitmap;
    }
}
