using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Services;

namespace QuaiPdf.App.Services;

/// <summary>
/// Impression comme dans Chrome et SumatraPDF : la boîte d'impression de Windows (<c>PrintDlgEx</c> : imprimante,
/// pages, copies, préférences du pilote), puis chaque page dessinée par PDFium directement sur l'imprimante (GDI,
/// vectoriel), ajustée à la zone imprimable et centrée (<see cref="PdfPrintLayout"/>). L'impression XAML de WinUI 3
/// n'est pas utilisée : elle n'est pas fiable dans une application non empaquetée.
/// </summary>
internal sealed partial class PrintService(ILogger<PrintService> logger) : IPrintService
{
    private const int MaxRanges = 16;

    /// <summary>Fenêtre principale (propriétaire de la boîte d'impression) ; renseignée par celle-ci.</summary>
    public IntPtr Owner { get; set; }

    public async Task<bool> PrintAsync(PdfiumPrinter document, string jobName, int currentPage)
    {
        ArgumentNullException.ThrowIfNull(document);
        var job = Ask(document.Pages.Count, currentPage);
        if (job is null)
        {
            return false;
        }

        try
        {
            await Task.Run(() => Print(document, job.Value.DeviceContext, jobName, job.Value.Pages, output: null));
            logger.LogInformation("{Count} page(s) imprimée(s)", job.Value.Pages.Count);
            return true;
        }
        finally
        {
            DeleteDC(job.Value.DeviceContext);
        }
    }

    /// <summary>
    /// Imprime tout le document sur une imprimante nommée, vers un fichier, sans rien demander (test de fumée : « Microsoft
    /// Print to PDF »). Retourne faux si l'imprimante n'existe pas.
    /// </summary>
    public bool PrintToFile(PdfiumPrinter document, string printer, string output)
    {
        var dc = CreateDCW(null, printer, null, IntPtr.Zero);
        if (dc == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            Print(document, dc, Path.GetFileName(output), [.. Enumerable.Range(0, document.Pages.Count)], output);
            return true;
        }
        finally
        {
            DeleteDC(dc);
        }
    }

    /// <summary>Boîte d'impression : imprimante, pages et copies ; <c>null</c> si l'utilisateur annule.</summary>
    private (IntPtr DeviceContext, IReadOnlyList<int> Pages)? Ask(int pageCount, int currentPage)
    {
        var ranges = Marshal.AllocHGlobal(Marshal.SizeOf<PRINTPAGERANGE>() * MaxRanges);
        var dialog = new PRINTDLGEX
        {
            lStructSize = (uint)Marshal.SizeOf<PRINTDLGEX>(),
            hwndOwner = Owner,
            Flags = PD_RETURNDC | PD_USEDEVMODECOPIESANDCOLLATE | PD_NOSELECTION,
            nPageRanges = 1,
            nMaxPageRanges = MaxRanges,
            lpPageRanges = ranges,
            nMinPage = 1,
            nMaxPage = (uint)Math.Max(1, pageCount),
            nCopies = 1,
            nStartPage = START_PAGE_GENERAL,
        };

        try
        {
            // Plage proposée dans « Pages » : tout le document.
            Marshal.StructureToPtr(new PRINTPAGERANGE { nFromPage = 1, nToPage = (uint)Math.Max(1, pageCount) }, ranges, false);
            var result = PrintDlgExW(ref dialog);
            if (result != 0)
            {
                logger.LogWarning("Boîte d'impression indisponible (0x{Result:X8})", result);
                throw new IOException("La boîte d'impression de Windows n'a pas pu s'ouvrir.");
            }

            if (dialog.dwResultAction != PD_RESULT_PRINT || dialog.hDC == IntPtr.Zero)
            {
                if (dialog.hDC != IntPtr.Zero)
                {
                    DeleteDC(dialog.hDC);
                }

                return null;
            }

            IReadOnlyList<int> pages;
            if ((dialog.Flags & PD_PAGENUMS) != 0)
            {
                var chosen = new List<(int, int)>();
                for (var i = 0; i < Math.Min(dialog.nPageRanges, MaxRanges); i++)
                {
                    var range = Marshal.PtrToStructure<PRINTPAGERANGE>(ranges + (i * Marshal.SizeOf<PRINTPAGERANGE>()));
                    chosen.Add(((int)range.nFromPage, (int)range.nToPage));
                }

                pages = PdfPrintLayout.Pages(chosen, pageCount);
            }
            else if ((dialog.Flags & PD_CURRENTPAGE) != 0)
            {
                pages = PdfPrintLayout.Pages([(currentPage, currentPage)], pageCount);
            }
            else
            {
                pages = [.. Enumerable.Range(0, pageCount)];
            }

            return (dialog.hDC, pages);
        }
        finally
        {
            Marshal.FreeHGlobal(ranges);
            if (dialog.hDevMode != IntPtr.Zero)
            {
                GlobalFree(dialog.hDevMode);
            }

            if (dialog.hDevNames != IntPtr.Zero)
            {
                GlobalFree(dialog.hDevNames);
            }
        }
    }

