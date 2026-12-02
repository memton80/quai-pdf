using System.Diagnostics;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Services;

namespace QuaiPdf.App.Services;

/// <summary>
/// Ouvre une adresse avec l'application choisie dans Windows (navigateur, messagerie). Le view-model ne lui passe que
/// des adresses web ou de courriel, déjà vérifiées et confirmées par l'utilisateur.
/// </summary>
internal sealed class UriLauncher(ILogger<UriLauncher> logger) : IUriLauncher
{
    public bool Open(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        try
        {
            Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            // L'adresse vient du document : elle n'est pas journalisée.
            logger.LogWarning("Ouverture d'un lien impossible ({Error})", ex.GetType().Name);
            return false;
        }
    }
}
