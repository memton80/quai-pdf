using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static QuaiPdf.Core.Pdf.Text.PdfiumNative;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Affichage des pages par PDFium, le moteur PDF de Chrome (déjà là pour le texte) : la page dessinée et le texte
/// sélectionnable sortent du même moteur. Chaque document garde ses propres polices : deux PDF dont les polices
/// intégrées portent le même nom (ONLYOFFICE les nomme toujours BAAAAA+…, CAAAAA+…) s'affichent chacun avec les
/// siennes, ce que le moteur de Windows (<c>Windows.Data.Pdf</c>) ne savait pas faire.
/// </summary>
public sealed class PdfiumRenderer : IPdfRenderer
{
    public Task<IRenderedPdf> LoadAsync(byte[] content, string? password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Task.Run<IRenderedPdf>(() => PdfiumRenderedPdf.Open(content, password), cancellationToken);
    }
}

/// <summary>
/// Document chargé dans PDFium ; dessine les pages à la demande, une à la fois pour toute l'application et par étapes
/// courtes : entre deux étapes, PDFium (qui n'a qu'un fil) répond au texte, par exemple à la sélection sous la souris.
/// </summary>
public sealed class PdfiumRenderedPdf : IRenderedPdf
{
    // Plafond d'une image de page (pixels) : au-delà, l'image est agrandie à l'écran plutôt que dessinée plus finement.
    private const double MaxPixels = 16_000_000;

    // Taille d'une page dont PDFium ne donne pas la taille (A4, en points).
    private const float FallbackWidth = 595;
    private const float FallbackHeight = 842;

    // Durée d'une étape de rendu.
    private static readonly long Slice = Stopwatch.Frequency / 100;

    // Une page dessinée à la fois : les demandes attendent leur tour, celles abandonnées entre-temps sont sautées.
    private static readonly SemaphoreSlim Queue = new(1, 1);

    private readonly unsafe void* _buffer;
    private readonly unsafe void* _formInfo;
    private IntPtr _document;
    private IntPtr _form;
    private int _rendering;
    private bool _disposed;

    private unsafe PdfiumRenderedPdf(IntPtr document, void* buffer, IntPtr form, void* formInfo, IReadOnlyList<PdfPageSize> pages)
    {
        _document = document;
        _buffer = buffer;
        _form = form;
        _formInfo = formInfo;
        Pages = pages;
    }

    public IReadOnlyList<PdfPageSize> Pages { get; }

    /// <exception cref="PdfPasswordException">Mot de passe absent ou incorrect.</exception>
    /// <exception cref="PdfFileException">Contenu illisible.</exception>
    internal static unsafe PdfiumRenderedPdf Open(byte[] content, string? password)
    {
        ArgumentNullException.ThrowIfNull(content);
        lock (Gate)
        {
            EnsureInitialized();

            // PDFium lit le contenu au fur et à mesure : il reste en mémoire native jusqu'à la fermeture.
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

            var count = FPDF_GetPageCount(document);
            if (count <= 0)
            {
                FPDF_CloseDocument(document);
                NativeMemory.Free(buffer);
                throw new PdfFileException(PdfProblem.Unreadable, "Document sans page.");
            }

            var sizes = new PdfPageSize[count];
            for (var i = 0; i < count; i++)
            {
                sizes[i] = FPDF_GetPageSizeByIndexF(document, i, out var size) && size.Width > 0 && size.Height > 0
                    ? PdfPageSize.FromPoints(size.Width, size.Height)
                    : PdfPageSize.FromPoints(FallbackWidth, FallbackHeight);
            }

            // Champs de formulaire : dessinés par le module des formulaires, sans aucune fonction de rappel (version 1
            // de FPDF_FORMFILLINFO, ou 2 selon la compilation de PDFium). Sans lui, les pages restent lisibles.
            var formInfo = NativeMemory.AllocZeroed(FormFillInfoSize);
            var form = IntPtr.Zero;
            for (var version = 1; version <= 2 && form == IntPtr.Zero; version++)
            {
                *(int*)formInfo = version;
                form = FPDFDOC_InitFormFillEnvironment(document, (IntPtr)formInfo);
            }

            return new PdfiumRenderedPdf(document, buffer, form, formInfo, sizes);
        }
    }

    public Task<PdfPageImage?> RenderAsync(int index, double pixelWidth, CancellationToken cancellationToken = default)
    {
        if (index < 0 || index >= Pages.Count || !double.IsFinite(pixelWidth))
        {
            return Task.FromResult<PdfPageImage?>(null);
        }

        var size = Pages[index];
        var maxWidth = Math.Max(1, Math.Sqrt(MaxPixels * size.Width / size.Height));
        var width = (int)Math.Clamp(Math.Round(pixelWidth), 1, maxWidth);
        var height = (int)Math.Max(1, Math.Round(width * size.Height / size.Width));
        return RenderQueuedAsync(index, width, height, cancellationToken);
    }

