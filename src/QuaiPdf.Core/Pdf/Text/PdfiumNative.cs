using System.Runtime.InteropServices;

namespace QuaiPdf.Core.Pdf.Text;

/// <summary>
/// Fonctions de PDFium utilisées par Quai PDF (API C publique : <c>fpdfview.h</c>, <c>fpdf_text.h</c>,
/// <c>fpdf_doc.h</c>, <c>fpdf_annot.h</c>, <c>fpdf_progressive.h</c> et <c>fpdf_formfill.h</c>). La bibliothèque n'est
/// pas prévue pour plusieurs fils : tout appel passe par <see cref="Gate"/>.
/// Le type C <c>unsigned long</c> fait 32 bits sous Windows et 64 bits sous Linux : <see cref="CULong"/>.
/// </summary>
internal static class PdfiumNative
{
    private const string Library = "pdfium";

    /// <summary>Erreur de <c>FPDF_GetLastError</c> : mot de passe absent ou incorrect.</summary>
    public const uint ErrorPassword = 4;

    /// <summary>Action « aller à une destination du document » (<c>PDFACTION_GOTO</c>).</summary>
    public const uint ActionGoTo = 1;

    /// <summary>Droit « copier ou extraire le texte » (bit 5 des permissions, ISO 32000-1, tableau 22).</summary>
    public const uint PermissionExtract = 1 << 4;

    /// <summary>Droit « imprimer » (bit 3 des permissions, ISO 32000-1, tableau 22).</summary>
    public const uint PermissionPrint = 1 << 2;

    private static readonly Lazy<bool> Initialized = new(() =>
    {
        FPDF_InitLibrary();
        return true;
    });

    public static Lock Gate { get; } = new();

    /// <summary>Initialise PDFium une fois pour toutes (à appeler sous <see cref="Gate"/>).</summary>
    public static void EnsureInitialized() => _ = Initialized.Value;

    [DllImport(Library)]
    private static extern void FPDF_InitLibrary();

