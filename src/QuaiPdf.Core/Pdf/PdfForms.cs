using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using QuaiPdf.Core.Pdf.Text;
using static QuaiPdf.Core.Pdf.PdfObjects;

namespace QuaiPdf.Core.Pdf;

/// <summary>Sorte d'un champ de formulaire qu'on peut remplir.</summary>
public enum PdfFieldKind
{
    Text,
    CheckBox,
    Radio,
    ComboBox,
    ListBox,
}

/// <summary>Un choix d'un champ : la valeur écrite dans le PDF et le texte montré.</summary>
public sealed record PdfFormOption(string Export, string Display);

/// <summary>
/// Un champ du formulaire du document (AcroForm) : son nom complet (« client.nom »), son libellé (infobulle de
/// l'auteur, sinon son nom), sa sorte, sa valeur, ses choix, ce que son auteur permet, et où il est (première page où
/// il apparaît, rectangle affiché en pixels à 100 %).
/// </summary>
/// <param name="Value">
/// Texte d'un champ texte ou liste ; nom de l'état coché d'une case ou d'un bouton radio, ou chaîne vide.
/// </param>
public sealed record PdfFormField(
    string Name,
    string Label,
    PdfFieldKind Kind,
    string Value,
    IReadOnlyList<PdfFormOption> Options,
    bool IsReadOnly,
    bool IsMultiline,
    bool IsPassword,
    int MaxLength,
    int Page,
    PdfRect? Area);

/// <summary>
/// Formulaires PDF (AcroForm, ISO 32000-1, 12.7) : lecture des champs avec PDFsharp, et remplissage d'un champ comme
/// une modification du document (un contenu en entrée, un nouveau en sortie). Chaque valeur écrite reçoit son
/// apparence : texte en Helvetica à la taille et la couleur de l'auteur (<c>/DA</c>), fond et bordure de l'auteur
/// (<c>/MK</c>) ; case ou bouton radio mis dans l'état voulu (<c>/AS</c>). Chrome, Edge, Acrobat et l'impression
/// montrent ainsi la valeur, sans dépendre d'une apparence à refaire par le lecteur.
/// </summary>
public static partial class PdfForms
{
    // Drapeaux de champ (/Ff, ISO 32000-1, tableaux 221, 226, 228, 230).
    private const int FlagReadOnly = 1 << 0;
    private const int FlagMultiline = 1 << 12;
    private const int FlagPassword = 1 << 13;
    private const int FlagRadio = 1 << 15;
    private const int FlagPushButton = 1 << 16;
    private const int FlagCombo = 1 << 17;

    private const string FontResource = "/QHelv";
    private const double LineSpacing = 1.15;

    /// <summary>Champs à remplir du document, dans l'ordre du formulaire (signatures et boutons exclus).</summary>
    public static IReadOnlyList<PdfFormField> Read(byte[] content)
    {
        using var document = PdfOperations.Open(content, PdfDocumentOpenMode.Import);
        var pages = PageIndex(document);
        var fields = new List<PdfFormField>();
        foreach (var node in Fields(document))
        {
            if (Describe(node, pages) is { } field)
            {
                fields.Add(field);
            }
        }

        return fields;
    }

    /// <summary>
    /// Remplit un champ : texte d'un champ texte ou liste, état d'une case (vide ou « Off » : décochée) ou d'un groupe
    /// de boutons radio (nom de l'état choisi, vide : aucun).
    /// </summary>
    /// <exception cref="InvalidOperationException">Champ introuvable, ou son auteur l'a mis en lecture seule.</exception>
    public static byte[] SetValue(byte[] content, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        return PdfOperations.Transform(content, document =>
        {
            var node = Fields(document).FirstOrDefault(f => f.Name == name)
                ?? throw new InvalidOperationException("Ce champ n'existe plus dans le document.");
            if ((node.Flags & FlagReadOnly) != 0)
            {
                throw new InvalidOperationException("L'auteur du document a mis ce champ en lecture seule.");
            }

            switch (KindOf(node))
            {
                case PdfFieldKind.CheckBox:
                    SetState(node, IsOff(value) ? null : value, checkBox: true);
                    break;
                case PdfFieldKind.Radio:
                    SetState(node, IsOff(value) ? null : value, checkBox: false);
                    break;
                case PdfFieldKind.ListBox:
                    SetChoice(document, node, value, list: true);
                    break;
                case PdfFieldKind.ComboBox:
                    SetChoice(document, node, value, list: false);
                    break;
                case PdfFieldKind.Text:
                    var text = node.MaxLength > 0 && value.Length > node.MaxLength ? value[..node.MaxLength] : value;
                    node.Field.Elements["/V"] = new PdfString(text, PdfStringEncoding.Unicode);
                    foreach (var widget in node.Widgets)
                    {
                        Appearance(document, node, widget, TextLines(node, widget, text));
                    }

                    break;
                default:
                    throw new InvalidOperationException("Ce champ ne se remplit pas ici.");
            }
        });
    }

