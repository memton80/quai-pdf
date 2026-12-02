using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.ViewModels;

/// <summary>Volet « Formulaire » : champs listés, valeurs écrites dans le document dès qu'on les change, annulables.</summary>
public sealed class DocumentFormTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly DocumentViewModel _document;

    public DocumentFormTests()
    {
        _document = new DocumentViewModel(new FakeRenderer(), _dialogs, new FakeFileDialogs(), new FakeStrings(), new FakeClipboard());
    }

    public void Dispose()
    {
        _document.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task Fields_AreListedWithTheirValues()
    {
        await OpenAsync(FormPdf.Create());

        await _document.RefreshFormAsync();

        Assert.True(_document.HasFormFields);
        Assert.Equal(8, _document.FormFields.Count);
        Assert.Equal(("Nom complet", "Dupont"), (_document.FormFields[0].Label, _document.FormFields[0].Text));
        Assert.False(_document.FormFields[2].IsChecked);
        Assert.Equal(1, _document.FormFields[3].SelectedIndex);
        Assert.Equal(["France", "Belgique"], _document.FormFields[4].Choices);
        Assert.False(_document.FormFields[6].IsEnabled);
        Assert.True(_document.FormFields[0].IsEnabled);
    }

    [Fact]
    public async Task ChangingAValue_WritesItIntoTheDocument_AndUndoRestoresIt()
    {
        await OpenAsync(FormPdf.Create());
        await _document.RefreshFormAsync();
        var nom = _document.FormFields[0];

        nom.Text = "Martin";
        await WaitAsync(() => !_document.IsBusy && _document.IsModified);
        await _document.RefreshFormAsync();

        Assert.Equal("Martin", PdfForms.Read(_document.Content!)[0].Value);
        Assert.Same(nom, _document.FormFields[0]);
        Assert.Equal("Martin", nom.Text);

        await _document.UndoCommand.ExecuteAsync(null);
        await _document.RefreshFormAsync();
        Assert.Equal("Dupont", nom.Text);
    }

    [Fact]
    public async Task CheckBoxRadioAndList_WriteTheirExportValues()
    {
        await OpenAsync(FormPdf.Create());
        await _document.RefreshFormAsync();

        _document.FormFields[2].IsChecked = true;
        await WaitAsync(() => !_document.IsBusy && PdfForms.Read(_document.Content!)[2].Value == "Oui");
        await _document.RefreshFormAsync();

        _document.FormFields[3].SelectedIndex = 0;
        await WaitAsync(() => !_document.IsBusy && PdfForms.Read(_document.Content!)[3].Value == "S");
        await _document.RefreshFormAsync();

        _document.FormFields[4].SelectedIndex = 1;
        await WaitAsync(() => !_document.IsBusy && PdfForms.Read(_document.Content!)[4].Value == "BE");
        await _document.RefreshFormAsync();

        Assert.True(_document.FormFields[2].IsChecked);
        Assert.Equal(1, _document.FormFields[4].SelectedIndex);
    }

    [Fact]
    public async Task ValuesChangedTogether_AreAllWritten()
    {
        await OpenAsync(FormPdf.Create());
        await _document.RefreshFormAsync();

        _document.FormFields[0].Text = "Martin";
        _document.FormFields[2].IsChecked = true;
        _document.FormFields[4].SelectedIndex = 1;

        await WaitAsync(() => !_document.IsBusy && PdfForms.Read(_document.Content!) is [{ Value: "Martin" }, _, { Value: "Oui" }, _, { Value: "BE" }, ..]);
    }

    [Fact]
    public async Task ReadOnlyDocument_FieldsCannotBeFilled()
    {
        var content = FormPdf.Create();
        using (var stream = new MemoryStream(content))
        using (var pdf = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify))
        {
            pdf.SecuritySettings.OwnerPassword = "proprio";
            using var output = new MemoryStream();
            pdf.Save(output, false);
            content = output.ToArray();
        }

        await OpenAsync(content);
        await _document.RefreshFormAsync();

        // PDFsharp ne lit pas un document protégé sans son mot de passe : rien à remplir ici.
        Assert.All(_document.FormFields, f => Assert.False(f.IsEnabled));
    }

    [Fact]
    public async Task DocumentWithoutForm_HasNoFields()
    {
        await OpenAsync(SamplePdf.Create(1));

        await _document.RefreshFormAsync();

        Assert.False(_document.HasFormFields);
        Assert.Empty(_document.FormFields);
    }

    [Fact]
    public async Task FocusingAField_ShowsItsPage()
    {
        await OpenAsync(FormPdf.Create());
        await _document.RefreshFormAsync();
        RevealRequestedEventArgs? revealed = null;
        _document.RevealRequested += (_, e) => revealed = e;

        _document.FormFields[0].Reveal();

        Assert.Equal(0, revealed!.Page);
        Assert.Equal(_document.FormFields[0].Field.Area, revealed.Area);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    private async Task OpenAsync(byte[] content)
    {
        var path = _temp.File("formulaire.pdf");
        File.WriteAllBytes(path, content);
        Assert.True(await _document.OpenFileAsync(path));
    }
}