    [DllImport(Library)]
    public static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport(Library)]
    public static extern void FPDF_CloseDocument(IntPtr document);

    [DllImport(Library)]
    public static extern uint FPDF_GetLastError();

    [DllImport(Library)]
    public static extern int FPDF_GetPageCount(IntPtr document);

    [DllImport(Library)]
    public static extern uint FPDF_GetDocPermissions(IntPtr document);

    [DllImport(Library)]
    public static extern IntPtr FPDF_LoadPage(IntPtr document, int index);

    [DllImport(Library)]
    public static extern void FPDF_ClosePage(IntPtr page);

    [DllImport(Library)]
    public static extern float FPDF_GetPageWidthF(IntPtr page);

    [DllImport(Library)]
    public static extern float FPDF_GetPageHeightF(IntPtr page);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDF_PageToDevice(
        IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, double pageX, double pageY, out int deviceX, out int deviceY);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDF_DeviceToPage(
        IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int deviceX, int deviceY, out double pageX, out double pageY);

    [DllImport(Library)]
    public static extern IntPtr FPDFText_LoadPage(IntPtr page);

    [DllImport(Library)]
    public static extern void FPDFText_ClosePage(IntPtr textPage);

    [DllImport(Library)]
    public static extern int FPDFText_CountChars(IntPtr textPage);

    [DllImport(Library)]
    public static extern uint FPDFText_GetUnicode(IntPtr textPage, int index);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFText_GetCharBox(IntPtr textPage, int index, out double left, out double right, out double bottom, out double top);

    [DllImport(Library)]
    public static extern int FPDFText_GetCharIndexAtPos(IntPtr textPage, double x, double y, double xTolerance, double yTolerance);

    [DllImport(Library)]
    public static extern int FPDFText_CountRects(IntPtr textPage, int start, int count);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFText_GetRect(IntPtr textPage, int index, out double left, out double top, out double right, out double bottom);

    [DllImport(Library)]
    public static extern int FPDFText_GetText(IntPtr textPage, int start, int count, [Out] ushort[] buffer);

    // ----- Plan du document (signets), fpdf_doc.h -----

    [DllImport(Library)]
    public static extern IntPtr FPDFBookmark_GetFirstChild(IntPtr document, IntPtr bookmark);

    [DllImport(Library)]
    public static extern IntPtr FPDFBookmark_GetNextSibling(IntPtr document, IntPtr bookmark);

    /// <summary>Titre en UTF-16LE, zéro final compris ; retourne la taille nécessaire en octets.</summary>
    [DllImport(Library)]
    public static extern CULong FPDFBookmark_GetTitle(IntPtr bookmark, [Out] byte[]? buffer, CULong length);

    [DllImport(Library)]
    public static extern IntPtr FPDFBookmark_GetDest(IntPtr document, IntPtr bookmark);

    [DllImport(Library)]
    public static extern IntPtr FPDFBookmark_GetAction(IntPtr bookmark);

    [DllImport(Library)]
    public static extern CULong FPDFAction_GetType(IntPtr action);

    [DllImport(Library)]
    public static extern IntPtr FPDFAction_GetDest(IntPtr document, IntPtr action);

    [DllImport(Library)]
    public static extern int FPDFDest_GetDestPageIndex(IntPtr document, IntPtr dest);

    /// <summary>Position visée dans la page (repère du PDF) : chaque valeur n'est valable que si son drapeau est vrai.</summary>
    [DllImport(Library)]
    public static extern int FPDFDest_GetLocationInPage(
        IntPtr dest, out int hasX, out int hasY, out int hasZoom, out float x, out float y, out float zoom);

    // ----- Liens, fpdf_doc.h (annotations /Link) et fpdf_text.h (adresses écrites dans le texte) -----

    /// <summary>Action « ouvrir une adresse » (<c>PDFACTION_URI</c>).</summary>
    public const uint ActionUri = 3;

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFLink_Enumerate(IntPtr page, ref int startPosition, out IntPtr link);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFLink_GetAnnotRect(IntPtr link, out FsRectF rect);

    [DllImport(Library)]
    public static extern int FPDFLink_CountQuadPoints(IntPtr link);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFLink_GetQuadPoints(IntPtr link, int index, out FsQuadPointsF quad);

    [DllImport(Library)]
    public static extern IntPtr FPDFLink_GetDest(IntPtr document, IntPtr link);

    [DllImport(Library)]
    public static extern IntPtr FPDFLink_GetAction(IntPtr link);

    /// <summary>Adresse d'une action URI, en ASCII, zéro final compris ; retourne la taille nécessaire.</summary>
    [DllImport(Library)]
    public static extern CULong FPDFAction_GetURIPath(IntPtr document, IntPtr action, [Out] byte[]? buffer, CULong length);

    [DllImport(Library)]
    public static extern IntPtr FPDFLink_LoadWebLinks(IntPtr textPage);

    [DllImport(Library)]
    public static extern int FPDFLink_CountWebLinks(IntPtr linkPage);

    /// <summary>Adresse en UTF-16, zéro final compris ; retourne le nombre de caractères nécessaires.</summary>
    [DllImport(Library)]
    public static extern int FPDFLink_GetURL(IntPtr linkPage, int index, [Out] ushort[]? buffer, int length);

    [DllImport(Library)]
    public static extern int FPDFLink_CountRects(IntPtr linkPage, int index);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFLink_GetRect(IntPtr linkPage, int index, int rect, out double left, out double top, out double right, out double bottom);

    [DllImport(Library)]
    public static extern void FPDFLink_CloseWebLinks(IntPtr linkPage);

    // ----- Annotations, fpdf_annot.h -----

    /// <summary>Sous-type <c>/Text</c>, la note (<c>FPDF_ANNOT_TEXT</c>).</summary>
    public const int AnnotText = 1;

    /// <summary>Sous-type <c>/FreeText</c> (<c>FPDF_ANNOT_FREETEXT</c>).</summary>
    public const int AnnotFreeText = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct FsRectF
    {
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
    }

    [DllImport(Library)]
    public static extern int FPDFPage_GetAnnotCount(IntPtr page);

    [DllImport(Library)]
    public static extern IntPtr FPDFPage_GetAnnot(IntPtr page, int index);

    [DllImport(Library)]
    public static extern void FPDFPage_CloseAnnot(IntPtr annotation);

    [DllImport(Library)]
    public static extern int FPDFAnnot_GetSubtype(IntPtr annotation);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFAnnot_GetRect(IntPtr annotation, out FsRectF rect);

    [DllImport(Library)]
    public static extern int FPDFAnnot_GetFlags(IntPtr annotation);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFAnnot_HasKey(IntPtr annotation, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);

    /// <summary>Sous-type <c>/Highlight</c> (<c>FPDF_ANNOT_HIGHLIGHT</c>).</summary>
    public const int AnnotHighlight = 9;

    /// <summary>Sous-type <c>/Stamp</c>, le tampon (<c>FPDF_ANNOT_STAMP</c>).</summary>
    public const int AnnotStamp = 13;

    /// <summary>Sous-types <c>/Underline</c>, <c>/Squiggly</c>, <c>/StrikeOut</c> (<c>FPDF_ANNOT_UNDERLINE</c>…).</summary>
    public const int AnnotUnderline = 10;
    public const int AnnotSquiggly = 11;
    public const int AnnotStrikeOut = 12;

    /// <summary>Quadrilatère d'un surlignage (<c>FS_QUADPOINTSF</c>), dans le repère du PDF.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FsQuadPointsF
    {
        public float X1;
        public float Y1;
        public float X2;
        public float Y2;
        public float X3;
        public float Y3;
        public float X4;
        public float Y4;
    }

    [DllImport(Library)]
    public static extern nuint FPDFAnnot_CountAttachmentPoints(IntPtr annotation);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDFAnnot_GetAttachmentPoints(IntPtr annotation, nuint index, out FsQuadPointsF quad);

    /// <summary>Valeur texte en UTF-16LE, zéro final compris ; retourne la taille nécessaire en octets.</summary>
    [DllImport(Library)]
    public static extern CULong FPDFAnnot_GetStringValue(IntPtr annotation, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [Out] byte[]? buffer, CULong length);

    // ----- Rendu des pages, fpdfview.h -----

    /// <summary>Dessiner aussi les annotations (<c>FPDF_ANNOT</c>).</summary>
    public const int RenderAnnotations = 0x01;

    /// <summary>Image en BGRA, 4 octets par pixel (<c>FPDFBitmap_BGRA</c>).</summary>
    public const int BitmapBgra = 4;

    [StructLayout(LayoutKind.Sequential)]
    public struct FsSizeF
    {
        public float Width;
        public float Height;
    }

    /// <summary>Taille d'une page (rotation comprise) sans analyser son contenu.</summary>
    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FPDF_GetPageSizeByIndexF(IntPtr document, int index, out FsSizeF size);

    [DllImport(Library)]
    public static extern IntPtr FPDFBitmap_Create(int width, int height, int alpha);

    /// <summary>Image posée sur un tampon fourni par l'appelant (gardé par lui, jamais libéré par PDFium).</summary>
    [DllImport(Library)]
    public static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr firstScan, int stride);

    [DllImport(Library)]
    public static extern int FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

    /// <summary>Rendu pour l'impression (<c>FPDF_PRINTING</c>) : annotations « à imprimer » seulement, comme Acrobat.</summary>
    public const int RenderPrinting = 0x800;

    /// <summary>Aplatir pour l'impression (<c>FLAT_PRINT</c>) : annotations et champs « à imprimer » versés dans la page.</summary>
    public const int FlattenPrint = 1;

    /// <summary>Résultat de <c>FPDFPage_Flatten</c> : échec (<c>FLATTEN_FAIL</c>).</summary>
    public const int FlattenFail = 0;

    /// <summary>
    /// Verse les annotations et les champs de formulaire de la page dans son contenu (comme Chrome avant d'imprimer : le
    /// rendu sans module de formulaire ne dessine pas les champs). La page est à recharger ensuite.
    /// </summary>
    [DllImport(Library)]
    public static extern int FPDFPage_Flatten(IntPtr page, int flag);

    /// <summary>Dessin sur un contexte GDI (imprimante) : Windows seulement.</summary>
    [DllImport(Library)]
    public static extern void FPDF_RenderPage(IntPtr deviceContext, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [DllImport(Library)]
    public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [DllImport(Library)]
    public static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);

    [DllImport(Library)]
    public static extern int FPDFBitmap_GetStride(IntPtr bitmap);

    [DllImport(Library)]
    public static extern void FPDFBitmap_Destroy(IntPtr bitmap);

    // ----- Rendu par étapes, fpdf_progressive.h (comme Chrome : PDFium rend la main entre deux étapes) -----

    /// <summary>Rendu à poursuivre (<c>FPDF_RENDER_TOBECONTINUED</c>).</summary>
    public const int RenderToBeContinued = 1;

    /// <summary>Rendu terminé (<c>FPDF_RENDER_DONE</c>).</summary>
    public const int RenderDone = 2;

    /// <summary>
    /// <c>IFSDK_PAUSE</c> : PDFium demande à <see cref="NeedToPauseNow"/> s'il doit s'interrompre (pointeur de
    /// fonction C sans convention particulière, donc <c>cdecl</c>).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct IfsdkPause
    {
        public int Version;
        public delegate* unmanaged[Cdecl]<IfsdkPause*, int> NeedToPauseNow;
        public void* User;
    }

    [DllImport(Library)]
    public static extern unsafe int FPDF_RenderPageBitmap_Start(
        IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags, IfsdkPause* pause);

    [DllImport(Library)]
    public static extern unsafe int FPDF_RenderPage_Continue(IntPtr page, IfsdkPause* pause);

    [DllImport(Library)]
    public static extern void FPDF_RenderPage_Close(IntPtr page);

    // ----- Champs de formulaire, fpdf_formfill.h (dessinés à part : FPDF_RenderPageBitmap les ignore) -----

    /// <summary>
    /// Taille réservée à <c>FPDF_FORMFILLINFO</c> (version 1 : un entier et une trentaine de pointeurs de fonction,
    /// tous laissés à zéro : PDFium vérifie chacun avant de l'appeler).
    /// </summary>
    public const int FormFillInfoSize = 512;

    [DllImport(Library)]
    public static extern IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr document, IntPtr formInfo);

    [DllImport(Library)]
    public static extern void FPDFDOC_ExitFormFillEnvironment(IntPtr form);

    [DllImport(Library)]
    public static extern void FORM_OnAfterLoadPage(IntPtr page, IntPtr form);

    [DllImport(Library)]
    public static extern void FORM_OnBeforeClosePage(IntPtr page, IntPtr form);

    [DllImport(Library)]
    public static extern void FPDF_FFLDraw(IntPtr form, IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);
}
