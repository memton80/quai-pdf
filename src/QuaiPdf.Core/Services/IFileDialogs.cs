namespace QuaiPdf.Core.Services;

/// <summary>Sélecteurs de fichiers de Windows (implémentés par l'application).</summary>
public interface IFileDialogs
{
    /// <summary>Un ou plusieurs PDF à ouvrir (chacun dans son onglet) ; liste vide si l'utilisateur annule.</summary>
    Task<IReadOnlyList<string>> PickPdfsToOpenAsync();

    /// <summary>Un ou plusieurs PDF dont insérer les pages ; liste vide si l'utilisateur annule.</summary>
    Task<IReadOnlyList<string>> PickPdfsToInsertAsync();

    /// <summary>Emplacement d'enregistrement d'un PDF ; <c>null</c> si l'utilisateur annule.</summary>
    Task<string?> PickSaveLocationAsync(string suggestedFileName, string? folder);

    /// <summary>Emplacement d'enregistrement d'une image PNG ; <c>null</c> si l'utilisateur annule.</summary>
    Task<string?> PickImageSaveLocationAsync(string suggestedFileName, string? folder);

    /// <summary>Une image à poser sur une page (signature, logo) ; <c>null</c> si l'utilisateur annule.</summary>
    Task<string?> PickImageToOpenAsync();

    /// <summary>Dossier où écrire plusieurs fichiers ; <c>null</c> si l'utilisateur annule.</summary>
    Task<string?> PickFolderAsync();
}
