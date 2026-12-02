using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.Tests.Support;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.Pdf;

/// <summary>Protection par mot de passe : copie chiffrée, copie déchiffrée avec le bon mot de passe, jamais en silence.</summary>
public sealed class PdfProtectionTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Protect_AsksThePasswordToOpen_AndKeepsThePages()
    {
        var content = PdfProtection.Protect(SamplePdf.Create(3), "sésame");

        Assert.Equal(PdfEditability.Protected, PdfOperations.Inspect(content));
        Assert.Throws<PdfPasswordException>(() => PdfTextDocument.Open(content, null));
        using var text = PdfTextDocument.Open(content, "sésame");
        Assert.Equal(3, text.PageCount);
        Assert.Contains("/V 5", System.Text.Encoding.Latin1.GetString(content), StringComparison.Ordinal);
    }

    [Fact]
    public void Protect_RefusesTooShortPasswords()
    {
        Assert.Throws<ArgumentException>(() => PdfProtection.Protect(SamplePdf.Create(1), "abc"));
    }

    [Fact]
    public void RemoveProtection_WithThePassword_GivesAnEditableCopy()
    {
        var protectedContent = PdfProtection.Protect(SamplePdf.Create(2), "sésame");

        var content = PdfProtection.RemoveProtection(protectedContent, "sésame");

        Assert.Equal(PdfEditability.Editable, PdfOperations.Inspect(content));
        Assert.Equal([0, 1], SamplePdf.Identify(content));
    }

    [Fact]
    public void RemoveProtection_TellsWrongPasswordFromOpenOnlyPassword()
    {
        var content = SamplePdf.Create(1, userPassword: "ouvrir", ownerPassword: "proprietaire");

        Assert.Equal(PdfProblem.Protected, Assert.Throws<PdfFileException>(() => PdfProtection.RemoveProtection(content, "faux")).Problem);
        Assert.Equal(PdfProblem.OwnerPasswordNeeded, Assert.Throws<PdfFileException>(() => PdfProtection.RemoveProtection(content, "ouvrir")).Problem);
        Assert.Equal(PdfEditability.Editable, PdfOperations.Inspect(PdfProtection.RemoveProtection(content, "proprietaire")));
    }

    [Fact]
    public async Task ProtectCommand_WritesAProtectedCopy_AndLeavesTheDocumentAlone()
    {
        var dialogs = new FakeDialogs { NewPassword = "sésame" };
        var files = new FakeFileDialogs { SavePath = _temp.File("copie protégée.pdf") };
        using var document = await OpenAsync(SamplePdf.Create(2), dialogs, files, new FakeRenderer());

        await document.ProtectCommand.ExecuteAsync(null);

        Assert.Equal("Document_ProtectedFileName:doc", files.SuggestedName);
        Assert.Equal(PdfEditability.Protected, PdfOperations.Inspect(File.ReadAllBytes(files.SavePath)));
        Assert.False(document.IsModified);
        Assert.Equal(PdfEditability.Editable, PdfOperations.Inspect(File.ReadAllBytes(document.FilePath!)));
    }

    [Fact]
    public async Task ProtectCommand_OntoTheOpenFile_IsRefused()
    {
        var dialogs = new FakeDialogs { NewPassword = "sésame" };
        var files = new FakeFileDialogs();
        using var document = await OpenAsync(SamplePdf.Create(1), dialogs, files, new FakeRenderer());
        files.SavePath = document.FilePath;

        await document.ProtectCommand.ExecuteAsync(null);

        Assert.Equal("Error_CopyOverOriginal", Assert.Single(dialogs.Errors).Message);
        Assert.Equal(PdfEditability.Editable, PdfOperations.Inspect(File.ReadAllBytes(document.FilePath!)));
    }

    [Fact]
    public async Task RemoveProtectionCommand_UsesTheOpeningPasswordFirst_ThenAsks()
    {
        var content = SamplePdf.Create(1, userPassword: "ouvrir", ownerPassword: "proprietaire");
        var dialogs = new FakeDialogs();
        dialogs.Passwords.Enqueue("ouvrir");
        dialogs.OwnerPasswords.Enqueue("faux");
        dialogs.OwnerPasswords.Enqueue("proprietaire");
        var files = new FakeFileDialogs { SavePath = _temp.File("libre.pdf") };
        var renderer = new FakeRenderer { RequiredPassword = "ouvrir" };
        using var document = await OpenAsync(content, dialogs, files, renderer);
        string? opened = null;
        document.OpenRequested += (_, path) => opened = path;
        Assert.True(document.RemoveProtectionCommand.CanExecute(null));

        await document.RemoveProtectionCommand.ExecuteAsync(null);

        // Le mot de passe d'ouverture ne suffisait pas : la question normale, puis, après un mot de passe faux, « encore ».
        Assert.Equal([false, true], dialogs.OwnerPasswordRetries);
        Assert.Equal(PdfEditability.Editable, PdfOperations.Inspect(File.ReadAllBytes(files.SavePath)));
        Assert.Equal(files.SavePath, opened);
        Assert.Equal(PdfEditability.Protected, document.Editability);
    }

    [Fact]
    public async Task RemoveProtection_NotOfferedForEditableDocuments()
    {
        using var document = await OpenAsync(SamplePdf.Create(1), new FakeDialogs(), new FakeFileDialogs(), new FakeRenderer());

        Assert.False(document.RemoveProtectionCommand.CanExecute(null));
    }

    private async Task<DocumentViewModel> OpenAsync(byte[] content, FakeDialogs dialogs, FakeFileDialogs files, FakeRenderer renderer)
    {
        var path = _temp.File("doc.pdf");
        File.WriteAllBytes(path, content);
        var document = new DocumentViewModel(renderer, dialogs, files, new FakeStrings(), new FakeClipboard());
        Assert.True(await document.OpenFileAsync(path));
        return document;
    }
}
