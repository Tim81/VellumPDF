// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Samples.Manual;

/// <summary>
/// Adds the manual's building blocks to a <see cref="LayoutDocument"/>: headings, paragraphs written
/// in a small inline markup, lists, tables, note boxes and command blocks. Each method is a few lines
/// of Layout API calls, so the chapters read as content.
/// </summary>
/// <remarks>
/// The markup is <c>**bold**</c>, <c>*italic*</c> and <c>`code`</c>, and a reference such as
/// <c>[[section:first-start]]</c>. A reference holds a kind and the name a chapter, section, table or
/// figure was given, and the library prints the number or the page and links it:
/// <c>section</c> is "section 3.4, page 8" and <c>paragraaf</c> the same in Dutch;
/// <c>chapter</c> is the number of a chapter;
/// <c>caption</c> is the label and number of a table or figure, and <c>number</c> the number alone;
/// <c>page</c> is the page of any name.
/// The save refuses a name that nothing in the document has.
/// </remarks>
/// <param name="doc">The document to fill.</param>
/// <param name="s">The styles to draw with.</param>
public sealed partial class ManualWriter(LayoutDocument doc, ManualStyles s)
{
    // The index entries so far: a term and the name of the section or of the word it is about.
    private readonly List<(string Term, string Anchor)> _index = [];
    private int _appendices;
    private int _appendixSections;

    /// <summary>Starts a chapter on the next right-hand page.</summary>
    /// <param name="title">The chapter title.</param>
    /// <param name="name">The name references use.</param>
    /// <param name="language">A BCP 47 tag when the chapter is not in English.</param>
    public void Chapter(string title, string name, string? language = null) => doc.Add(new Heading(title, s.Chapter)
    {
        Level = 0,
        Anchor = name,
        Language = language,
        BreakBefore = PageBreakMode.Recto,
        KeepWithNext = true,
        SpaceAfter = 10,
    });

    /// <summary>Adds a section heading that stays with the text after it.</summary>
    /// <param name="title">The section title.</param>
    /// <param name="name">The name references use.</param>
    /// <param name="language">A BCP 47 tag when the section is not in English.</param>
    /// <param name="index">The index terms this section is the place for.</param>
    public void Section(string title, string name, string? language = null, string[]? index = null)
    {
        foreach (var term in index ?? [])
            _index.Add((term, name));
        doc.Add(new Heading(title, s.Section)
        {
            Level = 1,
            Anchor = name,
            Language = language,
            KeepWithNext = true,
            Margins = new EdgeInsets(10, 0, 0, 0),
            SpaceAfter = 5,
        });
    }

    /// <summary>Adds an unnumbered subsection heading.</summary>
    /// <param name="title">The subsection title.</param>
    public void Sub(string title) => doc.Add(new Heading(title, s.Subsection)
    {
        Level = 2,
        Numbered = false,
        KeepWithNext = true,
        Margins = new EdgeInsets(4, 0, 0, 0),
        SpaceAfter = 4,
    });

    /// <summary>Starts an appendix.</summary>
    /// <param name="title">The appendix title.</param>
    /// <param name="name">The name references use.</param>
    /// <param name="newPage">
    /// Whether the appendix starts on the next right-hand page and not under the text before it.
    /// </param>
    public void Appendix(string title, string name, bool newPage = true)
    {
        // The document counts every numbered level-0 heading in one run, and a heading cannot start
        // a run of its own in letters (#286), so the letter of an appendix is part of its title.
        _appendices++;
        _appendixSections = 0;
        doc.Add(new Heading($"Appendix {AppendixLetter}. {title}", s.Chapter)
        {
            Level = 0,
            Numbered = false,
            Anchor = name,
            BreakBefore = newPage ? PageBreakMode.Recto : PageBreakMode.None,
            KeepWithNext = true,
            Margins = new EdgeInsets(newPage ? 0 : 18, 0, 0, 0),
            SpaceAfter = 10,
        });
    }

    // A for the first appendix.
    private char AppendixLetter => (char)('A' + _appendices - 1);

