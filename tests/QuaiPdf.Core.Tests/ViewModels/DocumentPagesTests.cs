using QuaiPdf.Core.Localization;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>Page blanche, page exportée en image, document divisé en fichiers d'une page.</summary>
public sealed class DocumentPagesTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeFileDialogs _files = new();
    private readonly FakeImageWriter _images = new();
    private readonly DocumentViewModel _document;

    public DocumentPagesTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, _files, new FileNameStrings(), new FakeClipboard(), images: _images);
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task InsertBlankPage_AfterVisiblePage_AndUndoable()
    {
        await OpenAsync(SamplePdf.Create(3));
        _document.GoToPage(2);

        await _document.InsertBlankPageCommand.ExecuteAsync(null);

        Assert.Equal(4, _document.PageCount);
        Assert.Equal([0, 1, 1, 2], SamplePdf.Identify(_document.Content!));
        Assert.Equal([2], _document.SelectedIndices);
        Assert.Equal(3, _document.CurrentPageNumber);
        Assert.True(_document.IsModified);

        await _document.UndoCommand.ExecuteAsync(null);
        Assert.Equal(3, _document.PageCount);
    }

    [Fact]
    public async Task ExportPageImage_RendersTargetPageAt150Dpi()
    {
        await OpenAsync(SamplePdf.Create(3), "rapport.pdf");
        _document.GoToPage(2);
        _files.ImagePath = _temp.File("page.png");

        await _document.ExportPageImageCommand.ExecuteAsync(null);

        Assert.Equal("rapport - page 2", _files.SuggestedName);
        var (path, image, dpi) = Assert.Single(_images.Saved);
        Assert.Equal(_files.ImagePath, path);
        // Page 2 : 110 points de large, soit 229 pixels à 150 points par pouce.
        Assert.Equal((int)(SamplePdf.WidthOf(1) * 150 / 72), image.Width);
        Assert.Equal(150, dpi, 0);
    }

    [Fact]
    public async Task ExportPageImage_Cancelled_WritesNothing()
    {
        await OpenAsync(SamplePdf.Create(1));

        await _document.ExportPageImageCommand.ExecuteAsync(null);

        Assert.Empty(_images.Saved);
    }

    [Fact]
    public async Task ExportPageImage_CopyForbidden_IsRefused()
    {
        await OpenAsync(SamplePdf.CreateWithText(ownerPassword: "proprio", permitCopy: false, pages: [["Secret"]]));
        _files.ImagePath = _temp.File("page.png");

        await _document.ExportPageImageCommand.ExecuteAsync(null);

        Assert.Empty(_images.Saved);
        Assert.Equal("Error_ExportForbidden", Assert.Single(_dialogs.Errors).Message);
    }

    [Fact]
    public async Task Split_WritesOneFilePerPage()
    {
        await OpenAsync(SamplePdf.Create(3), "rapport.pdf");
        var folder = Directory.CreateDirectory(_temp.File("pages")).FullName;
        _files.FolderPath = folder;

        await _document.SplitCommand.ExecuteAsync(null);

        var written = Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["rapport - page 01.pdf", "rapport - page 02.pdf", "rapport - page 03.pdf"], written);
        Assert.Equal([1], SamplePdf.Identify(File.ReadAllBytes(Path.Combine(folder, "rapport - page 02.pdf"))));
        Assert.Empty(_dialogs.Confirmations);
        Assert.False(_document.IsModified);
    }

    [Fact]
    public async Task Split_OverExistingFiles_AsksFirst()
    {
        await OpenAsync(SamplePdf.Create(2), "rapport.pdf");
        var folder = Directory.CreateDirectory(_temp.File("pages")).FullName;
        var existing = Path.Combine(folder, "rapport - page 01.pdf");
        File.WriteAllText(existing, "ancien");
        _files.FolderPath = folder;
        _dialogs.ConfirmAnswer = false;

        await _document.SplitCommand.ExecuteAsync(null);

        Assert.Equal("Split_ReplaceMessage:1|" + folder, Assert.Single(_dialogs.Confirmations).Message);
        Assert.Equal("ancien", File.ReadAllText(existing));
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task Split_SinglePage_IsDisabled()
    {
        await OpenAsync(SamplePdf.Create(1));

        Assert.False(_document.SplitCommand.CanExecute(null));
    }

    private async Task OpenAsync(byte[] content, string name = "doc.pdf")
    {
        var path = _temp.File(name);
        File.WriteAllBytes(path, content);
        Assert.True(await _document.OpenFileAsync(path));
    }
}

/// <summary>Chaînes de test, sauf les noms de fichiers (« : » et « | » sont interdits sous Windows).</summary>
internal sealed class FileNameStrings : IStrings
{
    private readonly FakeStrings _strings = new();

    public string Get(string key) => _strings.Get(key);

    public string Format(string key, params object?[] args) => key switch
    {
        "Document_SplitFileName" => $"{args[0]} - page {args[1]}.pdf",
        "Document_ImageFileName" => $"{args[0]} - page {args[1]}",
        _ => _strings.Format(key, args),
    };
}
