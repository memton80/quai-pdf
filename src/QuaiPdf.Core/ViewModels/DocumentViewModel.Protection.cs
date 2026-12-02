using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Storage;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Protection par mot de passe, toujours dans une copie et sur demande explicite : « Protéger par mot de passe… »
/// enregistre une copie chiffrée ; « Enregistrer une copie sans mot de passe… » (document protégé) en enregistre une
/// déchiffrée, avec le mot de passe du propriétaire. Le document affiché et son fichier ne changent jamais.
/// </summary>
public sealed partial class DocumentViewModel
{
    /// <summary>Un fichier est à ouvrir dans un onglet (copie sans mot de passe tout juste écrite).</summary>
    public event EventHandler<string>? OpenRequested;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ProtectAsync()
    {
        var content = Content;
        if (content is null)
        {
            return;
        }

        var password = await _dialogs.PromptNewPasswordAsync(FileName);
        if (password is null)
        {
            return;
        }

        var suggested = _strings.Format("Document_ProtectedFileName", Path.GetFileNameWithoutExtension(FileName));
        var path = await PickCopyLocationAsync(suggested, "Error_ProtectTitle");
        if (path is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await Task.Run(() => AtomicFile.Write(path, PdfProtection.Protect(content, password)));
            _logger.LogInformation("Copie protégée par mot de passe enregistrée");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await ReportAsync("Error_ProtectTitle", ex);
        }
        finally
        {
            IsBusy = false;
            RefreshCommands();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemoveProtection))]
    private async Task RemoveProtectionAsync()
    {
        var content = Content;
        if (content is null)
        {
            return;
        }

        // D'abord le mot de passe déjà donné à l'ouverture (souvent le même pour les deux usages).
        var password = Password;
        var retry = false;
        byte[]? unprotected = null;
        while (unprotected is null)
        {
            password ??= await _dialogs.PromptOwnerPasswordAsync(FileName, retry);
            if (password is null)
            {
                return;
            }

            try
            {
                var attempt = password;
                IsBusy = true;
                unprotected = await Task.Run(() => PdfProtection.RemoveProtection(content, attempt));
            }
            catch (PdfFileException ex) when (ex.Problem is PdfProblem.Protected or PdfProblem.OwnerPasswordNeeded)
            {
                retry = password != Password || ex.Problem == PdfProblem.Protected;
                password = null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                IsBusy = false;
                await ReportAsync("Error_UnprotectTitle", ex);
                return;
            }
            finally
            {
                IsBusy = false;
                RefreshCommands();
            }
        }

        var suggested = _strings.Format("Document_UnprotectedFileName", Path.GetFileNameWithoutExtension(FileName));
        var path = await PickCopyLocationAsync(suggested, "Error_UnprotectTitle");
        if (path is null)
        {
            return;
        }

        try
        {
            await Task.Run(() => AtomicFile.Write(path, unprotected));
            _logger.LogInformation("Copie sans mot de passe enregistrée");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await ReportAsync("Error_UnprotectTitle", ex);
            return;
        }

        if (await _dialogs.ConfirmAsync(
                _strings.Get("Unprotect_DoneTitle"), _strings.Format("Unprotect_DoneMessage", Path.GetFileName(path)), _strings.Get("Unprotect_Open")))
        {
            OpenRequested?.Invoke(this, path);
        }
    }

    private bool CanRemoveProtection() => HasDocument && !IsBusy && Editability == PdfEditability.Protected;

    /// <summary>Emplacement d'une copie : ni le fichier ouvert (il ne change jamais), ni un fichier d'un autre onglet.</summary>
    private async Task<string?> PickCopyLocationAsync(string suggested, string titleKey)
    {
        var path = await _files.PickSaveLocationAsync(suggested, Path.GetDirectoryName(FilePath));
        if (path is null)
        {
            return null;
        }

        if (string.Equals(Path.GetFullPath(path), FilePath, StringComparison.OrdinalIgnoreCase))
        {
            await _dialogs.ShowErrorAsync(_strings.Get(titleKey), _strings.Get("Error_CopyOverOriginal"));
            return null;
        }

        return await CanWriteToAsync(path, titleKey) ? path : null;
    }
}