    /// <summary>Adds a section heading in an appendix, with its number in the title.</summary>
    /// <param name="title">The section title.</param>
    /// <param name="name">The name references use.</param>
    /// <param name="index">The index terms this section is the place for.</param>
    public void AppendixSection(string title, string name, string[]? index = null)
    {
        foreach (var term in index ?? [])
            _index.Add((term, name));
        _appendixSections++;
        doc.Add(new Heading($"{AppendixLetter}.{_appendixSections} {title}", s.Section)
        {
            Level = 1,
            Numbered = false,
            Anchor = name,
            KeepWithNext = true,
            Margins = new EdgeInsets(10, 0, 0, 0),
            SpaceAfter = 5,
        });
    }

    /// <summary>Adds a paragraph written in the inline markup.</summary>
    /// <param name="markup">The text.</param>
    /// <param name="language">A BCP 47 tag when the paragraph is not in English.</param>
    /// <param name="keepWithNext">
    /// Whether the paragraph stays on a page with the element after it.
    /// </param>
    /// <param name="index">The index terms this paragraph says; each is anchored at its first mention.</param>
    public void P(string markup, string? language = null, bool keepWithNext = false, string[]? index = null)
    {
        var runs = BodyRuns(markup);
        foreach (var term in index ?? [])
            AnchorTerm(runs, term);
        doc.Add(new Paragraph(runs)
        {
            Language = language,
            KeepWithNext = keepWithNext,
            MinLinesBeforeBreak = 2,
            MinLinesAfterBreak = 2,
            SpaceAfter = 6,
        });
    }

    /// <summary>Adds a bulleted list.</summary>
    /// <param name="items">The items; a string is an item without a nested list.</param>
    public void Bullets(params Item[] items) => AddList(ListStyle.Unordered, null, items);

    /// <summary>Adds a bulleted list in another language.</summary>
    /// <param name="language">A BCP 47 tag for every item.</param>
    /// <param name="items">The items.</param>
    public void BulletsIn(string language, params Item[] items) => AddList(ListStyle.Unordered, language, items);

    /// <summary>Adds a numbered list of steps.</summary>
    /// <param name="items">The steps; a string is a step without a nested list.</param>
    public void Steps(params Item[] items) => AddList(ListStyle.OrderedDecimal, null, items);

    private void AddList(ListStyle style, string? language, Item[] items)
    {
        var list = new ListElement(style) { DefaultStyle = s.Body, Indent = 20, SpaceAfter = 6 };
        foreach (var item in items)
            list.Add(ToListItem(item, language));
        doc.Add(list);
    }

    private ListItem ToListItem(Item item, string? language)
    {
        var result = new ListItem(BodyRuns(item.Text)) { Language = language };
        foreach (var child in item.Children)
            result.AddChild(ToListItem(child, language));
        return result;
    }

    /// <summary>Adds a shaded box with a label, for a warning or a hint.</summary>
    /// <param name="label">A short label such as NOTE or CAUTION.</param>
    /// <param name="text">The text of the box, in the inline markup.</param>
    /// <param name="language">A BCP 47 tag when the text is not in English.</param>
    public void Callout(string label, string text, string? language = null)
    {
        var block = new NoteBlock
        {
            Background = ManualStyles.Tint,
            Padding = new EdgeInsets(7, 9, 7, 9),
            KeepTogether = true,
            SpaceAfter = 8,
        };
        List<TextRun> runs = [new TextRun(label + " ", s.TableBold), .. CellRuns(OneLine(text), s.TableBody)];
        block.Add(new Paragraph(runs) { Language = language });
        doc.Add(block);
    }

    /// <summary>Adds a command block, laid out exactly as written.</summary>
    /// <param name="text">The block; tabs move to the next multiple of eight columns.</param>
    public void CommandBlock(string text) => doc.Add(new Preformatted(text, s.CodeBlock)
    {
        KeepTogether = true,
        TabWidth = 8,
        SpaceAfter = 8,
    });

