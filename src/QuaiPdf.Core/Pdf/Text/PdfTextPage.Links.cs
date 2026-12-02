using System.Runtime.InteropServices;
using System.Text;
using static QuaiPdf.Core.Pdf.Text.PdfiumNative;

namespace QuaiPdf.Core.Pdf.Text;

/// <summary>
/// Un lien d'une page : ses zones cliquables (même repère que la sélection de texte), et sa cible — une page du
/// document (avec, si le lien la précise, la position visée dans cette page) ou une adresse.
/// </summary>
/// <param name="TargetPage">Page visée (à partir de 0), ou -1.</param>
/// <param name="TargetPdfPoint">
/// Position visée dans la page cible, dans le repère du PDF (points, origine en bas à gauche, voir
/// <see cref="PdfTextPage.FromPdf"/>), ou <c>null</c>.
/// </param>
/// <param name="Uri">Adresse visée (lien web, courriel), ou <c>null</c>.</param>
public sealed record PdfLink(int Page, IReadOnlyList<PdfRect> Areas, int TargetPage, PdfPoint? TargetPdfPoint, string? Uri)
{
    public bool Contains(PdfPoint point) => Areas.Any(area => area.Contains(point));
}

/// <summary>Liens de la page, lus par PDFium : annotations <c>/Link</c>, puis adresses écrites dans le texte.</summary>
public sealed partial class PdfTextPage
{
    // Un document piégé pourrait annoncer des milliers de liens, ou des adresses immenses.
    private const int MaxLinks = 2000;
    private const int MaxUriLength = 8192;

    /// <summary>
    /// Liens de la page : ceux du document (annotations) d'abord ; puis, comme Chrome et Edge, les adresses web
    /// écrites en clair dans le texte (« https://… », « www.… »), sauf là où le document a déjà un lien.
    /// </summary>
    public IReadOnlyList<PdfLink> Links()
    {
        lock (Gate)
        {
            if (_owner.IsDisposed || _page == IntPtr.Zero)
            {
                return [];
            }

            var links = new List<PdfLink>();
            var position = 0;
            while (links.Count < MaxLinks && FPDFLink_Enumerate(_page, ref position, out var link) && link != IntPtr.Zero)
            {
                if (ReadLink(link) is { } read)
                {
                    links.Add(read);
                }
            }

            if (_text != IntPtr.Zero)
            {
                AddWebLinks(links);
            }

            return links;
        }
    }

    /// <summary>Point d'une page affichée qui correspond à un point du PDF (repère de la page), ou <c>null</c>.</summary>
    public PdfPoint? FromPdf(double x, double y)
    {
        lock (Gate)
        {
            return !_owner.IsDisposed && _page != IntPtr.Zero && ToDevice(x, y, out var px, out var py)
                ? new PdfPoint(px, py)
                : null;
        }
    }

    // Sous Gate.
    private PdfLink? ReadLink(IntPtr link)
    {
        var areas = new List<PdfRect>();
        var quads = Math.Min(FPDFLink_CountQuadPoints(link), MaxQuads);
        for (var i = 0; i < quads; i++)
        {
            if (FPDFLink_GetQuadPoints(link, i, out var q)
                && Area([(q.X1, q.Y1), (q.X2, q.Y2), (q.X3, q.Y3), (q.X4, q.Y4)]) is { Width: > 0, Height: > 0 } area)
            {
                areas.Add(area);
            }
        }

        if (areas.Count == 0 && FPDFLink_GetAnnotRect(link, out var rect)
            && Area([(rect.Left, rect.Top), (rect.Right, rect.Bottom)]) is { Width: > 0, Height: > 0 } whole)
        {
            areas.Add(whole);
        }

        if (areas.Count == 0)
        {
            return null;
        }

        var document = _owner.Handle;
        var destination = FPDFLink_GetDest(document, link);
        var action = FPDFLink_GetAction(link);
        if (destination == IntPtr.Zero && action != IntPtr.Zero)
        {
            switch (FPDFAction_GetType(action).Value)
            {
                case ActionGoTo:
                    destination = FPDFAction_GetDest(document, action);
                    break;
                case ActionUri:
                    return UriOf(document, action) is { } uri ? new PdfLink(Index, areas, -1, null, uri) : null;
            }
        }

        if (destination == IntPtr.Zero)
        {
            return null;
        }

        var target = FPDFDest_GetDestPageIndex(document, destination);
        if (target < 0 || target >= _owner.PageCount)
        {
            return null;
        }

        var point = FPDFDest_GetLocationInPage(destination, out var hasX, out var hasY, out _, out var x, out var y, out _) != 0
            && hasY != 0
            ? new PdfPoint(hasX != 0 ? x : 0, y)
            : (PdfPoint?)null;
        return new PdfLink(Index, areas, target, point, null);
    }

    // Sous Gate.
    private static string? UriOf(IntPtr document, IntPtr action)
    {
        var size = (int)Math.Min(FPDFAction_GetURIPath(document, action, null, new CULong(0)).Value, MaxUriLength);
        if (size <= 1)
        {
            return null;
        }

        var buffer = new byte[size];
        FPDFAction_GetURIPath(document, action, buffer, new CULong((uint)size));
        var uri = Encoding.ASCII.GetString(buffer, 0, size - 1).Trim();
        return uri.Length > 0 ? uri : null;
    }

    // Sous Gate.
    private void AddWebLinks(List<PdfLink> links)
    {
        var web = FPDFLink_LoadWebLinks(_text);
        if (web == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var count = Math.Min(FPDFLink_CountWebLinks(web), MaxLinks);
            for (var i = 0; i < count && links.Count < MaxLinks; i++)
            {
                var length = Math.Min(FPDFLink_GetURL(web, i, null, 0), MaxUriLength);
                if (length <= 1)
                {
                    continue;
                }

                var buffer = new ushort[length];
                var written = FPDFLink_GetURL(web, i, buffer, length);
                var chars = new char[Math.Clamp(written - 1, 0, length)];
                for (var c = 0; c < chars.Length; c++)
                {
                    chars[c] = (char)buffer[c];
                }

                var areas = new List<PdfRect>();
                var rects = Math.Min(FPDFLink_CountRects(web, i), MaxQuads);
                for (var r = 0; r < rects; r++)
                {
                    if (FPDFLink_GetRect(web, i, r, out var left, out var top, out var right, out var bottom)
                        && Area([((float)left, (float)top), ((float)right, (float)bottom)]) is { Width: > 0, Height: > 0 } area)
                    {
                        areas.Add(area);
                    }
                }

                // Le document a déjà un lien à cet endroit : c'est lui qui compte.
                if (chars.Length > 0 && areas.Count > 0
                    && !links.Any(l => areas.Any(a => l.Contains(new PdfPoint(a.X + (a.Width / 2), a.Y + (a.Height / 2))))))
                {
                    links.Add(new PdfLink(Index, areas, -1, null, new string(chars)));
                }
            }
        }
        finally
        {
            FPDFLink_CloseWebLinks(web);
        }
    }
}
