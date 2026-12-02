using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>« Reconnaître le texte » : pages sans texte seulement, texte ensuite cherchable, annulable.</summary>
public sealed class DocumentOcrTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeOcr _ocr = new();
    private readonly DocumentViewModel _document;

    public DocumentOcrTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, new FakeFileDialogs(), new FakeStrings(), new FakeClipboard(), ocr: _ocr);
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task ScannedPages_GetSearchableText_AndUndoRemovesIt()
    {
        await OpenAsync(SamplePdf.Create(2));

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Equal(2, _ocr.Calls.Count);
        Assert.Equal(300 / 96.0, _ocr.Calls[0].Scale, 2);
        Assert.True(_document.IsModified);
        Assert.False(_document.IsRecognizing);
        Assert.Equal(string.Empty, _document.OcrProgress);
        Assert.Contains("Bonjour", _document.TextPage(1)!.AllText(), StringComparison.Ordinal);

        _document.SearchQuery = "bonjour";
        await _document.SearchCommand.ExecuteAsync(null);
        Assert.Equal(2, _document.SearchResults.Count);

        await _document.UndoCommand.ExecuteAsync(null);
        Assert.Equal(0, _document.TextPage(0)!.CharCount);
    }

    [Fact]
    public async Task SearchOnScannedPages_SuggestsRecognition()
    {
        await OpenAsync(SamplePdf.Create(2));
        _document.SearchQuery = "facture";

        await _document.SearchCommand.ExecuteAsync(null);

        Assert.Equal("Search_NoneScanned:facture", _document.SearchStatus);
    }

    [Fact]
    public async Task PagesWithText_AreLeftAlone()
    {
        await OpenAsync(SamplePdf.CreateWithText(pages: [["Déjà du texte"]]));

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Empty(_ocr.Calls);
        Assert.Equal("Ocr_NothingToDo", Assert.Single(_dialogs.Errors).Message);
        Assert.False(_document.IsModified);
    }

    [Fact]
    public async Task OnlySelectedPages_WhenSeveralAreSelected()
    {
        await OpenAsync(SamplePdf.Create(4));
        _document.SetSelection([1, 3]);

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Equal(2, _ocr.Calls.Count);
        Assert.Equal(0, _document.TextPage(0)!.CharCount);
        Assert.True(_document.TextPage(3)!.CharCount > 0);
    }

    [Fact]
    public async Task NoLanguage_IsReported()
    {
        _ocr.LanguageName = null;
        await OpenAsync(SamplePdf.Create(1));

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Equal("Ocr_Unavailable", Assert.Single(_dialogs.Errors).Message);
    }

    [Fact]
    public async Task NothingRecognized_IsReported()
    {
        _ocr.Words = [];
        await OpenAsync(SamplePdf.Create(1));

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Equal("Ocr_NoText", Assert.Single(_dialogs.Errors).Message);
        Assert.False(_document.IsModified);
    }

    [Fact]
    public async Task Cancel_StopsAndChangesNothing()
    {
        await OpenAsync(SamplePdf.Create(3));
        _ocr.DuringRecognition = () =>
        {
            Assert.True(_document.IsRecognizing);
            Assert.StartsWith("Ocr_Progress:1|3", _document.OcrProgress, StringComparison.Ordinal);
            _document.CancelRecognitionCommand.Execute(null);
        };

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        Assert.Single(_ocr.Calls);
        Assert.False(_document.IsModified);
        Assert.False(_document.IsBusy);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task LargePage_IsScaledToTheEngineLimit()
    {
        _ocr.MaxImageDimension = 500;
        await OpenAsync(SamplePdf.Create(1));

        await _document.RecognizeTextCommand.ExecuteAsync(null);

        // Page de 300 points de haut (400 pixels à 100 %) : 500 pixels au plus.
        Assert.Equal(500 / 400.0, _ocr.Calls[0].Scale, 2);
    }

    private async Task OpenAsync(byte[] content)
    {
        var path = _temp.File("scan.pdf");
        File.WriteAllBytes(path, content);
        Assert.True(await _document.OpenFileAsync(path));
    }
}
