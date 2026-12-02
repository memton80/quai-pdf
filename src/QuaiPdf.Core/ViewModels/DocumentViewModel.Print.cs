using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.ViewModels;

/// <summary>Impression du document affiché (tel qu'il serait enregistré), droit « imprimer » de l'auteur respecté.</summary>
public sealed partial class DocumentViewModel
{
    [RelayCommand(CanExecute = nameof(CanPrint))]
    private async Task PrintAsync()
    {
        var content = Content;
        if (content is null || _printer is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            using var document = await Task.Run(() => PdfiumPrinter.Open(content, Password));
            if (!document.CanPrint)
            {
                await _dialogs.ShowErrorAsync(_strings.Get("Error_PrintTitle"), _strings.Get("Error_PrintForbidden"));
                return;
            }

            await _printer.PrintAsync(document, Path.GetFileNameWithoutExtension(FileName), CurrentPageNumber);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "Impression interrompue");
            await ReportAsync("Error_PrintTitle", ex);
        }
        finally
        {
            IsBusy = false;
            RefreshCommands();
        }
    }

    private bool CanPrint() => HasDocument && !IsBusy && _printer is not null;
}