    /// <summary>Envoie les pages à l'imprimante : un travail d'impression, une feuille par page.</summary>
    private static void Print(PdfiumPrinter document, IntPtr dc, string jobName, IReadOnlyList<int> pages, string? output)
    {
        var info = new DOCINFOW { cbSize = Marshal.SizeOf<DOCINFOW>(), lpszDocName = jobName, lpszOutput = output };
        if (StartDocW(dc, ref info) <= 0)
        {
            throw new IOException("L'imprimante a refusé le travail d'impression.");
        }

        try
        {
            // Zone imprimable : l'origine du contexte en est déjà le coin haut gauche.
            var width = GetDeviceCaps(dc, HORZRES);
            var height = GetDeviceCaps(dc, VERTRES);
            foreach (var index in pages)
            {
                if (StartPage(dc) <= 0)
                {
                    throw new IOException("L'imprimante a refusé une page.");
                }

                var size = document.Pages[index];
                document.PrintPage(index, dc, PdfPrintLayout.Fit(size.Width, size.Height, 0, 0, width, height));
                if (EndPage(dc) <= 0)
                {
                    throw new IOException("L'imprimante a refusé une page.");
                }
            }

            EndDoc(dc);
        }
        catch
        {
            AbortDoc(dc);
            throw;
        }
    }

    // ----- Win32 : comdlg32 (boîte d'impression), gdi32 (travail d'impression) -----

    private const uint PD_NOSELECTION = 0x4;
    private const uint PD_PAGENUMS = 0x2;
    private const uint PD_RETURNDC = 0x100;
    private const uint PD_USEDEVMODECOPIESANDCOLLATE = 0x40000;
    private const uint PD_CURRENTPAGE = 0x400000;
    private const uint START_PAGE_GENERAL = 0xFFFFFFFF;
    private const uint PD_RESULT_PRINT = 1;
    private const int HORZRES = 8;
    private const int VERTRES = 10;

    [StructLayout(LayoutKind.Sequential)]
    private struct PRINTPAGERANGE
    {
        public uint nFromPage;
        public uint nToPage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PRINTDLGEX
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hDevMode;
        public IntPtr hDevNames;
        public IntPtr hDC;
        public uint Flags;
        public uint Flags2;
        public uint ExclusionFlags;
        public uint nPageRanges;
        public uint nMaxPageRanges;
        public IntPtr lpPageRanges;
        public uint nMinPage;
        public uint nMaxPage;
        public uint nCopies;
        public IntPtr hInstance;
        public IntPtr lpPrintTemplateName;
        public IntPtr lpCallback;
        public uint nPropertyPages;
        public IntPtr lphPropertyPages;
        public uint nStartPage;
        public uint dwResultAction;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DOCINFOW
    {
        public int cbSize;
        public string lpszDocName;
        public string? lpszOutput;
        public string? lpszDatatype;
        public uint fwType;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
    private static extern int PrintDlgExW(ref PRINTDLGEX dialog);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr memory);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDCW(string? driver, string device, string? port, IntPtr devMode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern int StartDocW(IntPtr dc, ref DOCINFOW info);

    [DllImport("gdi32.dll")]
    private static extern int StartPage(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern int EndPage(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern int EndDoc(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern int AbortDoc(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr dc, int index);
}
