using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>Clic sur un lien : page visée montrée, adresse web ouverte après confirmation, le reste refusé.</summary>
public sealed class DocumentLinksTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeLauncher _launcher = new();
    private readonly DocumentViewModel _document;

    public DocumentLinksTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, new FakeFileDialogs(), new FakeStrings(), new FakeClipboard(), launcher: _launcher);
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task InternalLink_ShowsTargetPageAndPosition()
    {
        var document = LinkedPdf.Create(3);
        LinkedPdf.AddLink(document, 0, new PdfArray(document, LinkedPdf.Ref(document, 2), new PdfName("/XYZ"), new PdfInteger(0), new PdfInteger(200), new PdfInteger(0)));
        await OpenAsync(LinkedPdf.Save(document));
        RevealRequestedEventArgs? revealed = null;
        _document.RevealRequested += (_, e) => revealed = e;
        var link = _document.LinkAt(0, new PdfPoint(20, (SamplePdf.Height - 20) * 96 / 72))!;

        await _document.FollowLinkAsync(link);

        Assert.Equal(3, _document.CurrentPageNumber);
        Assert.Equal(2, revealed!.Page);
        Assert.Equal((SamplePdf.Height - 200) * 96 / 72, revealed.Area.Y, 1);
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task WebLink_OpensAfterConfirmation()
    {
        var link = await OpenWithUriAsync("https://exemple.fr/doc");

        await _document.FollowLinkAsync(link);

        Assert.Equal("Link_OpenMessage:https://exemple.fr/doc", Assert.Single(_dialogs.Confirmations).Message);
        Assert.Equal("https://exemple.fr/doc", Assert.Single(_launcher.Opened).OriginalString);
    }

    [Fact]
    public async Task WebLink_NotConfirmed_StaysClosed()
    {
        var link = await OpenWithUriAsync("https://exemple.fr/doc");
        _dialogs.ConfirmAnswer = false;

        await _document.FollowLinkAsync(link);

        Assert.Empty(_launcher.Opened);
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("C:\\Windows\\notepad.exe")]
    [InlineData("ms-settings:privacy")]
    public async Task OtherAddresses_AreRefused(string address)
    {
        var link = await OpenWithUriAsync(address);

        await _document.FollowLinkAsync(link);

        Assert.Empty(_dialogs.Confirmations);
        Assert.Empty(_launcher.Opened);
        Assert.StartsWith("Link_Refused:", Assert.Single(_dialogs.Errors).Message);
    }

    [Fact]
    public async Task LauncherFailure_IsReported()
    {
        var link = await OpenWithUriAsync("mailto:contact@exemple.fr");
        _launcher.Succeeds = false;

        await _document.FollowLinkAsync(link);

        Assert.Equal("Link_OpenFailed", Assert.Single(_dialogs.Errors).Message);
    }

    [Theory]
    [InlineData("https://exemple.fr", "https://exemple.fr/")]
    [InlineData("http://exemple.fr/a b", "http://exemple.fr/a%20b")]
    [InlineData("www.exemple.fr/doc", "https://www.exemple.fr/doc")]
    [InlineData("mailto:moi@exemple.fr", "mailto:moi@exemple.fr")]
    public void ToOpenableUri_AcceptsWebAndMail(string text, string expected)
    {
        Assert.Equal(expected, DocumentViewModel.ToOpenableUri(text)!.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://")]
    [InlineData("ftp://exemple.fr")]
    [InlineData("exemple")]
    [InlineData("")]
    public void ToOpenableUri_RefusesTheRest(string text)
    {
        Assert.Null(DocumentViewModel.ToOpenableUri(text));
    }

    private async Task<PdfLink> OpenWithUriAsync(string uri)
    {
        var document = LinkedPdf.Create(1);
        LinkedPdf.AddUriLink(document, 0, uri);
        await OpenAsync(LinkedPdf.Save(document));
        return _document.LinkAt(0, new PdfPoint(20, (SamplePdf.Height - 110) * 96 / 72))!;
    }

    private async Task OpenAsync(byte[] content)
    {
        var path = Path.Combine(_temp.Path, "liens.pdf");
        File.WriteAllBytes(path, content);
        Assert.True(await _document.OpenFileAsync(path));
    }
}
