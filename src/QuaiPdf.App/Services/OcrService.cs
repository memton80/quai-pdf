using System.Runtime.InteropServices.WindowsRuntime;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Services;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace QuaiPdf.App.Services;

/// <summary>
/// Reconnaissance du texte par le moteur OCR de Windows (<c>Windows.Media.Ocr</c>) : rien à embarquer, aucune
/// connexion, dans les langues installées dans Windows (celles du profil de l'utilisateur).
/// </summary>
internal sealed class OcrService : IOcrService
{
    private readonly Lazy<OcrEngine?> _engine = new(OcrEngine.TryCreateFromUserProfileLanguages);

    public string? LanguageName => _engine.Value?.RecognizerLanguage.DisplayName;

    public int MaxImageDimension => (int)OcrEngine.MaxImageDimension;

    public async Task<IReadOnlyList<PdfOcrWord>> RecognizeAsync(PdfPageImage image, double scale, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        var engine = _engine.Value ?? throw new InvalidOperationException("Aucune langue de reconnaissance installée dans Windows.");
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            image.Bgra.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);
        var words = new List<PdfOcrWord>();
        foreach (var line in result.Lines)
        {
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                words.Add(new PdfOcrWord(word.Text, new PdfRect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale)));
            }
        }

        return words;
    }
}
