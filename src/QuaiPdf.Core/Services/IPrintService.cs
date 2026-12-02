using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.Services;

/// <summary>Impression : boîte d'impression de Windows, puis envoi des pages à l'imprimante (dans l'application).</summary>
public interface IPrintService
{
    /// <summary>
    /// Demande l'imprimante et les pages (toutes, page en cours, plages), puis imprime. Retourne faux si l'utilisateur
    /// annule.
    /// </summary>
    /// <param name="currentPage">Page affichée (à partir de 1), pour « Page actuelle ».</param>
    Task<bool> PrintAsync(PdfiumPrinter document, string jobName, int currentPage);
}
