using System.Buffers.Binary;
using System.Text;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;

namespace QuaiPdf.Core.Tests.Support;

/// <summary>
/// PDF écrits à la main, objet par objet, pour les cas que PDFsharp ne fabrique pas : polices intégrées homonymes,
/// champ de formulaire.
/// </summary>
internal static class RawPdf
{
    /// <summary>Nom des polices homonymes : ONLYOFFICE nomme toujours ainsi sa première police (BAAAAA+…).</summary>
    public const string SharedFontName = "BAAAAA+QuaiTest";

    /// <summary>Page de 400 × 200 points avec une ligne de huit glyphes n° 1 de 40 points, de (20, 60) à (340, 92).</summary>
    public static readonly PdfRect GlyphLine = new(20 * PdfPageSize.PixelsPerPoint, 108 * PdfPageSize.PixelsPerPoint,
        320 * PdfPageSize.PixelsPerPoint, 32 * PdfPageSize.PixelsPerPoint);

    /// <summary>
    /// Une page avec une ligne de texte dans une police TrueType intégrée nommée <see cref="SharedFontName"/>, sous-ensemble
    /// renuméroté comme ceux d'ONLYOFFICE (glyphe n° 1 = première lettre utilisée). <paramref name="solid"/> : le glyphe
    /// n° 1 est un pavé plein (ligne noire) ; sinon un petit point (ligne presque blanche). Les deux documents ont la même
    /// structure, les mêmes numéros d'objets et des polices de même nom et de même taille : seul le dessin change.
    /// </summary>
    public static byte[] WithSharedFontName(bool solid)
    {
        var font = TrueType(solid ? (0, 0, 1000, 800) : (450, 0, 550, 100));
        return Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            Stream(string.Empty, Encoding.ASCII.GetBytes("BT /F1 40 Tf 20 60 Td <00010001000100010001000100010001> Tj ET")),
            $"<< /Type /Font /Subtype /Type0 /BaseFont /{SharedFontName} /Encoding /Identity-H /DescendantFonts [6 0 R] >>",
            $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{SharedFontName} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> "
                + "/FontDescriptor 7 0 R /DW 1000 /CIDToGIDMap /Identity >>",
            $"<< /Type /FontDescriptor /FontName /{SharedFontName} /Flags 4 /FontBBox [0 0 1000 800] /ItalicAngle 0 /Ascent 800 "
                + "/Descent -200 /CapHeight 800 /StemV 80 /FontFile2 8 0 R >>",
            Stream($"/Length1 {font.Length}", font));
    }

    /// <summary>
    /// Page de 200 × 100 points avec un champ texte de formulaire de (50, 25) à (150, 75), dont l'apparence est un aplat
    /// noir : rectangle <see cref="FieldArea"/> à 100 %.
    /// </summary>
    public static byte[] FormField() => Build(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Annots [4 0 R] >>",
        "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /Rect [50 25 150 75] /F 4 /P 3 0 R /AP << /N 5 0 R >> >>",
        Stream("/Type /XObject /Subtype /Form /BBox [0 0 100 50]", Encoding.ASCII.GetBytes("0 g 0 0 100 50 re f")));

    public static readonly PdfRect FieldArea = new(50 * PdfPageSize.PixelsPerPoint, 25 * PdfPageSize.PixelsPerPoint,
        100 * PdfPageSize.PixelsPerPoint, 50 * PdfPageSize.PixelsPerPoint);

    private static byte[] Stream(string entries, byte[] data)
    {
        var head = Encoding.ASCII.GetBytes($"<< {entries} /Length {data.Length} >>\nstream\n");
        return [.. head, .. data, .. "\nendstream"u8];
    }

    private static byte[] Build(params object[] objects)
    {
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));

        Write("%PDF-1.7\n");
        var offsets = new List<long>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(output.Position);
            Write($"{i + 1} 0 obj\n");
            output.Write(objects[i] is string text ? Encoding.ASCII.GetBytes(text) : (byte[])objects[i]);
            Write("\nendobj\n");
        }

        var xref = output.Position;
        Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    /// <summary>
    /// Police TrueType minimale : glyphe 0 vide, glyphe 1 rectangle plein (unités de 1/1000 de corps), chasse 1000.
    /// </summary>
    private static byte[] TrueType((int X0, int Y0, int X1, int Y1) box)
    {
        var glyph = new Writer()
            .I16(1).I16(box.X0).I16(box.Y0).I16(box.X1).I16(box.Y1) // un contour et sa boîte
            .U16(3).U16(0) // dernier point du contour, pas d'instructions
            .U8(1).U8(1).U8(1).U8(1) // quatre points sur la courbe, coordonnées sur 16 bits
            .I16(box.X0).I16(0).I16(box.X1 - box.X0).I16(0)
            .I16(box.Y0).I16(box.Y1 - box.Y0).I16(0).I16(box.Y0 - box.Y1)
            .ToArray();

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["glyf"] = glyph,
            ["head"] = new Writer()
                .U32(0x00010000).U32(0x00010000).U32(0).U32(0x5F0F3CF5).U16(3).U16(1000)
                .U32(0).U32(0).U32(0).U32(0) // dates de création et de modification
                .I16(0).I16(0).I16(1000).I16(800).U16(0).U16(8).I16(2).I16(0).I16(0)
                .ToArray(),
            ["hhea"] = new Writer()
                .U32(0x00010000).I16(800).I16(-200).I16(0).U16(1000).I16(0).I16(0).I16(1000).I16(1).I16(0).I16(0)
                .I16(0).I16(0).I16(0).I16(0).I16(0).U16(2)
                .ToArray(),
            ["hmtx"] = new Writer().U16(1000).I16(0).U16(1000).I16(box.X0).ToArray(),
            ["loca"] = new Writer().U16(0).U16(0).U16((ushort)(glyph.Length / 2)).ToArray(),
            ["maxp"] = new Writer().U32(0x00010000).U16(2).U16(4).U16(1).U16(0).U16(0).U16(2)
                .U16(0).U16(0).U16(0).U16(0).U16(0).U16(0).U16(0).U16(0).ToArray(),
        };

        var font = new Writer();
        var count = (ushort)tables.Count;
        var power = 1 << (int)Math.Log2(count);
        font.U32(0x00010000).U16(count).U16((ushort)(power * 16)).U16((ushort)Math.Log2(count)).U16((ushort)((count - power) * 16));
        var offset = 12 + (16 * count);
        foreach (var (tag, data) in tables)
        {
            font.Tag(tag).U32(Checksum(data)).U32((uint)offset).U32((uint)data.Length);
            offset += Padded(data.Length);
        }

        foreach (var data in tables.Values)
        {
            font.Bytes(data).Bytes(new byte[Padded(data.Length) - data.Length]);
        }

        return font.ToArray();
    }

    private static int Padded(int length) => (length + 3) & ~3;

    private static uint Checksum(byte[] data)
    {
        var padded = new byte[Padded(data.Length)];
        data.CopyTo(padded, 0);
        uint sum = 0;
        for (var i = 0; i < padded.Length; i += 4)
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(padded.AsSpan(i));
        }

        return sum;
    }

    /// <summary>Écriture gros-boutiste (ordre des octets de TrueType).</summary>
    private sealed class Writer
    {
        private readonly MemoryStream _stream = new();

        public Writer U8(byte value)
        {
            _stream.WriteByte(value);
            return this;
        }

        public Writer U16(ushort value) => Bytes([(byte)(value >> 8), (byte)value]);

        public Writer I16(int value) => U16((ushort)(short)value);

        public Writer U32(uint value) => Bytes([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

        public Writer Tag(string tag) => Bytes(Encoding.ASCII.GetBytes(tag));

        public Writer Bytes(byte[] data)
        {
            _stream.Write(data);
            return this;
        }

        public byte[] ToArray() => _stream.ToArray();
    }
}
