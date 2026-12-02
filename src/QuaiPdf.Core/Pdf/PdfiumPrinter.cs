using System.Runtime.InteropServices;
using static QuaiPdf.Core.Pdf.Text.PdfiumNative;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Document chargé dans PDFium pour l'impression : chaque page est dessinée directement sur l'imprimante (contexte
/// GDI de Windows, en vectoriel, comme Chrome), annotations comprises (apparences des champs de formulaire aussi :
/// aucun module de formulaire n'est chargé ici). Windows seulement.
/// </summary>
public sealed class PdfiumPrinter : IDisposable
{
    private IntPtr _document;
    private unsafe void* _buffer;

    private unsafe PdfiumPrinter(IntPtr document, void* buffer, IReadOnlyList<PdfPageSize> pages)
    {
        _document = document;
        _buffer = buffer;
        Pages = pages;
    }

    /// <summary>Taille de chaque page (rotation comprise), en pixels indépendants à 100 %.</summary>
    public IReadOnlyList<PdfPageSize> Pages { get; }

    /// <summary>L'auteur du document autorise son impression (droit « imprimer »).</summary>
    public bool CanPrint { get; private init; }

    /// <exception cref="PdfPasswordException">Mot de passe absent ou incorrect.</exception>
    /// <exception cref="PdfFileException">Contenu illisible.</exception>
    public static unsafe PdfiumPrinter Open(byte[] content, string? password)
    {
        ArgumentNullException.ThrowIfNull(content);
        lock (Gate)
        {
            EnsureInitialized();
            var buffer = NativeMemory.Alloc((nuint)Math.Max(1, content.Length));
            content.AsSpan().CopyTo(new Span<byte>(buffer, content.Length));
            var document = FPDF_LoadMemDocument64((IntPtr)buffer, (nuint)content.Length, password);
            if (document == IntPtr.Zero)
            {
                var error = FPDF_GetLastError();
                NativeMemory.Free(buffer);
                throw error == ErrorPassword
                    ? new PdfPasswordException("Mot de passe absent ou incorrect.")
                    : new PdfFileException(PdfProblem.Unreadable, $"PDFium ne peut pas lire ce contenu (erreur {error}).");
            }

            var count = Math.Max(0, FPDF_GetPageCount(document));
            var sizes = new PdfPageSize[count];
            for (var i = 0; i < count; i++)
            {
                sizes[i] = FPDF_GetPageSizeByIndexF(document, i, out var size) && size.Width > 0 && size.Height > 0
                    ? PdfPageSize.FromPoints(size.Width, size.Height)
                    : PdfPageSize.FromPoints(595, 842);
            }

            return new PdfiumPrinter(document, buffer, sizes)
            {
                CanPrint = (FPDF_GetDocPermissions(document) & PermissionPrint) != 0,
            };
        }
    }

    /// <summary>Dessine une page sur un contexte d'imprimante, à cette place (unités de l'imprimante).</summary>
    public void PrintPage(int index, IntPtr deviceContext, PdfPrintPlacement placement)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Pages.Count);
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(_document == IntPtr.Zero, this);
            var page = FPDF_LoadPage(_document, index);
            if (page == IntPtr.Zero)
            {
                throw new PdfFileException(PdfProblem.Unreadable, $"Page {index + 1} illisible.");
            }

            try
            {
                FPDF_RenderPage(deviceContext, page, placement.X, placement.Y, placement.Width, placement.Height, placement.Rotate, RenderAnnotations | RenderPrinting);
            }
            finally
            {
                FPDF_ClosePage(page);
            }
        }
    }

    public unsafe void Dispose()
    {
        lock (Gate)
        {
            if (_document == IntPtr.Zero)
            {
                return;
            }

            FPDF_CloseDocument(_document);
            _document = IntPtr.Zero;
            NativeMemory.Free(_buffer);
            _buffer = null;
        }
    }
}
