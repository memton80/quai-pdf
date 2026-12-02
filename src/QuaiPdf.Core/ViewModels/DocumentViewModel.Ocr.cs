using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Reconnaissance du texte des pages scannées (OCR, moteur de Windows) : le texte reconnu est ajouté aux pages en
/// couche invisible, comme le fait Acrobat ; il se cherche, se sélectionne et se copie ensuite comme le reste. Une
/// modification du document comme les autres (annuler, enregistrer).
/// </summary>
public sealed partial class DocumentViewModel
{
    /// <summary>Résolution de l'image donnée au moteur (points par pouce) : 300, la valeur conseillée pour l'OCR.</summary>
    public const double OcrDpi = 300;

    private CancellationTokenSource? _ocrCancellation;

    /// <summary>Reconnaissance en cours (barre d'état : avancement et « Annuler »).</summary>
    [ObservableProperty]
    public partial bool IsRecognizing { get; private set; }

    /// <summary>« Reconnaissance du texte : page 3 sur 12 ».</summary>
    [ObservableProperty]
    public partial string OcrProgress { get; private set; } = string.Empty;

    /// <summary>
    /// Reconnaît le texte des pages qui n'en ont pas : les pages sélectionnées s'il y en a plusieurs, sinon tout le
    /// document. Les pages qui ont déjà du texte ne sont pas touchées.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRecognizeText))]
    private async Task RecognizeTextAsync()
    {
        if (_ocr is null || Rendered is not { } rendered)
        {
            return;
        }

        if (_ocr.LanguageName is null)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Ocr_Title"), _strings.Get("Ocr_Unavailable"));
            return;
        }

        var candidates = SelectedIndices.Count > 1 ? SelectedIndices : [.. Enumerable.Range(0, PageCount)];
        var pages = candidates.Where(p => TextPage(p) is { CharCount: 0 }).ToList();
        if (pages.Count == 0)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Ocr_Title"), _strings.Get("Ocr_NothingToDo"));
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _ocrCancellation = cancellation;
        var results = new List<PdfOcrPage>();
        IsBusy = true;
        IsRecognizing = true;
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                OcrProgress = _strings.Format("Ocr_Progress", i + 1, pages.Count);
                var page = pages[i];
                var size = Pages[page].Size;
                var scale = Math.Min(OcrDpi / PdfPageSize.PixelsPerInch, _ocr.MaxImageDimension / Math.Max(size.Width, size.Height));
                var image = await rendered.RenderAsync(page, size.Width * scale, cancellation.Token);
                if (image is null)
                {
                    continue;
                }

                var words = await _ocr.RecognizeAsync(image, image.Width / size.Width, cancellation.Token);
                if (words.Count > 0)
                {
                    results.Add(new PdfOcrPage(page, words));
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Reconnaissance du texte annulée");
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await ReportAsync("Ocr_Title", ex);
            return;
        }
        finally
        {
            _ocrCancellation = null;
            IsRecognizing = false;
            OcrProgress = string.Empty;
            IsBusy = false;
            RefreshCommands();
        }

        _logger.LogInformation(
            "Texte reconnu sur {Pages} page(s) sur {Asked} ({Words} mots)", results.Count, pages.Count, results.Sum(r => r.Words.Count));
        if (results.Count == 0)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Ocr_Title"), _strings.Get("Ocr_NoText"));
            return;
        }

        var selection = SelectedIndices;
        await ApplyAsync(content => PdfOcr.AddTextLayer(content, results), _ => selection, scrollToSelection: false);
    }

    private bool CanRecognizeText() => CanEdit && _ocr is not null;

    /// <summary>Arrête la reconnaissance en cours (rien n'est ajouté au document).</summary>
    [RelayCommand]
    private void CancelRecognition() => _ocrCancellation?.Cancel();
}