    /// <summary>
    /// Adds a table whose first row is a header that repeats on every page the table covers.
    /// </summary>
    /// <param name="widths">
    /// The relative column widths; they are scaled to fill the width of the text.
    /// </param>
    /// <param name="header">The header cells.</param>
    /// <param name="rows">
    /// The body rows, each cell in the inline markup. A line feed in a cell is a line break.
    /// </param>
    /// <param name="caption">
    /// The title of the table, in the inline markup. The document prints "Table N." in front of it.
    /// </param>
    /// <param name="name">The name references use, or null.</param>
    /// <param name="codeColumn">The zero-based column drawn in monospace, or -1 for none.</param>
    /// <param name="language">A BCP 47 tag when the table is not in English.</param>
    public void Table(
        double[] widths, string[] header, string[][] rows, string caption,
        string? name = null, int codeColumn = -1, string? language = null)
    {
        var table = new TableElement
        {
            BorderColor = ManualStyles.Grey,
            BorderWidth = 0.4,
            SpaceAfter = 10,
            Anchor = name,
            Caption = new Caption(CellRuns(caption, s.Caption)) { Spacing = 4 },
        };
        // The widths are points, so the proportions are scaled to the width of the text.
        var scale = PageGeometry.TextWidth / widths.Sum();
        table.SetColumnWidths([.. widths.Select(w => w * scale)]);
        AddHeaderRow(table, header, language);
        for (var i = 0; i < rows.Length; i++)
            AddBodyRow(table, rows[i], shaded: i % 2 == 1, codeColumn, language);
        doc.Add(table);
    }

    private void AddHeaderRow(TableElement table, string[] cells, string? language)
    {
        var row = new Row { IsHeader = true, Background = ManualStyles.Brand };
        table.Add(row);
        foreach (var text in cells)
            row.AddCell(new Cell(text) { Style = s.TableHead, Padding = new EdgeInsets(4, 5, 4, 5), Language = language });
    }

    private void AddBodyRow(TableElement table, string[] cells, bool shaded, int codeColumn, string? language)
    {
        var row = new Row { Background = shaded ? ManualStyles.Stripe : null };
        table.Add(row);
        for (var i = 0; i < cells.Length; i++)
        {
            var style = i == codeColumn ? s.TableCode : s.TableBody;
            row.AddCell(new Cell(CellRuns(cells[i], style))
            {
                Style = style,
                Padding = new EdgeInsets(3.5, 5, 3.5, 5),
                Language = language,
            });
        }
    }

    /// <summary>Adds a figure on a page of its own, scaled to fit the page with its caption.</summary>
    /// <param name="png">The bytes of the image.</param>
    /// <param name="altText">The alternate description.</param>
    /// <param name="name">The name references use.</param>
    /// <param name="caption">The title of the figure. The document prints "Figure N." in front of it.</param>
    public void FigurePage(byte[] png, string altText, string name, string caption) => doc.Add(new LayoutImage(png)
    {
        FitToPage = true,
        AltText = altText,
        Anchor = name,
        Alignment = HorizontalAlignment.Center,
        BreakBefore = PageBreakMode.Page,
        Caption = new Caption(caption, s.Caption) { Spacing = 6, Alignment = HorizontalAlignment.Center },
    });

