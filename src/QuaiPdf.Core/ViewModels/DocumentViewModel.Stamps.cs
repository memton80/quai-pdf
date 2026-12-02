using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Signature ou image posée sur une page : on choisit l'image, puis on trace son cadre sur la page (un simple clic la
/// pose à sa taille par défaut). Un clic sur une image posée la sélectionne ; Suppr la retire. Chaque changement est
/// une modification du document comme les autres.
/// </summary>
public sealed partial class DocumentViewModel
{
    /// <summary>Largeur d'une image posée d'un simple clic, en points (une signature lisible).</summary>
    public const double DefaultImageWidth = 160;

    /// <summary>En dessous de cette taille (pixels à 100 %), un cadre tracé est un simple clic.</summary>
    public const double MinImageFrame = 8;

    private readonly Dictionary<int, IReadOnlyList<PdfStamp>> _stamps = [];

    /// <summary>Les tampons ont changé (contenu, sélection) : la vue redessine leur contour.</summary>
    public event EventHandler? StampsChanged;

    /// <summary>Image choisie, en attente d'être posée (outil « Image » actif).</summary>
    public PdfPageImage? PendingImage { get; private set; }

    /// <summary>Outil « Image » : tracer sur la page le cadre de l'image choisie.</summary>
    [ObservableProperty]
    public partial bool IsImageToolActive { get; set; }

    /// <summary>Tampon sélectionné (contour affiché, Suppr le retire).</summary>
    [ObservableProperty]
    public partial PdfStamp? SelectedStamp { get; private set; }

    public IReadOnlyList<PdfStamp> Stamps(int page)
    {
        if (!_stamps.TryGetValue(page, out var stamps))
        {
            stamps = TextPage(page)?.Stamps() ?? [];
            _stamps[page] = stamps;
        }

        return stamps;
    }

    /// <summary>Tampon sous ce point (le dernier posé s'ils se chevauchent), ou <c>null</c>.</summary>
    public PdfStamp? StampAt(int page, PdfPoint point) => Stamps(page).LastOrDefault(s => s.Contains(point));

    public void SelectStamp(PdfStamp? stamp)
    {
        if (SelectedStamp != stamp)
        {
            SelectedStamp = stamp;
        }
    }

    /// <summary>« Signature ou image… » : choisit l'image, puis active l'outil qui la pose.</summary>
    [RelayCommand(CanExecute = nameof(CanChooseImage))]
    private async Task ChooseImageAsync()
    {
        var path = await _files.PickImageToOpenAsync();
        if (path is null || _imageReader is null)
        {
            return;
        }

        PdfPageImage? image = null;
        try
        {
            image = await _imageReader.ReadAsync(path, PdfStamps.MaxImageSide);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            _logger.LogWarning("Image illisible ({Error})", ex.GetType().Name);
        }

        if (image is null)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Image_Title"), _strings.Format("Image_Unreadable", Path.GetFileName(path)));
            return;
        }

        PendingImage = image;
        IsImageToolActive = true;
    }

    private bool CanChooseImage() => CanEdit && _imageReader is not null;

    /// <summary>
    /// Pose l'image choisie dans le cadre tracé (pixels à 100 %) ; un cadre minuscule (simple clic) la pose à sa taille
    /// par défaut, centrée sur le clic. Retourne vrai si elle a été posée.
    /// </summary>
    public async Task<bool> PlaceImageAsync(int page, PdfRect frame)
    {
        if (PendingImage is not { } image || !CanEdit || page < 0 || page >= PageCount)
        {
            return false;
        }

        var size = Pages[page].Size;
        var ratio = image.Width / (double)image.Height;
        if (frame.Width < MinImageFrame || frame.Height < MinImageFrame)
        {
            var width = Math.Min(DefaultImageWidth * PdfPageSize.PixelsPerPoint, size.Width);
            var height = width / ratio;
            frame = new PdfRect(
                Math.Clamp(frame.X - (width / 2), 0, Math.Max(0, size.Width - width)),
                Math.Clamp(frame.Y - (height / 2), 0, Math.Max(0, size.Height - height)),
                width,
                height);
        }

        var selection = SelectedIndices;
        var area = frame;
        if (!await ApplyAsync(content => PdfStamps.Add(content, page, area, image), _ => selection, scrollToSelection: false))
        {
            return false;
        }

        PendingImage = null;
        IsImageToolActive = false;
        _logger.LogInformation("Image posée sur une page ({Width} × {Height} pixels)", image.Width, image.Height);
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedStamp))]
    private async Task DeleteSelectedStampAsync()
    {
        if (SelectedStamp is not { CanDelete: true } stamp)
        {
            return;
        }

        var selection = SelectedIndices;
        if (await ApplyAsync(content => PdfStamps.Delete(content, stamp.Page, stamp.Index), _ => selection, scrollToSelection: false))
        {
            SelectStamp(null);
        }
    }

    private bool CanDeleteSelectedStamp() => CanEdit && SelectedStamp is { CanDelete: true };

    partial void OnIsImageToolActiveChanged(bool value)
    {
        if (value && (!AcceptsTextBoxes || PendingImage is null))
        {
            IsImageToolActive = false;
        }
        else if (value)
        {
            // Un seul outil à la fois.
            IsTextToolActive = false;
            IsHighlightToolActive = false;
            IsNoteToolActive = false;
        }
        else
        {
            PendingImage = null;
        }
    }

    partial void OnSelectedStampChanged(PdfStamp? value)
    {
        if (value is not null)
        {
            SelectTextBox(null);
            SelectHighlight(null);
        }

        DeleteSelectedStampCommand.NotifyCanExecuteChanged();
        StampsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Nouveau contenu : tampons relus à la demande, sélection oubliée.</summary>
    private void ResetStamps()
    {
        _stamps.Clear();
        SelectedStamp = null;
        if (!AcceptsTextBoxes)
        {
            IsImageToolActive = false;
        }

        StampsChanged?.Invoke(this, EventArgs.Empty);
    }
}