    private async Task<PdfPageImage?> RenderQueuedAsync(int index, int width, int height, CancellationToken cancellationToken)
    {
        try
        {
            await Queue.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            return await Task.Run(() => Render(index, width, height, cancellationToken), CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            Queue.Release();
        }
    }

    private PdfPageImage? Render(int index, int width, int height, CancellationToken cancellationToken)
    {
        IntPtr page;
        lock (Gate)
        {
            if (_disposed || cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            page = FPDF_LoadPage(_document, index);
            if (page == IntPtr.Zero)
            {
                return null;
            }

            // Le document reste ouvert tant qu'une page est en cours de dessin (voir Dispose).
            _rendering++;
            if (_form != IntPtr.Zero)
            {
                FORM_OnAfterLoadPage(page, _form);
            }
        }

        try
        {
            // Tampon de l'image, rempli directement par PDFium (aucune copie).
            var pixels = GC.AllocateUninitializedArray<byte>(width * height * 4);
            return Draw(page, pixels, width, height, cancellationToken) ? new PdfPageImage(pixels, width, height) : null;
        }
        finally
        {
            lock (Gate)
            {
                if (_form != IntPtr.Zero)
                {
                    FORM_OnBeforeClosePage(page, _form);
                }

                FPDF_ClosePage(page);
                _rendering--;
                if (_disposed && _rendering == 0)
                {
                    Close();
                }
            }
        }
    }

    /// <summary>
    /// Dessine la page dans le tampon, par étapes courtes, puis ses champs de formulaire ; faux si le dessin est
    /// abandonné (document fermé, demande annulée) ou échoue.
    /// </summary>
    private unsafe bool Draw(IntPtr page, byte[] pixels, int width, int height, CancellationToken cancellationToken)
    {
        fixed (byte* scan = pixels)
        {
            var bitmap = IntPtr.Zero;
            try
            {
                long deadline = 0;
                var pause = new IfsdkPause { Version = 1, NeedToPauseNow = &NeedToPauseNow, User = &deadline };
                int status;
                lock (Gate)
                {
                    bitmap = FPDFBitmap_CreateEx(width, height, BitmapBgra, (IntPtr)scan, width * 4);
                    if (bitmap == IntPtr.Zero)
                    {
                        return false;
                    }

                    FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                    deadline = Stopwatch.GetTimestamp() + Slice;
                    status = FPDF_RenderPageBitmap_Start(bitmap, page, 0, 0, width, height, 0, RenderAnnotations, &pause);
                }

                while (status == RenderToBeContinued)
                {
                    // Laisse passer le texte (fil d'interface) qui attendrait PDFium.
                    Thread.Yield();
                    lock (Gate)
                    {
                        if (_disposed || cancellationToken.IsCancellationRequested)
                        {
                            return false;
                        }

                        deadline = Stopwatch.GetTimestamp() + Slice;
                        status = FPDF_RenderPage_Continue(page, &pause);
                    }
                }

                lock (Gate)
                {
                    if (status != RenderDone || _disposed)
                    {
                        return false;
                    }

                    if (_form != IntPtr.Zero)
                    {
                        FPDF_FFLDraw(_form, bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
                    }
                }

                return true;
            }
            finally
            {
                // Avant que le tampon ne soit plus épinglé : PDFium n'y touche plus après ceci.
                lock (Gate)
                {
                    FPDF_RenderPage_Close(page);
                    if (bitmap != IntPtr.Zero)
                    {
                        FPDFBitmap_Destroy(bitmap);
                    }
                }
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int NeedToPauseNow(IfsdkPause* pause) => Stopwatch.GetTimestamp() >= *(long*)pause->User ? 1 : 0;

    public void Dispose()
    {
        lock (Gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            // Une page en cours de dessin ferme le document à la fin de son rendu (voir Render).
            if (_rendering == 0)
            {
                Close();
            }
        }
    }

    // Sous Gate.
    private unsafe void Close()
    {
        if (_form != IntPtr.Zero)
        {
            FPDFDOC_ExitFormFillEnvironment(_form);
            _form = IntPtr.Zero;
        }

        FPDF_CloseDocument(_document);
        _document = IntPtr.Zero;
        NativeMemory.Free(_formInfo);
        NativeMemory.Free(_buffer);
    }
}