    // ----- Lecture -----

    /// <summary>Un champ terminal du formulaire, avec ce qu'il hérite de ses parents, et ses widgets.</summary>
    private sealed record FieldNode(
        PdfDictionary Field, string Name, string Type, int Flags, PdfItem? Value, string Appearance, int Alignment, int MaxLength, IReadOnlyList<PdfDictionary> Widgets);

    private static List<FieldNode> Fields(PdfDocument document)
    {
        var fields = new List<FieldNode>();
        if (document.Internals.Catalog.Elements.GetDictionary("/AcroForm") is not { } form)
        {
            return fields;
        }

        var defaultAppearance = form.Elements.GetString("/DA");
        var seen = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        foreach (var root in Items(form.Elements["/Fields"]).Select(Resolve).OfType<PdfDictionary>())
        {
            Collect(root, string.Empty, string.Empty, 0, null, defaultAppearance, 0, 0, 0);
        }

        return fields;

        void Collect(PdfDictionary node, string parent, string type, int flags, PdfItem? value, string appearance, int alignment, int maxLength, int depth)
        {
            if (depth > MaxDepth || fields.Count >= MaxItems || !seen.Add(node))
            {
                return;
            }

            var partial = node.Elements.GetString("/T");
            var name = partial.Length == 0 ? parent : parent.Length == 0 ? partial : $"{parent}.{partial}";
            type = node.Elements.GetName("/FT") is { Length: > 0 } ft ? ft : type;
            flags = node.Elements.ContainsKey("/Ff") ? node.Elements.GetInteger("/Ff") : flags;
            value = node.Elements["/V"] ?? value;
            appearance = node.Elements.GetString("/DA") is { Length: > 0 } da ? da : appearance;
            alignment = node.Elements.ContainsKey("/Q") ? node.Elements.GetInteger("/Q") : alignment;
            maxLength = node.Elements.ContainsKey("/MaxLen") ? node.Elements.GetInteger("/MaxLen") : maxLength;

            var kids = Items(node.Elements["/Kids"]).Select(Resolve).OfType<PdfDictionary>().ToList();
            var childFields = kids.Where(k => k.Elements.ContainsKey("/T")).ToList();
            if (childFields.Count > 0)
            {
                foreach (var child in childFields)
                {
                    Collect(child, name, type, flags, value, appearance, alignment, maxLength, depth + 1);
                }

                return;
            }

            // Terminal : ses enfants sont ses widgets, ou il est lui-même son widget.
            IReadOnlyList<PdfDictionary> widgets = kids.Count > 0 ? kids : [node];
            fields.Add(new FieldNode(node, name, type, flags, value, appearance, alignment, maxLength, widgets));
        }
    }

    private static PdfFieldKind? KindOf(FieldNode node) => node.Type switch
    {
        "/Tx" => PdfFieldKind.Text,
        "/Btn" when (node.Flags & FlagPushButton) != 0 => null,
        "/Btn" when (node.Flags & FlagRadio) != 0 => PdfFieldKind.Radio,
        "/Btn" => PdfFieldKind.CheckBox,
        "/Ch" when (node.Flags & FlagCombo) != 0 => PdfFieldKind.ComboBox,
        "/Ch" => PdfFieldKind.ListBox,
        _ => null,
    };

    private static PdfFormField? Describe(FieldNode node, Dictionary<PdfObject, int> pages)
    {
        if (KindOf(node) is not { } kind || node.Name.Length == 0)
        {
            return null;
        }

        var label = node.Field.Elements.GetString("/TU") is { Length: > 0 } tooltip ? tooltip : node.Name;
        var options = kind switch
        {
            PdfFieldKind.CheckBox => [.. node.Widgets.SelectMany(OnStates).Distinct().Take(1).Select(s => new PdfFormOption(s, s))],
            PdfFieldKind.Radio => RadioOptions(node),
            PdfFieldKind.ComboBox or PdfFieldKind.ListBox => ChoiceOptions(node.Field),
            _ => Array.Empty<PdfFormOption>(),
        };

        var value = node.Value switch
        {
            PdfName state => state.Value.TrimStart('/'),
            PdfString text => text.Value,
            PdfArray { Elements.Count: > 0 } many when many.Elements[0] is PdfString first => first.Value,
            _ => string.Empty,
        };
        if (kind is PdfFieldKind.CheckBox or PdfFieldKind.Radio && IsOff(value))
        {
            value = string.Empty;
        }

        var page = -1;
        PdfRect? area = null;
        foreach (var widget in node.Widgets)
        {
            if (PageOf(widget, pages) is { } found && found.Index >= 0)
            {
                page = found.Index;
                area = Area(widget, found.Page);
                break;
            }
        }

        return new PdfFormField(
            node.Name,
            label,
            kind,
            value,
            options,
            IsReadOnly: (node.Flags & FlagReadOnly) != 0,
            IsMultiline: (node.Flags & FlagMultiline) != 0,
            IsPassword: (node.Flags & FlagPassword) != 0,
            node.MaxLength,
            page,
            area);
    }

