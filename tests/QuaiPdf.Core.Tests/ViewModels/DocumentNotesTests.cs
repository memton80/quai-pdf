using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Services;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>Notes dans le document ouvert : poser, lire, modifier, supprimer, annuler.</summary>
public sealed class DocumentNotesTests : IDisposable
{
    private static readonly PdfPoint Place = new(100, 120);

    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly DocumentViewModel _document;

    public DocumentNotesTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, new FakeFileDialogs(), new FakeStrings(), new FakeClipboard());
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task NoteTool_PutsANoteWhereClicked_AndUndoRemovesIt()
    {
        await OpenAsync(SamplePdf.Create(2));
        _document.IsNoteToolActive = true;
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Save, "  À vérifier  "));

        Assert.True(await _document.AddNoteAsync(1, Place));

        Assert.Equal((string.Empty, true, false), Assert.Single(_dialogs.NoteQuestions));
        var note = Assert.Single(_document.Notes(1));
        Assert.Equal("À vérifier", note.Text);
        Assert.True(note.Contains(Place));
        Assert.True(_document.IsModified);

        await _document.UndoCommand.ExecuteAsync(null);
        Assert.Empty(_document.Notes(1));
    }

    [Fact]
    public async Task NoteTool_CancelledOrEmpty_PutsNothing()
    {
        await OpenAsync(SamplePdf.Create(1));
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Save, "   "));

        Assert.False(await _document.AddNoteAsync(0, Place));
        Assert.False(await _document.AddNoteAsync(0, Place));

        Assert.Empty(_document.Notes(0));
        Assert.False(_document.IsModified);
    }

    [Fact]
    public async Task OpenNote_EditsThenDeletes()
    {
        await OpenWithNoteAsync("Première");
        var note = _document.NoteAt(0, Place)!;
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Save, "Seconde"));

        await _document.OpenNoteAsync(note);

        Assert.Equal(("Première", true, true), _dialogs.NoteQuestions[^1]);
        note = Assert.Single(_document.Notes(0));
        Assert.Equal("Seconde", note.Text);

        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Delete, string.Empty));
        await _document.OpenNoteAsync(note);
        Assert.Empty(_document.Notes(0));
    }

    [Fact]
    public async Task OpenNote_EmptiedText_DeletesIt()
    {
        await OpenWithNoteAsync("Bientôt vide");
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Save, string.Empty));

        await _document.OpenNoteAsync(_document.NoteAt(0, Place)!);

        Assert.Empty(_document.Notes(0));
    }

    [Fact]
    public async Task OpenNote_InReadOnlyDocument_IsOnlyRead()
    {
        var content = Protect(QuaiPdf.Core.Pdf.PdfNotes.Add(SamplePdf.Create(1), 0, Place, "Lisible"));
        await OpenAsync(content);
        Assert.False(_document.CanEdit);
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Delete, string.Empty));

        await _document.OpenNoteAsync(_document.NoteAt(0, new PdfPoint(Place.X + 5, Place.Y + 5))!);

        Assert.Equal(("Lisible", false, false), Assert.Single(_dialogs.NoteQuestions));
        Assert.Single(_document.Notes(0));
        _document.IsNoteToolActive = true;
        Assert.False(_document.IsNoteToolActive);
    }

    [Fact]
    public async Task Tools_AreExclusive()
    {
        await OpenAsync(SamplePdf.Create(1));

        _document.IsNoteToolActive = true;
        _document.IsHighlightToolActive = true;
        Assert.False(_document.IsNoteToolActive);

        _document.IsNoteToolActive = true;
        Assert.False(_document.IsHighlightToolActive);
        _document.IsTextToolActive = true;
        Assert.False(_document.IsNoteToolActive);
    }

    /// <summary>Protège un document contre la modification (mot de passe du propriétaire seulement).</summary>
    private static byte[] Protect(byte[] content)
    {
        using var stream = new MemoryStream(content);
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
        document.SecuritySettings.OwnerPassword = "proprio";
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private async Task OpenWithNoteAsync(string text)
    {
        await OpenAsync(SamplePdf.Create(1));
        _dialogs.NoteAnswers.Enqueue(new NoteDialogResult(NoteAction.Save, text));
        Assert.True(await _document.AddNoteAsync(0, Place));
    }

    private async Task OpenAsync(byte[] content)
    {
        var path = _temp.File("notes.pdf");
        File.WriteAllBytes(path, content);
        Assert.True(await _document.OpenFileAsync(path));
    }
}
