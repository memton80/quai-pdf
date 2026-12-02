using QuaiPdf.Core.Localization;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Services;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Tests.Support;

/// <summary>Chaînes de test : la clé, suivie des arguments.</summary>
public sealed class FakeStrings : IStrings
{
    public string Get(string key) => key;

    public string Format(string key, params object?[] args) => args.Length == 0 ? key : $"{key}:{string.Join("|", args)}";
}

/// <summary>
/// Moteur d'affichage de test : tailles lues avec PDFsharp. <see cref="RequiredPassword"/> simule un document chiffré
/// (le moteur d'affichage demande alors un mot de passe).
/// </summary>
public sealed class FakeRenderer : IPdfRenderer
{
    public string? RequiredPassword { get; set; }

    public int Loads { get; private set; }

    public List<FakeRendered> Created { get; } = [];

    public Task<IRenderedPdf> LoadAsync(byte[] content, string? password, CancellationToken cancellationToken = default)
    {
        Loads++;
        if (RequiredPassword is not null && password != RequiredPassword)
        {
            throw new PdfPasswordException("Mot de passe requis.");
        }

        IReadOnlyList<PdfPageSize> sizes;
        try
        {
            sizes = PdfOperations.PageSizes(content);
        }
        catch (PdfFileException) when (RequiredPassword is not null)
        {
            // PDFsharp ne lit pas sans mot de passe : une page de taille fixe suffit au test.
            sizes = [new PdfPageSize(100, 200)];
        }

        var rendered = new FakeRendered(sizes);
        Created.Add(rendered);
        return Task.FromResult<IRenderedPdf>(rendered);
    }
}

public sealed class FakeRendered(IReadOnlyList<PdfPageSize> pages) : IRenderedPdf
{
    public IReadOnlyList<PdfPageSize> Pages { get; } = pages;

    public bool Disposed { get; private set; }

    /// <summary>Page blanche d'un pixel de haut : les view-models ne regardent jamais les images.</summary>
    public Task<PdfPageImage?> RenderAsync(int index, double pixelWidth, CancellationToken cancellationToken = default)
    {
        var width = Math.Max(1, (int)pixelWidth);
        return Task.FromResult<PdfPageImage?>(Disposed ? null : new PdfPageImage(Enumerable.Repeat((byte)0xFF, width * 4).ToArray(), width, 1));
    }

    public void Dispose() => Disposed = true;
}

public sealed class FakeDialogs : IDialogService
{
    public Queue<string?> Passwords { get; } = new();

    public List<bool> PasswordRetries { get; } = [];

    public SaveChoice SaveChoice { get; set; } = SaveChoice.Cancel;

    public int SaveQuestions { get; private set; }

    public List<(string Title, string Message)> Errors { get; } = [];

    public Func<MetadataEditorViewModel, bool>? EditMetadata { get; set; }

    /// <summary>Réponse aux demandes de confirmation (oui par défaut).</summary>
    public bool ConfirmAnswer { get; set; } = true;

    public List<(string Title, string Message, bool IsDestructive)> Confirmations { get; } = [];

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, bool isDestructive = false)
    {
        Confirmations.Add((title, message, isDestructive));
        return Task.FromResult(ConfirmAnswer);
    }

    public Task ShowErrorAsync(string title, string message)
    {
        Errors.Add((title, message));
        return Task.CompletedTask;
    }

    public Task<string?> PromptPasswordAsync(string fileName, bool isRetry)
    {
        PasswordRetries.Add(isRetry);
        return Task.FromResult(Passwords.Count > 0 ? Passwords.Dequeue() : null);
    }

    public string? NewPassword { get; set; }

    public Queue<string?> OwnerPasswords { get; } = new();

    public List<bool> OwnerPasswordRetries { get; } = [];

    public Task<string?> PromptNewPasswordAsync(string fileName) => Task.FromResult(NewPassword);

    public Task<string?> PromptOwnerPasswordAsync(string fileName, bool isRetry)
    {
        OwnerPasswordRetries.Add(isRetry);
        return Task.FromResult(OwnerPasswords.Count > 0 ? OwnerPasswords.Dequeue() : null);
    }

    public Task<SaveChoice> AskSaveChangesAsync(string fileName)
    {
        SaveQuestions++;
        return Task.FromResult(SaveChoice);
    }

    public Task<bool> EditMetadataAsync(MetadataEditorViewModel editor) => Task.FromResult(EditMetadata?.Invoke(editor) ?? false);

    /// <summary>Réponses aux boîtes de note, dans l'ordre (annulée s'il n'y en a plus).</summary>
    public Queue<NoteDialogResult> NoteAnswers { get; } = new();

    public List<(string Text, bool CanEdit, bool CanDelete)> NoteQuestions { get; } = [];

    public Task<NoteDialogResult> EditNoteAsync(string text, bool canEdit, bool canDelete)
    {
        NoteQuestions.Add((text, canEdit, canDelete));
        return Task.FromResult(NoteAnswers.Count > 0 ? NoteAnswers.Dequeue() : NoteDialogResult.Cancelled);
    }
}