    /// <summary>États « coché » d'un widget (les clés de son apparence normale, sauf <c>/Off</c>).</summary>
    private static IEnumerable<string> OnStates(PdfDictionary widget) =>
        widget.Elements.GetDictionary("/AP")?.Elements.GetDictionary("/N") is { } normal
            ? normal.Elements.Keys.Select(k => k.TrimStart('/')).Where(k => !IsOff(k))
            : [];

    /// <summary>Choix d'un groupe de boutons radio : l'état de chaque bouton, montré avec son libellé <c>/Opt</c> s'il en a.</summary>
    private static IReadOnlyList<PdfFormOption> RadioOptions(FieldNode node)
    {
        var labels = Items(node.Field.Elements["/Opt"]).Select(o => o is PdfString s ? s.Value : null).ToList();
        var options = new List<PdfFormOption>();
        for (var i = 0; i < node.Widgets.Count; i++)
        {
            foreach (var state in OnStates(node.Widgets[i]))
            {
                if (options.All(o => o.Export != state))
                {
                    options.Add(new PdfFormOption(state, i < labels.Count && labels[i] is { Length: > 0 } label ? label : state));
                }
            }
        }

        return options;
    }

    private static IReadOnlyList<PdfFormOption> ChoiceOptions(PdfDictionary field) =>
        [.. Items(field.Elements["/Opt"]).Select(Resolve).Zip(Items(field.Elements["/Opt"]), (resolved, raw) => (resolved, raw))
            .Select(o => o.raw switch
            {
                PdfString text => new PdfFormOption(text.Value, text.Value),
                _ when o.resolved is PdfArray { Elements.Count: >= 2 } pair && pair.Elements[0] is PdfString export && pair.Elements[1] is PdfString display
                    => new PdfFormOption(export.Value, display.Value),
                _ => null,
            })
            .OfType<PdfFormOption>()];

    private static Dictionary<PdfObject, int> PageIndex(PdfDocument document)
    {
        var pages = new Dictionary<PdfObject, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < document.PageCount; i++)
        {
            pages.TryAdd(document.Pages[i], i);
            foreach (var annotation in Items(document.Pages[i].Elements["/Annots"]).Select(Resolve).OfType<PdfDictionary>())
            {
                pages.TryAdd(annotation, i);
            }
        }

