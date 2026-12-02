using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.Core.Services;

/// <summary>Réponse à « Enregistrer les modifications ? ».</summary>
public enum SaveChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>Ce que l'utilisateur a fait d'une note : rien, l'enregistrer (avec ce texte) ou la supprimer.</summary>
public enum NoteAction
{
    Cancel,
    Save,
    Delete,
}

public sealed record NoteDialogResult(NoteAction Action, string Text)
{
    public static NoteDialogResult Cancelled { get; } = new(NoteAction.Cancel, string.Empty);
}

/// <summary>Boîtes de dialogue de l'application, vues depuis les view-models (implémentées par l'interface WinUI).</summary>
public interface IDialogService
{
    /// <summary>Demande une confirmation ; <paramref name="isDestructive"/> signale une action irréversible.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText, bool isDestructive = false);

    Task ShowErrorAsync(string title, string message);

    /// <summary>Mot de passe d'un PDF protégé ; <c>null</c> si l'utilisateur annule. Jamais enregistré.</summary>
    Task<string?> PromptPasswordAsync(string fileName, bool isRetry);

    /// <summary>
    /// Nouveau mot de passe pour une copie protégée, tapé deux fois ; <c>null</c> si l'utilisateur annule. Jamais
    /// enregistré.
    /// </summary>
    Task<string?> PromptNewPasswordAsync(string fileName);

    /// <summary>
    /// Mot de passe du propriétaire d'un document (celui qui permet d'en retirer la protection) ; <c>null</c> si
    /// l'utilisateur annule. Jamais enregistré.
    /// </summary>
    Task<string?> PromptOwnerPasswordAsync(string fileName, bool isRetry);

    /// <summary>Modifications non enregistrées : enregistrer, abandonner ou annuler l'action en cours.</summary>
    Task<SaveChoice> AskSaveChangesAsync(string fileName);

    /// <summary>
    /// Une note : son texte à lire et, si <paramref name="canEdit"/>, à écrire ou modifier ; <paramref name="canDelete"/>
    /// propose aussi de la supprimer.
    /// </summary>
    Task<NoteDialogResult> EditNoteAsync(string text, bool canEdit, bool canDelete);

    /// <summary>Fiche des propriétés du document ; retourne vrai si l'utilisateur a validé.</summary>
    Task<bool> EditMetadataAsync(MetadataEditorViewModel editor);
}
