using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Storage;

namespace QuaiPdf.Core.ViewModels;

/// <summary>Autres commandes de pages : page blanche, page exportée en image, document divisé en fichiers d'une page.</summary>
public sealed partial class DocumentViewModel
{
    /// <summary>Résolution des images exportées (points par pouce) : nette à l'impression, raisonnable en taille.</summary>
    public const double ExportDpi = 150;

    /// <summary>Page blanche après la dernière page visée, de la même taille qu'elle.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task InsertBlankPageAsync()
    {
        var like = TargetIndices.Max();
        var position = like + 1;
        await ApplyAsync(content => PdfOperations.InsertBlank(content, position, like), _ => [position], scrollToSelection: true);
    }

    /// <summary>Image PNG de la page visée (la première sélectionnée), à <see cref="ExportDpi"/> points par pouce.</summary>
    [RelayCommand(CanExecute = nameof(CanExportImage))]
    private async Task ExportPageImageAsync()
    {
        if (Rendered is not { } rendered || _images is null)
        {
            return;
        }

        // Droit « copier le contenu » du document : respecté comme pour le texte.
        if (Text is { CanCopy: false })
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Error_ExportImageTitle"), _strings.Get("Error_ExportForbidden"));
            return;
        }

        var page = TargetIndices[0];
        var suggested = _strings.Format("Document_ImageFileName", Path.GetFileNameWithoutExtension(FileName), page + 1);
        var path = await _files.PickImageSaveLocationAsync(suggested, Path.GetDirectoryName(FilePath));
        if (path is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var width = Pages[page].Size.Width * ExportDpi / PdfPageSize.PixelsPerInch;
            var image = await rendered.RenderAsync(page, width) ?? throw new IOException("Page non dessinée.");
            await _images.SavePngAsync(path, image, ExportDpi * image.Width / width);
            _logger.LogInformation("Page exportée en image ({Width} × {Height})", image.Width, image.Height);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await ReportAsync("Error_ExportImageTitle", ex);
        }
        finally
        {
            IsBusy = false;
            RefreshCommands();
        }
    }

    private bool CanExportImage() => HasDocument && !IsBusy && _images is not null;

    /// <summary>Divise le document en fichiers d'une page, dans un dossier choisi (« nom - page 01.pdf »…).</summary>
    [RelayCommand(CanExecute = nameof(CanSplit))]
    private async Task SplitAsync()
    {
        var content = Content;
        var folder = content is null ? null : await _files.PickFolderAsync();
        if (content is null || folder is null)
        {
            return;
        }

        var digits = PageCount.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var baseName = Path.GetFileNameWithoutExtension(FileName);
        var paths = Enumerable.Range(1, PageCount)
            .Select(n => Path.Combine(folder, _strings.Format("Document_SplitFileName", baseName, n.ToString(new string('0', Math.Max(2, digits)), System.Globalization.CultureInfo.InvariantCulture))))
            .ToList();

        if (paths.FirstOrDefault(p => IsOpenElsewhere?.Invoke(p) == true || string.Equals(p, FilePath, StringComparison.OrdinalIgnoreCase)) is { } open)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Error_SplitTitle"), _strings.Format("Error_OpenInOtherTab", Path.GetFileName(open)));
            return;
        }

        var existing = paths.Count(File.Exists);
        if (existing > 0 && !await _dialogs.ConfirmAsync(
                _strings.Get("Split_ReplaceTitle"),
                _strings.Format("Split_ReplaceMessage", existing, folder),
                _strings.Get("ChangedOnDisk_Replace"),
                isDestructive: true))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() =>
            {
                var parts = PdfOperations.Split(content);
                for (var i = 0; i < parts.Count && i < paths.Count; i++)
                {
                    AtomicFile.Write(paths[i], parts[i]);
                }
            });
            _logger.LogInformation("Document divisé en {Count} fichiers", paths.Count);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await ReportAsync("Error_SplitTitle", ex);
        }
        finally
        {
            IsBusy = false;
            RefreshCommands();
        }
    }

    private bool CanSplit() => CanEdit && PageCount > 1;

    private void RefreshPageCommands()
    {
        InsertBlankPageCommand.NotifyCanExecuteChanged();
        ExportPageImageCommand.NotifyCanExecuteChanged();
        SplitCommand.NotifyCanExecuteChanged();
    }
}
