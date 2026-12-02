using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using QuaiPdf.Core.Models;
using QuaiPdf.Core.Services;
using QuaiPdf.Core.Storage;

namespace QuaiPdf.Core.ViewModels;

/// <summary>Un document récent sur l'accueil : nom du fichier, dossier, page où on l'avait laissé.</summary>
public sealed class RecentFileViewModel(RecentFile file)
{
    public string Path { get; } = file.Path;

    public string FileName { get; } = System.IO.Path.GetFileName(file.Path);

    public string Folder { get; } = System.IO.Path.GetDirectoryName(file.Path) ?? string.Empty;

    public int Page { get; } = file.Page;

    /// <summary>Nom d'accessibilité : fichier et dossier.</summary>
    public string AccessibleName => $"{FileName}, {Folder}";
}

/// <summary>
/// Les onglets de la fenêtre : un document par onglet, chacun avec son historique et sa propre vue. Il reste toujours
/// au moins un onglet : fermer le dernier le ramène à l'accueil (aucun document).
/// </summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IDisposable
{
    private readonly Func<DocumentViewModel> _createDocument;
    private readonly IFileDialogs _files;
    private readonly IRecentFiles? _recent;
    private readonly ILogger _logger;

    public WorkspaceViewModel(
        Func<DocumentViewModel> createDocument,
        IFileDialogs files,
        ILogger<WorkspaceViewModel>? logger = null,
        IRecentFiles? recent = null)
    {
        _createDocument = createDocument;
        _files = files;
        _recent = recent;
        _logger = logger ?? NullLogger<WorkspaceViewModel>.Instance;
        if (recent is not null)
        {
            recent.Changed += (_, _) => LoadRecentFiles();
            LoadRecentFiles();
        }

        var first = _createDocument();
        Documents.Add(first);
        Subscribe(first);
        Selected = first;
    }

    /// <summary>Documents ouverts, dans l'ordre des onglets.</summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = [];

    /// <summary>Onglet affiché (jamais <c>null</c> : il reste toujours un onglet).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(CloseSelectedCommand))]
    public partial DocumentViewModel Selected { get; set; }

    /// <summary>Titre de la fenêtre (barre des tâches) : celui de l'onglet affiché.</summary>
    public string WindowTitle => Selected.WindowTitle;

    /// <summary>Au moins un document a des modifications non enregistrées.</summary>
    public bool HasUnsavedChanges => Documents.Any(d => d.IsModified);

    /// <summary>Documents récents montrés sur l'accueil, du plus récent au plus ancien.</summary>
    public ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    public bool HasRecentFiles => RecentFiles.Count > 0;

    /// <summary>Fichiers ouverts (rouverts après une mise à jour), dans l'ordre des onglets.</summary>
    public IReadOnlyList<string> OpenPaths => [.. Documents.Select(d => d.FilePath).OfType<string>()];

    /// <summary>
    /// Ouvre un fichier : l'onglet qui l'affiche déjà s'il y en a un, sinon l'onglet d'accueil affiché, sinon un nouvel
    /// onglet juste après celui-ci. En cas d'échec (fichier illisible, mot de passe refusé), l'onglet créé disparaît.
    /// </summary>
    public async Task<bool> OpenFileAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        if (Documents.FirstOrDefault(d => string.Equals(d.FilePath, fullPath, StringComparison.OrdinalIgnoreCase)) is { } open)
        {
            Selected = open;
            return true;
        }

        var previous = Selected;
        var document = previous is { HasDocument: false, IsBusy: false } ? previous : null;
        var created = document is null;
        if (document is null)
        {
            document = _createDocument();
            Documents.Insert(Documents.IndexOf(previous) + 1, document);
            Subscribe(document);
            Selected = document;
        }

        bool opened;
        try
        {
            // Reprise de la lecture : la page où on avait laissé ce document.
            opened = await document.OpenFileAsync(fullPath, _recent?.LastPage(fullPath));
        }
        catch
        {
            if (created)
            {
                Remove(document, previous);
            }

            throw;
        }

        if (!opened && created)
        {
            Remove(document, previous);
        }

        if (opened)
        {
            _recent?.Remember(fullPath, document.CurrentPageNumber);
        }
        else if (!File.Exists(fullPath))
        {
            // Document récent déplacé ou supprimé : il quitte la liste.
            _recent?.Forget(fullPath);
        }

        return opened;
    }

    /// <summary>Ouvre plusieurs fichiers, chacun dans son onglet ; le dernier ouvert est affiché.</summary>
    public async Task<int> OpenFilesAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var count = 0;
        foreach (var path in paths)
        {
            if (await OpenFileAsync(path))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Ferme un onglet après avoir proposé d'enregistrer ses modifications. Le dernier onglet n'est pas retiré : il
    /// revient à l'accueil. Retourne faux si l'utilisateur annule.
    /// </summary>
    public async Task<bool> CloseAsync(DocumentViewModel document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!Documents.Contains(document))
        {
            return true;
        }

        if (Documents.Count == 1)
        {
            var path = document.FilePath;
            var page = document.CurrentPageNumber;
            if (!await document.CloseAsync())
            {
                return false;
            }

            Remember(path, page);
            return true;
        }

        if (document.IsBusy)
        {
            return false;
        }

        Selected = document;
        if (!await document.ConfirmCloseAsync())
        {
            return false;
        }

        // Après la question : « Enregistrer sous » a pu changer son chemin.
        Remember(document.FilePath, document.CurrentPageNumber);

        var index = Documents.IndexOf(document);
        var next = Documents[index == Documents.Count - 1 ? index - 1 : index + 1];
        Remove(document, next);
        _logger.LogInformation("Onglet fermé ({Count} restant(s))", Documents.Count);
        return true;
    }

    /// <summary>
    /// Avant de fermer la fenêtre ou d'installer une mise à jour : propose d'enregistrer chaque document modifié, en
    /// l'affichant. Retourne faux dès que l'utilisateur annule (les onglets restent tels quels).
    /// </summary>
    public async Task<bool> ConfirmCloseAllAsync()
    {
        foreach (var document in Documents.Where(d => d.IsModified).ToList())
        {
            Selected = document;
            if (!await document.ConfirmCloseAsync())
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Fermeture de la fenêtre : la page où en est chaque document ouvert est notée (le premier onglet finit en tête
    /// des récents).
    /// </summary>
    public void RememberOpenDocuments()
    {
        foreach (var document in Documents.Reverse())
        {
            Remember(document.FilePath, document.CurrentPageNumber);
        }
    }

    public void SelectNext() => SelectAt(Documents.IndexOf(Selected) + 1);

    public void SelectPrevious() => SelectAt(Documents.IndexOf(Selected) - 1);

    public void Dispose()
    {
        foreach (var document in Documents)
        {
            Unsubscribe(document);
            document.Dispose();
        }

        Documents.Clear();
    }

    /// <summary>« Ouvrir » : un ou plusieurs PDF, chacun dans son onglet.</summary>
    [RelayCommand]
    private async Task OpenAsync()
    {
        var paths = await _files.PickPdfsToOpenAsync();
        await OpenFilesAsync(paths);
    }

    [RelayCommand(CanExecute = nameof(CanCloseSelected))]
    private Task CloseSelectedAsync() => CloseAsync(Selected);

    /// <summary>Ouvre un document récent (accueil).</summary>
    [RelayCommand]
    private Task OpenRecentAsync(RecentFileViewModel? file) => file is null ? Task.CompletedTask : OpenFileAsync(file.Path);

    /// <summary>Vide la liste des documents récents (accueil).</summary>
    [RelayCommand]
    private void ClearRecentFiles() => _recent?.Clear();

    private void Remember(string? path, int page)
    {
        if (path is not null)
        {
            _recent?.Remember(path, page);
        }
    }

    private void LoadRecentFiles()
    {
        RecentFiles.Clear();
        foreach (var file in _recent?.Files ?? [])
        {
            RecentFiles.Add(new RecentFileViewModel(file));
        }

        OnPropertyChanged(nameof(HasRecentFiles));
    }

    private bool CanCloseSelected() => Documents.Count > 1 || Selected.HasDocument;

    partial void OnSelectedChanged(DocumentViewModel oldValue, DocumentViewModel newValue)
    {
        // Un onglet retiré n'est jamais affiché : la sélection revient à un onglet présent.
        if (!Documents.Contains(newValue) && Documents.Count > 0)
        {
            Selected = Documents[0];
        }
    }

    private void SelectAt(int index)
    {
        if (Documents.Count > 1)
        {
            Selected = Documents[(index + Documents.Count) % Documents.Count];
        }
    }

    private void Remove(DocumentViewModel document, DocumentViewModel next)
    {
        if (ReferenceEquals(Selected, document))
        {
            Selected = next;
        }

        Documents.Remove(document);
        Unsubscribe(document);
        document.Dispose();
        CloseSelectedCommand.NotifyCanExecuteChanged();
    }

    private void Subscribe(DocumentViewModel document)
    {
        document.PropertyChanged += OnDocumentPropertyChanged;
        document.OpenRequested += OnOpenRequested;
        document.IsOpenElsewhere = path => Documents.Any(d =>
            !ReferenceEquals(d, document) && string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase));
    }

    private void Unsubscribe(DocumentViewModel document)
    {
        document.PropertyChanged -= OnDocumentPropertyChanged;
        document.OpenRequested -= OnOpenRequested;
        document.IsOpenElsewhere = null;
    }

    private async void OnOpenRequested(object? sender, string path)
    {
        try
        {
            await OpenFileAsync(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "Ouverture demandée par un document impossible");
        }
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, Selected) && e.PropertyName == nameof(DocumentViewModel.WindowTitle))
        {
            OnPropertyChanged(nameof(WindowTitle));
        }

        if (e.PropertyName == nameof(DocumentViewModel.HasDocument))
        {
            CloseSelectedCommand.NotifyCanExecuteChanged();
        }
    }
}
