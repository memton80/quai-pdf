using System.Runtime.InteropServices;
using static QuaiPdf.Core.Pdf.Text.PdfiumNative;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Document chargé dans PDFium pour l'impression (une copie à part : il est modifié) : chaque page est aplatie (ses
/// annotations et champs de formulaire « à imprimer » versés dans son contenu, comme le fait Chrome), puis dessinée
/// directement sur l'imprimante (contexte GDI de Windows, en vectoriel). Windows seulement pour l'imprimante.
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
        lock (Gate)
        {
            var page = LoadFlattened(index);
            try
            {
                FPDF_RenderPage(deviceContext, page, placement.X, placement.Y, placement.Width, placement.Height, placement.Rotate, RenderPrinting);
            }
            finally
            {
                FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>
    /// La page telle qu'elle s'imprime, en niveaux de gris (0 = noir), à la taille affichée en pixels à 100 % : sert aux
    /// tests à vérifier ce qui part vraiment à l'imprimante (champs de formulaire compris).
    /// </summary>
    internal (byte[] Pixels, int Width, int Height) RenderGray(int index)
    {
        lock (Gate)
        {
            var page = LoadFlattened(index);
            try
            {
                var width = Math.Max(1, (int)Math.Round(Pages[index].Width));
                var height = Math.Max(1, (int)Math.Round(Pages[index].Height));
                var bitmap = FPDFBitmap_Create(width, height, 0);
                try
                {
                    FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                    FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, RenderPrinting);
                    var stride = FPDFBitmap_GetStride(bitmap);
                    var buffer = FPDFBitmap_GetBuffer(bitmap);
                    var gray = new byte[width * height];
                    var row = new byte[stride];
                    for (var y = 0; y < height; y++)
                    {
                        Marshal.Copy(buffer + (y * stride), row, 0, stride);
                        for (var x = 0; x < width; x++)
                        {
                            gray[(y * width) + x] = (byte)(((row[(x * 4) + 2] * 299) + (row[(x * 4) + 1] * 587) + (row[x * 4] * 114)) / 1000);
                        }
                    }

                    return (gray, width, height);
                }
                finally
                {
                    FPDFBitmap_Destroy(bitmap);
                }
            }
            finally
            {
                FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>
    /// Page chargée puis aplatie pour l'impression (comme Chrome) : annotations et champs de formulaire « à imprimer »
    /// sont versés dans son contenu, que le rendu sur l'imprimante dessine alors. Sous <see cref="PdfiumNative.Gate"/>.
    /// </summary>
    private IntPtr LoadFlattened(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Pages.Count);
        ObjectDisposedException.ThrowIf(_document == IntPtr.Zero, this);
        var page = FPDF_LoadPage(_document, index);
        if (page == IntPtr.Zero)
        {
            throw new PdfFileException(PdfProblem.Unreadable, $"Page {index + 1} illisible.");
        }

        if (FPDFPage_Flatten(page, FlattenPrint) == FlattenFail)
        {
            // Rien de perdu : la page s'imprime sans ses champs, comme avant l'aplatissement.
            return page;
        }

        // Aplatie : la page est rechargée pour que son nouveau contenu soit lu.
        FPDF_ClosePage(page);
        page = FPDF_LoadPage(_document, index);
        return page != IntPtr.Zero ? page : throw new PdfFileException(PdfProblem.Unreadable, $"Page {index + 1} illisible.");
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