        return pages;
    }

    private static (int Index, PdfPage Page)? PageOf(PdfDictionary widget, Dictionary<PdfObject, int> pages)
    {
        if (pages.TryGetValue(widget, out var index) || (Resolve(widget.Elements["/P"]) is { } page && pages.TryGetValue(page, out index)))
        {
            var pdfPage = pages.First(p => p.Value == index && p.Key is PdfPage).Key as PdfPage;
            return pdfPage is null ? null : (index, pdfPage);
        }

        return null;
    }

    private static PdfRect? Area(PdfDictionary widget, PdfPage page)
    {
        if (Resolve(widget.Elements["/Rect"]) is not PdfArray { Elements.Count: 4 } rect)
        {
            return null;
        }

        var (x, y, w, h) = PageGeometry.Of(page).ToDisplay(rect.Elements.GetReal(0), rect.Elements.GetReal(1), rect.Elements.GetReal(2), rect.Elements.GetReal(3));
        return new PdfRect(x * PdfPageSize.PixelsPerPoint, y * PdfPageSize.PixelsPerPoint, w * PdfPageSize.PixelsPerPoint, h * PdfPageSize.PixelsPerPoint);
    }

    private static bool IsOff(string value) => value.Length == 0 || value.Equals("Off", StringComparison.OrdinalIgnoreCase);

    // ----- Écriture -----

    /// <summary>Case ou groupe de boutons radio : la valeur du champ et l'état affiché de chaque widget.</summary>
    private static void SetState(FieldNode node, string? state, bool checkBox)
    {
        string? chosen = null;
        foreach (var widget in node.Widgets)
        {
            var states = OnStates(widget).ToList();

            // Une case n'a qu'un état « coché », quel que soit le nom qu'on lui donne ; un bouton radio, le sien.
            var on = state is null ? null : checkBox ? states.FirstOrDefault() : states.FirstOrDefault(s => s == state);
            widget.Elements["/AS"] = new PdfName("/" + (on ?? "Off"));
            chosen ??= on;
        }

        if (state is not null && chosen is null)
        {
            throw new InvalidOperationException("Ce choix n'existe pas pour ce champ.");
        }

        node.Field.Elements["/V"] = new PdfName("/" + (chosen ?? "Off"));
    }

    /// <summary>Liste (déroulante ou non) : la valeur choisie, son rang, et l'apparence de chaque widget.</summary>
    private static void SetChoice(PdfDocument document, FieldNode node, string value, bool list)
    {
        var options = ChoiceOptions(node.Field);
        var index = options.ToList().FindIndex(o => o.Export == value);
        node.Field.Elements["/V"] = new PdfString(value, PdfStringEncoding.Unicode);
        if (index >= 0)
        {
            node.Field.Elements["/I"] = new PdfArray(document, new PdfInteger(index));
        }
        else
        {
            node.Field.Elements.Remove("/I");
        }

        var shown = index >= 0 ? options[index].Display : value;
        foreach (var widget in node.Widgets)
        {
            Appearance(document, node, widget, list ? ListLines(options, index) : [new Line(shown, false)]);
        }
    }

    private sealed record Line(string Text, bool Selected);

    private static List<Line> TextLines(FieldNode node, PdfDictionary widget, string text)
    {
        if ((node.Flags & FlagPassword) != 0)
        {
            text = new string('•', text.Length);
        }

        if ((node.Flags & FlagMultiline) == 0)
        {
            return [new Line(text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace('\n', ' '), false)];
        }

        var (width, _) = Size(widget);
        var size = FontSize(node, widget, text, multiline: true);
        var lines = new List<Line>();
        foreach (var paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var current = new StringBuilder();
            foreach (var word in paragraph.Split(' '))
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (current.Length > 0 && Helvetica.Width(candidate, size) > width - 4)
                {
                    lines.Add(new Line(current.ToString(), false));
                    current.Clear().Append(word);
                }
                else
                {
                    current.Clear().Append(candidate);
                }
            }

            lines.Add(new Line(current.ToString(), false));
        }

        return lines;
    }

    private static List<Line> ListLines(IReadOnlyList<PdfFormOption> options, int selected) =>
        [.. options.Select((o, i) => new Line(o.Display, i == selected))];

    /// <summary>
    /// Apparence d'un widget de texte ou de liste : fond et bordure de l'auteur (<c>/MK</c>), texte en Helvetica à la
    /// taille et la couleur de <c>/DA</c> (taille 0 : ajustée au champ), aligné selon <c>/Q</c>, découpé au champ.
    /// </summary>
    private static void Appearance(PdfDocument document, FieldNode node, PdfDictionary widget, IReadOnlyList<Line> lines)
    {
        var (width, height) = Size(widget);
        var style = PdfTextStyle.Parse(node.Appearance);
        var multiline = lines.Count > 1 || (node.Flags & FlagMultiline) != 0;
        var size = FontSize(node, widget, string.Join(' ', lines.Select(l => l.Text)), multiline);
        var mk = widget.Elements.GetDictionary("/MK");

        var stream = new MemoryStream();
        Write(stream, "/Tx BMC\nq\n");
        if (Color(mk?.Elements["/BG"]) is { } background)
        {
            Write(stream, PdfTextBoxes.Invariant($"{background} rg 0 0 {width:0.###} {height:0.###} re f\n"));
        }

        if (Color(mk?.Elements["/BC"]) is { } border)
        {
            Write(stream, PdfTextBoxes.Invariant($"{border} RG 1 w 0.5 0.5 {width - 1:0.###} {height - 1:0.###} re S\n"));
        }

        Write(stream, PdfTextBoxes.Invariant($"1 1 {width - 2:0.###} {height - 2:0.###} re W n\n"));
        var ascent = Helvetica.Ascent * size / 1000;
        var descent = Helvetica.Descent * size / 1000;
        var lineHeight = size * LineSpacing;
        var y = multiline ? height - 2 - ascent : ((height - (ascent + descent)) / 2) + descent;
        foreach (var line in lines)
        {
            if (line.Selected)
            {
                Write(stream, PdfTextBoxes.Invariant($"0.6 0.75 0.95 rg 1 {y - descent:0.###} {width - 2:0.###} {lineHeight:0.###} re f\n"));
            }

            var textWidth = Helvetica.Width(line.Text, size);
            var x = node.Alignment switch
            {
                1 => (width - textWidth) / 2,
                2 => width - 2 - textWidth,
                _ => 2,
            };
            Write(stream, PdfTextBoxes.Invariant($"BT\n{FontResource} {size:0.###} Tf\n{style.Color.R:0.###} {style.Color.G:0.###} {style.Color.B:0.###} rg\n{x:0.###} {y:0.###} Td\n"));
            Helvetica.WriteLiteral(stream, line.Text);
            Write(stream, " Tj\nET\n");
            y -= lineHeight;
        }

        Write(stream, "Q\nEMC\n");

        var font = new PdfDictionary(document);
        font.Elements["/Type"] = new PdfName("/Font");
        font.Elements["/Subtype"] = new PdfName("/Type1");
        font.Elements["/BaseFont"] = new PdfName("/Helvetica");
        font.Elements["/Encoding"] = new PdfName("/WinAnsiEncoding");
        var fonts = new PdfDictionary(document);
        fonts.Elements[FontResource] = font;
        var resources = new PdfDictionary(document);
        resources.Elements["/Font"] = fonts;

        var form = new PdfDictionary(document);
        form.Elements["/Type"] = new PdfName("/XObject");
        form.Elements["/Subtype"] = new PdfName("/Form");
        form.Elements["/FormType"] = new PdfInteger(1);
        form.Elements["/BBox"] = PdfTextBoxes.Numbers(document, 0, 0, width, height);
        form.Elements["/Resources"] = resources;
        form.CreateStream(stream.ToArray());
        document.Internals.AddObject(form);

        var appearance = new PdfDictionary(document);
        appearance.Elements["/N"] = form.Reference!;
        widget.Elements["/AP"] = appearance;
    }

    private static (double Width, double Height) Size(PdfDictionary widget) =>
        Resolve(widget.Elements["/Rect"]) is PdfArray { Elements.Count: 4 } rect
            ? (Math.Abs(rect.Elements.GetReal(2) - rect.Elements.GetReal(0)), Math.Abs(rect.Elements.GetReal(3) - rect.Elements.GetReal(1)))
            : (100, 20);

    /// <summary>Taille du texte : celle de <c>/DA</c>, ou, pour la taille 0, ajustée à la hauteur et à la largeur du champ.</summary>
    private static double FontSize(FieldNode node, PdfDictionary widget, string text, bool multiline)
    {
        if (!AutoSize().IsMatch(node.Appearance))
        {
            return PdfTextStyle.Parse(node.Appearance).FontSize;
        }

        if (multiline)
        {
            return 10;
        }

        var (width, height) = Size(widget);
        var size = Math.Clamp((height - 2) / ((Helvetica.Ascent + Helvetica.Descent) / 1000) * 0.8, PdfTextStyle.MinFontSize, 12);
        var textWidth = Helvetica.Width(text, size);
        return textWidth > width - 4 && textWidth > 0 ? Math.Max(PdfTextStyle.MinFontSize, size * (width - 4) / textWidth) : size;
    }

    /// <summary>Couleur d'une entrée de <c>/MK</c> (gris, RVB ou CMJN) en opérandes de couleur, ou <c>null</c>.</summary>
    private static string? Color(PdfItem? item)
    {
        if (Resolve(item) is not PdfArray array)
        {
            return null;
        }

        var values = array.Elements.Select(e => e switch
        {
            PdfInteger i => (double?)i.Value,
            PdfReal r => r.Value,
            _ => null,
        }).ToList();
        if (values.Any(v => v is null))
        {
            return null;
        }

        var (r, g, b) = values.Count switch
        {
            1 => (values[0]!.Value, values[0]!.Value, values[0]!.Value),
            3 => (values[0]!.Value, values[1]!.Value, values[2]!.Value),
            4 => ((1 - values[0]!.Value) * (1 - values[3]!.Value), (1 - values[1]!.Value) * (1 - values[3]!.Value), (1 - values[2]!.Value) * (1 - values[3]!.Value)),
            _ => (-1d, -1d, -1d),
        };
        return r < 0 ? null : PdfTextBoxes.Invariant($"{r:0.###} {g:0.###} {b:0.###}");
    }

    private static void Write(Stream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text));

    [GeneratedRegex(@"(^|\s)0(\.0+)?\s+Tf\b")]
    private static partial Regex AutoSize();
}