public sealed class FakeFileDialogs : IFileDialogs
{
    public List<string> OpenPaths { get; } = [];

    public List<string> InsertPaths { get; } = [];

    public string? SavePath { get; set; }

    public string? SuggestedName { get; private set; }

    public Task<IReadOnlyList<string>> PickPdfsToOpenAsync() => Task.FromResult<IReadOnlyList<string>>(OpenPaths.ToList());

    public Task<IReadOnlyList<string>> PickPdfsToInsertAsync() => Task.FromResult<IReadOnlyList<string>>(InsertPaths.ToList());

    public Task<string?> PickSaveLocationAsync(string suggestedFileName, string? folder)
    {
        SuggestedName = suggestedFileName;
        return Task.FromResult(SavePath);
    }

    public string? ImagePath { get; set; }

    public string? FolderPath { get; set; }

    public Task<string?> PickImageSaveLocationAsync(string suggestedFileName, string? folder)
    {
        SuggestedName = suggestedFileName;
        return Task.FromResult(ImagePath);
    }

    public Task<string?> PickFolderAsync() => Task.FromResult(FolderPath);

    public string? ImageToOpen { get; set; }

    public Task<string?> PickImageToOpenAsync() => Task.FromResult(ImageToOpen);
}

public sealed class FakePrinter : IPrintService
{
    public List<(int Pages, string JobName, int CurrentPage, bool CanPrint)> Jobs { get; } = [];

    public Task<bool> PrintAsync(PdfiumPrinter document, string jobName, int currentPage)
    {
        Jobs.Add((document.Pages.Count, jobName, currentPage, document.CanPrint));
        return Task.FromResult(true);
    }
}

public sealed class FakeOcr : IOcrService
{
    public string? LanguageName { get; set; } = "Français";

    public int MaxImageDimension { get; set; } = 10000;

    public List<(int Width, double Scale)> Calls { get; } = [];

    /// <summary>Mots rendus à chaque appel (pixels à 100 %).</summary>
    public IReadOnlyList<PdfOcrWord> Words { get; set; } = [new("Bonjour", new QuaiPdf.Core.Pdf.Text.PdfRect(20, 30, 60, 16))];

    public Action? DuringRecognition { get; set; }

    public Task<IReadOnlyList<PdfOcrWord>> RecognizeAsync(PdfPageImage image, double scale, CancellationToken cancellationToken)
    {
        Calls.Add((image.Width, scale));
        DuringRecognition?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Words);
    }
}

public sealed class FakeImageReader : IImageReader
{
    /// <summary>Image rendue (200 × 100, noire et opaque), ou <c>null</c> pour une image illisible.</summary>
    public PdfPageImage? Image { get; set; } = new(Enumerable.Range(0, 200 * 100 * 4).Select(i => (byte)(i % 4 == 3 ? 255 : 0)).ToArray(), 200, 100);

    public Task<PdfPageImage?> ReadAsync(string path, int maxSide) => Task.FromResult(Image);
}

public sealed class FakeImageWriter : IImageWriter
{
    public List<(string Path, PdfPageImage Image, double Dpi)> Saved { get; } = [];

    public Task SavePngAsync(string path, PdfPageImage image, double dpi)
    {
        Saved.Add((path, image, dpi));
        return Task.CompletedTask;
    }
}

public sealed class FakeLauncher : IUriLauncher
{
    public List<Uri> Opened { get; } = [];

    public bool Succeeds { get; set; } = true;

    public bool Open(Uri address)
    {
        if (Succeeds)
        {
            Opened.Add(address);
        }

        return Succeeds;
    }
}

public sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    public bool Fail { get; set; }

    public void SetText(string text)
    {
        if (Fail)
        {
            throw new InvalidOperationException("Presse-papiers occupé.");
        }

        Text = text;
    }
}

/// <summary>Chaînes de test (format de Quai) : la clé, et les arguments entre parenthèses.</summary>
public sealed class KeyStrings : IStrings
{
    public string Get(string key) => key;

    public string Format(string key, params object?[] args) => $"{key}({string.Join(",", args)})";
}

/// <summary>Installation scriptée d'une mise à jour : enregistre ce qui serait lancé (repris de Quai).</summary>
public sealed class FakeUpdateInstaller : QuaiPdf.Core.Updates.IUpdateInstaller
{
    public bool CanInstall { get; set; } = true;

    /// <summary>Réponse à la question (document modifié) : faux = l'utilisateur garde son document ouvert.</summary>
    public bool Accept { get; set; } = true;

    public Exception? Failure { get; set; }

    public List<string> Installed { get; } = [];

    public List<Uri> OpenedPages { get; } = [];

    public Task<bool> InstallAndRestartAsync(string installerPath)
    {
        if (Failure is not null)
        {
            return Task.FromException<bool>(Failure);
        }

        if (Accept)
        {
            Installed.Add(installerPath);
        }

        return Task.FromResult(Accept);
    }

    public void OpenReleasePage(Uri page) => OpenedPages.Add(page);
}
