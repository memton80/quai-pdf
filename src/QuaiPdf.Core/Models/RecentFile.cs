namespace QuaiPdf.Core.Models;

/// <summary>Un document ouvert récemment : son chemin, la page où on l'a laissé, la dernière ouverture.</summary>
public sealed class RecentFile
{
    public string Path { get; set; } = string.Empty;

    /// <summary>Page affichée quand le document a été fermé (à partir de 1).</summary>
    public int Page { get; set; } = 1;

    public DateTime OpenedUtc { get; set; }
}

/// <summary>Contenu de <c>recent.json</c> : documents récents, du plus récent au plus ancien.</summary>
public sealed class RecentFilesData
{
    public List<RecentFile> Files { get; set; } = [];
}
