using System.IO.Compression;
using System.Text;
using PdfSharp.Pdf;
using QuaiPdf.Core.Pdf.Text;
using static QuaiPdf.Core.Pdf.PdfTextBoxes;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Un tampon du document (annotation <c>/Stamp</c>) : image de signature posée par Quai PDF, ou tampon d'Acrobat
/// (« Approuvé »…). <see cref="Index"/> est sa place dans la liste <c>/Annots</c> de la page.
/// </summary>
/// <param name="Area">Rectangle affiché, en pixels à 100 %.</param>
/// <param name="CanDelete">Son auteur ne l'a pas verrouillé.</param>
public sealed record PdfStamp(int Page, int Index, PdfRect Area, bool CanDelete)
{
    public bool Contains(PdfPoint point) => Area.Contains(point);
}

/// <summary>
/// Images posées sur les pages (signature scannée, logo) : annotations <c>/Stamp</c> (ISO 32000-1, 12.5.6.12), le format
/// des tampons d'Acrobat, avec une apparence qui dessine l'image (Chrome, Edge et Acrobat l'affichent et l'impriment).
/// L'image est écrite en RVB compressé, sa transparence dans un masque (<c>/SMask</c>) : le fond d'une signature reste
/// transparent. Elle reste droite à l'écran sur une page tournée.
/// </summary>
public static class PdfStamps
{
    /// <summary>Plus grand côté d'une image posée, en pixels : au-delà, elle est réduite (la page reste légère).</summary>
    public const int MaxImageSide = 2000;

    /// <summary>
    /// Pose une image sur la page, dans le rectangle affiché <paramref name="area"/> (pixels à 100 %), sans la
    /// déformer : elle est centrée dans le rectangle à sa plus grande taille possible.
    /// </summary>
    /// <exception cref="ArgumentException">Image vide, ou rectangle vide.</exception>
    public static byte[] Add(byte[] content, int page, PdfRect area, PdfPageImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Width <= 0 || image.Height <= 0 || image.Bgra.Length < image.Width * image.Height * 4)
        {
            throw new ArgumentException("Image vide ou incomplète.", nameof(image));
        }

        if (area.Width <= 0 || area.Height <= 0)
        {
            throw new ArgumentException("Rectangle vide.", nameof(area));
        }

