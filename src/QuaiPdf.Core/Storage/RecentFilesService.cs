using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using QuaiPdf.Core.Models;

namespace QuaiPdf.Core.Storage;

/// <summary>
/// Documents ouverts récemment (accueil) et page où chacun a été laissé (reprise de la lecture). Gardés dans
/// <c>recent.json</c>, à côté des réglages, sur cet ordinateur seulement ; rien n'est gardé quand le réglage
/// <see cref="AppSettings.RememberRecentFiles"/> est coupé (la liste est alors effacée).
/// </summary>
public interface IRecentFiles
{
    /// <summary>La liste a changé.</summary>
    event EventHandler? Changed;

    /// <summary>Documents récents, du plus récent au plus ancien.</summary>
    IReadOnlyList<RecentFile> Files { get; }

    /// <summary>Page où ce document a été laissé (à partir de 1), ou <c>null</c>.</summary>
    int? LastPage(string path);

    /// <summary>Note un document ouvert (en tête de liste) et la page affichée.</summary>
    void Remember(string path, int page);

    /// <summary>Retire un document de la liste (fichier introuvable).</summary>
    void Forget(string path);

    void Clear();
}

public sealed class RecentFilesService : IRecentFiles
{
    public const int Capacity = 10;

    private readonly string _path;
    private readonly ISettingsService? _settings;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();
    private List<RecentFile>? _files;

    public RecentFilesService(AppPaths paths, ISettingsService? settings = null, ILogger<RecentFilesService>? logger = null)
        : this(paths.RecentFilesFile, settings, logger)
    {
    }

    public RecentFilesService(string path, ISettingsService? settings = null, ILogger<RecentFilesService>? logger = null)
    {
        _path = path;
        _settings = settings;
        _logger = logger ?? NullLogger<RecentFilesService>.Instance;
        if (settings is not null)
        {
            // Réglage coupé : la liste déjà gardée est effacée tout de suite.
            settings.Changed += (_, _) =>
            {
                if (!Enabled && File.Exists(_path))
                {
                    Clear();
                }
            };
        }
    }

    public event EventHandler? Changed;

    private bool Enabled => _settings?.Current.RememberRecentFiles ?? true;

    public IReadOnlyList<RecentFile> Files
    {
        get
        {
            lock (_gate)
            {
                return Enabled ? [.. Load().Select(Copy)] : [];
            }
        }
    }

    public int? LastPage(string path)
    {
        lock (_gate)
        {
            return Enabled ? Find(Load(), path)?.Page : null;
        }
    }

    public void Remember(string path, int page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Enabled)
        {
            return;
        }

        Change(files =>
        {
            var full = Path.GetFullPath(path);
            files.RemoveAll(f => Same(f.Path, full));
            files.Insert(0, new RecentFile { Path = full, Page = Math.Max(1, page), OpenedUtc = DateTime.UtcNow });
            if (files.Count > Capacity)
            {
                files.RemoveRange(Capacity, files.Count - Capacity);
            }
        });
    }

    public void Forget(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Change(files => files.RemoveAll(f => Same(f.Path, path)));
    }

    public void Clear()
    {
        lock (_gate)
        {
            _files = [];
            try
            {
                // Plus aucune trace sur le disque.
                File.Delete(_path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Effacement des documents récents impossible");
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Change(Action<List<RecentFile>> change)
    {
        lock (_gate)
        {
            var files = Load();
            change(files);
            try
            {
                JsonFile.Write(_path, new RecentFilesData { Files = files }, QuaiPdfJsonContext.Default.RecentFilesData);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Enregistrement des documents récents impossible");
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private List<RecentFile> Load()
    {
        if (_files is not null)
        {
            return _files;
        }

        try
        {
            _files = JsonFile.Read(_path, QuaiPdfJsonContext.Default.RecentFilesData)?.Files ?? [];
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Documents récents illisibles : liste vide");
            _files = [];
        }

        // Fichier modifié à la main : entrées vides, doublons ou liste trop longue écartés.
        _files = [.. _files
            .Where(f => !string.IsNullOrWhiteSpace(f.Path) && Path.IsPathFullyQualified(f.Path))
            .DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .Take(Capacity)];
        return _files;
    }

    private static RecentFile? Find(List<RecentFile> files, string path)
    {
        var full = Path.GetFullPath(path);
        return files.FirstOrDefault(f => Same(f.Path, full));
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static RecentFile Copy(RecentFile file) => new() { Path = file.Path, Page = file.Page, OpenedUtc = file.OpenedUtc };
}