    /// <summary>
    /// Adds lines that hold a name, a run of dots and a value at the right margin, the shape of a
    /// price list.
    /// </summary>
    /// <param name="lines">The text at the left and at the right margin of each line.</param>
    public void LeaderLines(params (string Left, string Right)[] lines)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            doc.Add(new Paragraph($"{lines[i].Left}\t{lines[i].Right}", s.Body)
            {
                TabStops = [new TabStop(PageGeometry.TextWidth, TabAlignment.Right, TabLeader.Dots)],
                SpaceAfter = i == lines.Length - 1 ? 8 : 2.5,
            });
        }
    }

    /// <summary>
    /// Adds the index: one entry for each term, with the pages of the places it was registered on
    /// as the chapters were written.
    /// </summary>
    public void Index()
    {
        var index = new IndexElement
        {
            EntryStyle = s.Body,
            EntrySpacing = 2.5,
            TermComparer = StringComparer.OrdinalIgnoreCase,
        };
        foreach (var term in _index.GroupBy(e => e.Term))
            index.Add(term.Key, [.. term.Select(e => e.Anchor)]);
        doc.Add(index);
    }

    // Registers a term at the word where the paragraph first says it. The run that holds the start
    // of the word is cut in front of it, and the second part gets the anchor, so that the index
    // prints the page of the word and not the page where the paragraph starts.
    private void AnchorTerm(List<TextRun> runs, string term)
    {
        var at = string.Concat(runs.Select(r => r.Text)).IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            throw new ArgumentException($"The paragraph does not say the index term \"{term}\".", nameof(term));
        var i = 0;
        while (at >= runs[i].Text.Length)
            at -= runs[i++].Text.Length;
        var (text, style) = (runs[i].Text, runs[i].Style);
        var anchor = $"index-{_index.Count}";
        _index.Add((term, anchor));
        runs[i] = new TextRun(text[at..], style) { Anchor = anchor };
        if (at > 0)
            runs.Insert(i, new TextRun(text[..at], style));
    }

    private List<TextRun> BodyRuns(string markup) => Runs(OneLine(markup), s.Body, s.Bold, s.Italic, s.Code);

    // The sample loads no sans italic, so italic in a cell is drawn as the rest of it.
    private List<TextRun> CellRuns(string markup, TextStyle style) => Runs(markup, style, s.TableBold, style, s.TableCode);

    // Turns the inline markup into runs. The text between two pieces of markup is plain.
    private static List<TextRun> Runs(string markup, TextStyle plain, TextStyle bold, TextStyle italic, TextStyle code)
    {
        var runs = new List<TextRun>();
        var at = 0;
        foreach (Match piece in Markup().Matches(markup))
        {
            Add(markup[at..piece.Index], plain);
            at = piece.Index + piece.Length;
            if (piece.Groups["name"].Success)
                runs.AddRange(Reference(piece.Groups["kind"].Value, piece.Groups["name"].Value, plain));
            Add(piece.Groups["bold"].Value, bold);
            Add(piece.Groups["italic"].Value, italic);
            Add(piece.Groups["code"].Value, code);
        }

        Add(markup[at..], plain);
        return runs;

        void Add(string text, TextStyle style)
        {
            if (text.Contains("[[") || text.Contains('*') || text.Contains('`'))
                throw new ArgumentException($"The markup is not closed, or not known, in \"{text}\".", nameof(markup));
            if (text.Length > 0)
                runs.Add(new TextRun(style == code ? text : BeforeUnit().Replace(text, "\u00A0"), style));
        }
    }

    // The runs of one reference. The library prints the numbers and the pages. The chapters hold only
    // names, so a number cannot go out of date when a section is added.
    private static TextRun[] Reference(string kind, string name, TextStyle style)
    {
        var link = ManualStyles.Copy(style, ManualStyles.LinkBlue);
        return kind switch
        {
            "section" =>
            [
                new TextRun("section ", style), TextRun.HeadingReference(name, link),
                new TextRun(", page ", style), TextRun.PageReference(name, link),
            ],
            "paragraaf" =>
            [
                new TextRun("paragraaf ", style), TextRun.HeadingReference(name, link),
                new TextRun(", pagina ", style), TextRun.PageReference(name, link),
            ],
            "chapter" => [TextRun.HeadingReference(name, link)],
            "caption" => [TextRun.CaptionReference(name, link)],
            "number" => [TextRun.CaptionReference(name, link, includeLabel: false)],
            "page" => [TextRun.PageReference(name, link)],
            _ => throw new ArgumentException($"\"{kind}\" is no kind of reference (to \"{name}\").", nameof(kind)),
        };
    }

    // A wrapped source string reads as one line.
    private static string OneLine(string text) => WhiteSpace().Replace(text.Trim(), " ");

    [GeneratedRegex(@"\[\[(?<kind>\w+):(?<name>[\w-]+)\]\]|\*\*(?<bold>.+?)\*\*|\*(?<italic>.+?)\*|`(?<code>.+?)`")]
    private static partial Regex Markup();

    // The space between a number and its unit, which becomes a no-break space.
    [GeneratedRegex(@"(?<=\d) (?=(cm|m|mm|µm|µg|kg|W|V|volt|Hz|hertz|GHz|ampère|dB|°C|percent)(?!\w))")]
    private static partial Regex BeforeUnit();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
