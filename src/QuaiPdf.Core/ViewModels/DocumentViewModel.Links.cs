using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf.Text;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Liens des pages : un clic sur un lien interne (sommaire, renvoi) montre la page visée ; un lien web ou un courriel
/// s'ouvre, après confirmation, dans l'application choisie dans Windows. Seules les adresses web et de courriel sont
/// ouvertes : un PDF ne lance jamais un programme ni un fichier.
/// </summary>
public sealed partial class DocumentViewModel
{
    private static readonly string[] OpenableSchemes = [Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeMailto];

    private readonly Dictionary<int, IReadOnlyList<PdfLink>> _links = [];

    /// <summary>Liens d'une page (du contenu affiché), lus à la première demande.</summary>
    public IReadOnlyList<PdfLink> Links(int page)
    {
        if (!_links.TryGetValue(page, out var links))
        {
            links = TextPage(page)?.Links() ?? [];
            _links[page] = links;
        }

        return links;
    }

    /// <summary>Lien sous ce point (le premier du document s'ils se chevauchent), ou <c>null</c>.</summary>
    public PdfLink? LinkAt(int page, PdfPoint point) => Links(page).FirstOrDefault(l => l.Contains(point));

    /// <summary>Suit un lien : montre la page visée, ou ouvre l'adresse après confirmation.</summary>
    public async Task FollowLinkAsync(PdfLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (link.TargetPage >= 0 && link.TargetPage < PageCount)
        {
            GoToPage(link.TargetPage + 1);
            if (link.TargetPdfPoint is { } target && TextPage(link.TargetPage)?.FromPdf(target.X, target.Y) is { } point)
            {
                RevealRequested?.Invoke(this, new RevealRequestedEventArgs(link.TargetPage, new PdfRect(point.X, point.Y, 0, 0)));
            }

            return;
        }

        if (link.Uri is not { } text)
        {
            return;
        }

        if (ToOpenableUri(text) is not { } address)
        {
            _logger.LogInformation("Lien vers une adresse non ouverte (schéma refusé)");
            await _dialogs.ShowErrorAsync(_strings.Get("Link_Title"), _strings.Format("Link_Refused", Shorten(text)));
            return;
        }

        if (!await _dialogs.ConfirmAsync(_strings.Get("Link_Title"), _strings.Format("Link_OpenMessage", Shorten(address.OriginalString)), _strings.Get("Link_Open")))
        {
            return;
        }

        if (_launcher?.Open(address) != true)
        {
            await _dialogs.ShowErrorAsync(_strings.Get("Link_Title"), _strings.Get("Link_OpenFailed"));
        }
    }

    /// <summary>
    /// Adresse qu'on accepte d'ouvrir : web (http, https) ou courriel ; « www.exemple.fr » écrit sans schéma devient
    /// une adresse https. <c>null</c> pour tout le reste (fichier, programme, script…).
    /// </summary>
    internal static Uri? ToOpenableUri(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && OpenableSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase)
            && (uri.Scheme == Uri.UriSchemeMailto || !string.IsNullOrEmpty(uri.Host))
            ? uri
            : null;
    }

    /// <summary>Une adresse très longue est abrégée dans les messages (le lien ouvert reste complet).</summary>
    private static string Shorten(string text) => text.Length <= 200 ? text : string.Concat(text.AsSpan(0, 200), "…");

    /// <summary>Nouveau contenu : liens relus à la demande.</summary>
    private void ResetLinks() => _links.Clear();
}