        var fitted = Fit(area, image.Width / (double)image.Height);
        return PdfOperations.Transform(content, document =>
        {
            var pdfPage = PageAt(document, page);
            var geometry = PageGeometry.Of(pdfPage);
            var x = fitted.X / PdfPageSize.PixelsPerPoint;
            var y = fitted.Y / PdfPageSize.PixelsPerPoint;
            var width = fitted.Width / PdfPageSize.PixelsPerPoint;
            var height = fitted.Height / PdfPageSize.PixelsPerPoint;
            var (left, bottom, right, top) = geometry.ToUser(x, y, width, height);

            var annotation = new PdfDictionary(document);
            annotation.Elements["/Type"] = new PdfName("/Annot");
            annotation.Elements["/Subtype"] = new PdfName("/Stamp");
            annotation.Elements["/Name"] = new PdfName("/Image");
            annotation.Elements["/NM"] = new PdfString($"quaipdf-{Guid.NewGuid():N}");
            annotation.Elements["/CreationDate"] = new PdfString(DateString());
            annotation.Elements["/M"] = new PdfString(DateString());
            annotation.Elements["/F"] = new PdfInteger(FlagPrint);
            annotation.Elements["/Rect"] = Numbers(document, left, bottom, right, top);
            if (pdfPage.Reference is { } pageReference)
            {
                annotation.Elements["/P"] = pageReference;
            }

            var appearance = new PdfDictionary(document);
            appearance.Elements["/N"] = Appearance(document, image, width, height, geometry.Rotation).Reference!;
            annotation.Elements["/AP"] = appearance;
            document.Internals.AddObject(annotation);
            Annotations(document, pdfPage, create: true)!.Elements.Add(annotation.Reference!);
        });
    }

    /// <summary>Supprime un tampon (avec sa bulle et les réponses qui s'y rattachent).</summary>
    /// <exception cref="InvalidOperationException">Ce n'est pas un tampon, ou son auteur l'a verrouillé.</exception>
    public static byte[] Delete(byte[] content, int page, int index)
    {
        return PdfOperations.Transform(content, document =>
        {
            var pdfPage = PageAt(document, page);
            var annotations = Annotations(document, pdfPage, create: false);
            if (annotations is null || index < 0 || index >= annotations.Elements.Count
                || PdfObjects.Resolve(annotations.Elements[index]) is not PdfDictionary annotation
                || annotation.Elements.GetName("/Subtype") != "/Stamp")
            {
                throw new InvalidOperationException("Ce tampon n'existe plus dans le document.");
            }

            if ((annotation.Elements.GetInteger("/F") & (FlagReadOnly | FlagLocked)) != 0)
            {
                throw new InvalidOperationException("L'auteur de ce tampon l'a verrouillé.");
            }

            Remove(document, pdfPage, annotation);
        });
    }

    /// <summary>Plus grand rectangle aux proportions de l'image, centré dans <paramref name="area"/>.</summary>
    public static PdfRect Fit(PdfRect area, double ratio)
    {
        var width = Math.Min(area.Width, area.Height * ratio);
        var height = width / ratio;
        return new PdfRect(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height);
    }

    /// <summary>Apparence : l'image étirée sur toute la forme, tournée par la matrice pour rester droite à l'écran.</summary>
    private static PdfDictionary Appearance(PdfDocument document, PdfPageImage image, double width, double height, int rotation)
    {
        var xobjects = new PdfDictionary(document);
        xobjects.Elements["/Im0"] = Image(document, image).Reference;
        var resources = new PdfDictionary(document);
        resources.Elements["/XObject"] = xobjects;

        var form = new PdfDictionary(document);
        form.Elements["/Type"] = new PdfName("/XObject");
        form.Elements["/Subtype"] = new PdfName("/Form");
        form.Elements["/FormType"] = new PdfInteger(1);
        form.Elements["/BBox"] = Numbers(document, 0, 0, width, height);
        form.Elements["/Matrix"] = rotation switch
        {
            90 => Numbers(document, 0, 1, -1, 0, 0, 0),
            180 => Numbers(document, -1, 0, 0, -1, 0, 0),
            270 => Numbers(document, 0, -1, 1, 0, 0, 0),
            _ => Numbers(document, 1, 0, 0, 1, 0, 0),
        };
        form.Elements["/Resources"] = resources;
        form.CreateStream(Encoding.ASCII.GetBytes(Invariant($"q {width:0.###} 0 0 {height:0.###} 0 0 cm /Im0 Do Q\n")));
        document.Internals.AddObject(form);
        return form;
    }

    /// <summary>Image en RVB compressé (<c>/FlateDecode</c>), et sa transparence en masque si elle en a une.</summary>
    private static PdfDictionary Image(PdfDocument document, PdfPageImage image)
    {
        var pixels = image.Width * image.Height;
        var rgb = new byte[pixels * 3];
        var alpha = new byte[pixels];
        var transparent = false;
        for (var i = 0; i < pixels; i++)
        {
            rgb[(i * 3) + 0] = image.Bgra[(i * 4) + 2];
            rgb[(i * 3) + 1] = image.Bgra[(i * 4) + 1];
            rgb[(i * 3) + 2] = image.Bgra[i * 4];
            alpha[i] = image.Bgra[(i * 4) + 3];
            transparent |= alpha[i] != 255;
        }

        var picture = Stream(document, image.Width, image.Height, "/DeviceRGB", rgb);
        if (transparent)
        {
            picture.Elements["/SMask"] = Stream(document, image.Width, image.Height, "/DeviceGray", alpha).Reference;
        }

        return picture;
    }

    private static PdfDictionary Stream(PdfDocument document, int width, int height, string colorSpace, byte[] data)
    {
        var stream = new PdfDictionary(document);
        stream.Elements["/Type"] = new PdfName("/XObject");
        stream.Elements["/Subtype"] = new PdfName("/Image");
        stream.Elements["/Width"] = new PdfInteger(width);
        stream.Elements["/Height"] = new PdfInteger(height);
        stream.Elements["/ColorSpace"] = new PdfName(colorSpace);
        stream.Elements["/BitsPerComponent"] = new PdfInteger(8);
        stream.Elements["/Filter"] = new PdfName("/FlateDecode");
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        stream.CreateStream(compressed.ToArray());
        document.Internals.AddObject(stream);
        return stream;
    }
}
