using CommunityToolkit.Mvvm.ComponentModel;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Services;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Notes (le « post-it » d'Acrobat) : l'outil « Note » en pose une d'un clic ; un clic sur une note l'ouvre pour la
/// lire, la modifier ou la supprimer. Chaque changement est une modification du document comme les autres.
/// </summary>
public sealed partial class DocumentViewModel
{
    private readonly Dictionary<int, IReadOnlyList<PdfNote>> _notes = [];

    /// <summary>Outil « Note » : un clic sur une page y pose une note.</summary>
    [ObservableProperty]
    public partial bool IsNoteToolActive { get; set; }

    /// <summary>Notes d'une page (du contenu affiché), lues à la première demande.</summary>
    public IReadOnlyList<PdfNote> Notes(int page)
    {
        if (!_notes.TryGetValue(page, out var notes))
        {
            notes = TextPage(page)?.Notes() ?? [];
            _notes[page] = notes;
        }

        return notes;
    }

    /// <summary>Note sous ce point (la dernière posée si elles se chevauchent), ou <c>null</c>.</summary>
    public PdfNote? NoteAt(int page, PdfPoint point) => Notes(page).LastOrDefault(n => n.Contains(point));

    /// <summary>Outil « Note » : demande le texte, puis pose la note à cet endroit. Retourne vrai si elle a été posée.</summary>
    public async Task<bool> AddNoteAsync(int page, PdfPoint point)
    {
        if (!CanEdit)
        {
            return false;
        }

        var result = await _dialogs.EditNoteAsync(string.Empty, canEdit: true, canDelete: false);
        var text = PdfNotes.Clean(result.Text);
        if (result.Action != NoteAction.Save || text.Length == 0)
        {
            return false;
        }

        // L'icône est centrée sur le clic, sans déborder de la page.
        var size = PdfNotes.IconSize * PdfPageSize.PixelsPerPoint;
        var bounds = page >= 0 && page < Pages.Count ? Pages[page].Size : new PdfPageSize(size, size);
        var topLeft = new PdfPoint(
            Math.Clamp(point.X - (size / 2), 0, Math.Max(0, bounds.Width - size)),
            Math.Clamp(point.Y - (size / 2), 0, Math.Max(0, bounds.Height - size)));
        var selection = SelectedIndices;
        return await ApplyAsync(content => PdfNotes.Add(content, page, topLeft, text), _ => selection, scrollToSelection: false);
    }

    /// <summary>Ouvre une note : la lire, et si le document et son auteur le permettent, la modifier ou la supprimer.</summary>
    public async Task OpenNoteAsync(PdfNote note)
    {
        ArgumentNullException.ThrowIfNull(note);
        var editable = note.CanEdit && CanEdit;
        var result = await _dialogs.EditNoteAsync(note.Text, editable, canDelete: editable);
        if (!editable)
        {
            return;
        }

        var text = PdfNotes.Clean(result.Text);
        var selection = SelectedIndices;
        switch (result.Action)
        {
            case NoteAction.Delete:
            case NoteAction.Save when text.Length == 0:
                await ApplyAsync(content => PdfNotes.Delete(content, note.Page, note.Index), _ => selection, scrollToSelection: false);
                break;
            case NoteAction.Save when text != note.Text:
                await ApplyAsync(content => PdfNotes.Update(content, note.Page, note.Index, text), _ => selection, scrollToSelection: false);
                break;
        }
    }

    partial void OnIsNoteToolActiveChanged(bool value)
    {
        if (value && !AcceptsTextBoxes)
        {
            IsNoteToolActive = false;
        }
        else if (value)
        {
            // Un seul outil à la fois.
            IsTextToolActive = false;
            IsHighlightToolActive = false;
            IsImageToolActive = false;
        }
    }

    /// <summary>Nouveau contenu : notes relues à la demande.</summary>
    private void ResetNotes()
    {
        _notes.Clear();
        if (!AcceptsTextBoxes)
        {
            IsNoteToolActive = false;
        }
    }
}
