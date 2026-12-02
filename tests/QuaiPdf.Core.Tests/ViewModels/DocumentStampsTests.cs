using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>Signature ou image : choisie, posée dans un cadre tracé ou d'un clic, sélectionnée, supprimée, annulée.</summary>
public sealed class DocumentStampsTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeFileDialogs _files = new() { ImageToOpen = "signature.png" };
    private readonly FakeImageReader _images = new();
    private readonly DocumentViewModel _document;

    public DocumentStampsTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, _files, new FakeStrings(), new FakeClipboard(), imageReader: _images);
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task ChosenImage_IsPlacedInTheDrawnFrame()
    {
        await OpenAsync();
        await _document.ChooseImageCommand.ExecuteAsync(null);
        Assert.True(_document.IsImageToolActive);

        Assert.True(await _document.PlaceImageAsync(0, new PdfRect(10, 20, 80, 40)));

        var stamp = Assert.Single(_document.Stamps(0));
        Assert.InRange(stamp.Area.Width, 79, 81);
        Assert.False(_document.IsImageToolActive);
        Assert.Null(_document.PendingImage);
        Assert.True(_document.IsModified);
    }

    [Fact]
    public async Task SimpleClick_PlacesTheImageAtItsDefaultSize()
    {
        await OpenAsync();
        await _document.ChooseImageCommand.ExecuteAsync(null);

        await _document.PlaceImageAsync(0, new PdfRect(60, 100, 0, 0));

        // 160 points de large, sans dépasser la page (100 points de large ici).
        var stamp = Assert.Single(_document.Stamps(0));
        Assert.InRange(stamp.Area.Width, (SamplePdf.WidthOf(0) * 96 / 72) - 1, (SamplePdf.WidthOf(0) * 96 / 72) + 1);
        Assert.InRange(stamp.Area.Height, (stamp.Area.Width / 2) - 1, (stamp.Area.Width / 2) + 1);
    }

    [Fact]
    public async Task SelectedImage_IsDeleted_AndUndoBringsItBack()
    {
        await OpenAsync();
        await _document.ChooseImageCommand.ExecuteAsync(null);
        await _document.PlaceImageAsync(0, new PdfRect(10, 20, 80, 40));

        _document.SelectStamp(_document.StampAt(0, new PdfPoint(50, 40)));
        Assert.True(_document.DeleteSelectedStampCommand.CanExecute(null));
        await _document.DeleteSelectedStampCommand.ExecuteAsync(null);

        Assert.Empty(_document.Stamps(0));
        Assert.Null(_document.SelectedStamp);
        await _document.UndoCommand.ExecuteAsync(null);
        Assert.Single(_document.Stamps(0));
    }

    [Fact]
    public async Task UnreadableImage_IsReported()
    {
        _images.Image = null;
        await OpenAsync();

        await _document.ChooseImageCommand.ExecuteAsync(null);

        Assert.Equal("Image_Unreadable:signature.png", Assert.Single(_dialogs.Errors).Message);
        Assert.False(_document.IsImageToolActive);
    }

    [Fact]
    public async Task OtherTool_CancelsThePendingImage()
    {
        await OpenAsync();
        await _document.ChooseImageCommand.ExecuteAsync(null);

        _document.IsNoteToolActive = true;

        Assert.False(_document.IsImageToolActive);
        Assert.Null(_document.PendingImage);
        Assert.False(await _document.PlaceImageAsync(0, new PdfRect(10, 20, 80, 40)));
    }

    private async Task OpenAsync()
    {
        var path = _temp.File("doc.pdf");
        File.WriteAllBytes(path, SamplePdf.Create(2));
        Assert.True(await _document.OpenFileAsync(path));
    }
}
