// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Samples.Manual;

/// <summary>
/// Adds the manual's building blocks to a <see cref="LayoutDocument"/>: numbered headings with
/// anchors, paragraphs written in a small inline markup, lists, tables, callouts and command
/// blocks. Each method is a few lines of Layout API calls, so the chapters read as content.
/// </summary>
/// <remarks>
/// The markup is <c>**bold**</c>, <c>*italic*</c> and <c>`code`</c>, and a reference in double square
/// brackets. The library prints every number and page of a reference once the layout has settled, and
/// links it:
/// <c>[[3.2]]</c> is "section 3.2, page N" and <c>[[nl:4.5]]</c> the same in Dutch;
/// <c>[[c:4]]</c> is the number of chapter 4;
/// <c>[[a:A]]</c> is "appendix A, page N";
/// <c>[[t:name]]</c> is the label and number of the table or figure whose anchor is <c>name</c>, and
/// <c>[[n:name]]</c> the number alone;
/// <c>[[p:name]]</c> is the page of the element whose anchor is <c>name</c>.
/// The key in <c>[[3.2]]</c> is the writer's own count of chapters and sections, which names the
/// anchor; a test checks that the number the library prints for it is the same.
/// </remarks>
public sealed partial class ManualWriter
{
    private static readonly Regex Spaces = MyWhitespace();

    private readonly LayoutDocument _doc;
    private readonly ManualStyles _s;
    private int _chapter;
    private int _section;
    private int _appendix;
    private int _indexAnchors;

    /// <summary>Creates a writer that adds to <paramref name="doc"/>.</summary>
    /// <param name="doc">The document to fill.</param>
    /// <param name="styles">The styles to draw with.</param>
    public ManualWriter(LayoutDocument doc, ManualStyles styles)
    {
        _doc = doc;
        _s = styles;
    }

    /// <summary>
    /// The width of the content box, in points, read from the document's page size and margins.
    /// Mirrored margins swap the two sides and leave the sum as it is.
    /// </summary>
    public double ContentWidth => _doc.PageSize.Width - _doc.Margins.Left - _doc.Margins.Right;

    /// <summary>
    /// The index entries registered so far: a term and the anchor of the heading or of the word it
    /// was registered on, in document order.
    /// </summary>
    public List<(string Term, string Anchor)> IndexEntries { get; } = [];

    /// <summary>Starts a chapter on the next right-hand page.</summary>
    /// <param name="title">The chapter title.</param>
    /// <param name="language">A BCP 47 tag when the chapter is not in English.</param>
    public void Chapter(string title, string? language = null)
    {
        _chapter++;
        _section = 0;
        AddHeading(title, 0, _s.Chapter, language, $"ch{_chapter}", PageBreakMode.Recto,
            new EdgeInsets(0, 0, 0, 0), numbered: true);
    }

    /// <summary>Starts an appendix.</summary>
    /// <param name="title">The appendix title.</param>
    /// <param name="breakBefore">
    /// Where the appendix starts; the default is the next right-hand page.
    /// </param>
    public void Appendix(string title, PageBreakMode breakBefore = PageBreakMode.Recto)
    {
        var letter = (char)('A' + _appendix++);
        _section = 0;
        _chapter = 0;
        // The document counts every numbered level-0 heading in one run, and a heading cannot start
        // a run of its own in letters (#286), so the letter of an appendix is part of its title.
        AddHeading($"Appendix {letter}. {title}", 0, _s.Chapter, null, $"app-{letter}", breakBefore,
            new EdgeInsets(breakBefore == PageBreakMode.None ? 18 : 0, 0, 0, 0), numbered: false);
    }

    /// <summary>Adds a numbered section heading that stays with the text after it.</summary>
    /// <param name="title">The section title.</param>
    /// <param name="language">A BCP 47 tag when the section is not in English.</param>
    /// <param name="index">The index terms this section is the place for.</param>
    public void Section(string title, string? language = null, string[]? index = null)
    {
        _section++;
        var prefix = _chapter > 0 ? $"{_chapter}.{_section}" : $"{(char)('A' + _appendix - 1)}.{_section}";
        var anchor = $"sec-{prefix}";
        foreach (var term in index ?? [])
            IndexEntries.Add((term, anchor));
        // The number of an appendix section is part of its title, like the letter of its appendix.
        var text = _chapter > 0 ? title : $"{prefix} {title}";
        AddHeading(text, 1, _s.Section, language, anchor, PageBreakMode.None,
            new EdgeInsets(10, 0, 0, 0), numbered: _chapter > 0);
    }

    /// <summary>Adds an unnumbered subsection heading.</summary>
    /// <param name="title">The subsection title.</param>
    /// <param name="language">A BCP 47 tag when the subsection is not in English.</param>
    public void Sub(string title, string? language = null)
    {
        _doc.Add(new Heading(title, _s.Subsection)
        {
            Level = 2,
            Numbered = false,
            KeepWithNext = true,
            Language = language,
            Margins = new EdgeInsets(4, 0, 0, 0),
            SpaceAfter = 4,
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
        var runs = Runs(markup, _s.Body);
        _doc.Add(new Paragraph(AnchorTerms(runs, index))
        {
            Language = language,
            KeepWithNext = keepWithNext,
            MinLinesBeforeBreak = 2,
            MinLinesAfterBreak = 2,
            Alignment = HorizontalAlignment.Left,
            SpaceAfter = 6,
        });
    }

    /// <summary>Adds a bulleted list.</summary>
    /// <param name="items">The items; a string is an item without a nested list.</param>
    public void Bullets(params Item[] items) => AddList(ListStyle.Unordered, null, items);

    /// <summary>Adds a bulleted list in another language.</summary>
    /// <param name="language">A BCP 47 tag for every item.</param>
    /// <param name="items">The items.</param>
    public void BulletsIn(string language, params Item[] items) =>
        AddList(ListStyle.Unordered, language, items);

    /// <summary>Adds a numbered list of steps.</summary>
    /// <param name="items">The steps; a string is a step without a nested list.</param>
    public void Steps(params Item[] items) => AddList(ListStyle.OrderedDecimal, null, items);

    /// <summary>Adds a shaded box with a label, for a warning or a hint.</summary>
    /// <param name="label">A short label such as NOTE or CAUTION.</param>
    /// <param name="text">The text of the box, in the inline markup.</param>
    /// <param name="language">A BCP 47 tag when the text is not in English.</param>
    public void Callout(string label, string text, string? language = null)
    {
        // The label is a bold run of its own, in front of the text of the one paragraph the block
        // holds. The block draws the shading and keeps its paragraph in one piece when it can.
        List<TextRun> runs = [new TextRun(label, _s.TableBold), new TextRun(" ", _s.TableBody)];
        runs.AddRange(CellRuns(Collapse(text), _s.TableBody));
        var block = new NoteBlock
        {
            Background = ManualStyles.Tint,
            Padding = new EdgeInsets(7, 9, 7, 9),
            KeepTogether = true,
            SpaceAfter = 8,
        };
        block.Add(new Paragraph(runs) { Language = language });
        _doc.Add(block);
    }

    /// <summary>Adds a command block, laid out exactly as written.</summary>
    /// <param name="text">The block; tabs move to the next multiple of eight columns.</param>
    /// <param name="anchor">A named destination for the block, or null.</param>
    public void CommandBlock(string text, string? anchor = null) =>
        _doc.Add(new Preformatted(text, _s.CodeBlock)
        {
            Anchor = anchor,
            KeepTogether = true,
            TabWidth = 8,
            SpaceAfter = 8,
        });

    /// <summary>
    /// Adds a table whose first row is a header that repeats on every page the table covers.
    /// </summary>
    /// <param name="widths">
    /// The relative column widths; they are scaled to fill the content width.
    /// </param>
    /// <param name="header">The header cells.</param>
    /// <param name="rows">
    /// The body rows, each cell in the inline markup. A line feed in a cell is a line break.
    /// </param>
    /// <param name="codeColumn">The zero-based column drawn in monospace, or -1 for none.</param>
    /// <param name="anchor">A named destination for the table, or null.</param>
    /// <param name="language">A BCP 47 tag when the table is not in English.</param>
    /// <param name="caption">
    /// The title of the table, in the inline markup. The document prints "Table N." in front of it.
    /// </param>
    public void Table(
        double[] widths, string[] header, IEnumerable<string[]> rows, int codeColumn = -1,
        string? anchor = null, string? language = null, string? caption = null)
    {
        var table = new TableElement
        {
            BorderColor = ManualStyles.Grey,
            BorderWidth = 0.4,
            SpaceAfter = 10,
            Anchor = anchor,
            Caption = caption is null ? null : new Caption(Runs(caption, _s.Caption)) { Spacing = 4 },
        };
        // The widths are points, so the proportions are scaled to the width of the text.
        var scale = ContentWidth / widths.Sum();
        table.SetColumnWidths([.. widths.Select(w => w * scale)]);
        var head = new Row { IsHeader = true, Background = ManualStyles.Brand };
        table.Add(head);
        foreach (var h in header)
        {
            head.AddCell(new Cell(Plain(h))
            {
                Style = _s.TableHead,
                Padding = new EdgeInsets(4, 5, 4, 5),
                Language = language,
            });
        }

        var zebra = false;
        foreach (var row in rows)
        {
            var r = new Row { Background = zebra ? new ColorRgb(0.96, 0.97, 0.97) : null };
            table.Add(r);
            zebra = !zebra;
            for (var c = 0; c < row.Length; c++)
            {
                var style = c == codeColumn ? _s.TableCode : _s.TableBody;
                r.AddCell(new Cell(CellRuns(row[c], style))
                {
                    Style = style,
                    Padding = new EdgeInsets(3.5, 5, 3.5, 5),
                    Language = language,
                });
            }
        }

        _doc.Add(table);
    }

    /// <summary>Adds a figure on a page of its own, scaled to fit the page with its caption.</summary>
    /// <param name="png">The bytes of the image.</param>
    /// <param name="altText">The alternate description.</param>
    /// <param name="anchor">A named destination for the figure.</param>
    /// <param name="caption">
    /// The title of the figure, in the inline markup. The document prints "Figure N." in front of it.
    /// </param>
    public void FigurePage(byte[] png, string altText, string anchor, string caption)
    {
        // FitToPage scales the image to the room a fresh page has less the caption's height and
        // its gap, so the caption stays under the picture on the same page.
        _doc.Add(new LayoutImage(png)
        {
            FitToPage = true,
            AltText = altText,
            Anchor = anchor,
            Alignment = HorizontalAlignment.Center,
            BreakBefore = PageBreakMode.Page,
            Caption = new Caption(Runs(caption, _s.Caption)) { Spacing = 6, Alignment = HorizontalAlignment.Center },
        });
    }

    /// <summary>
    /// Adds lines that hold a name, a run of dots and a value at the right margin, the shape of a
    /// price list.
    /// </summary>
    /// <param name="lines">The text at the left and at the right margin of each line.</param>
    public void LeaderLines(params (string Left, string Right)[] lines)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            _doc.Add(new Paragraph($"{lines[i].Left}\t{lines[i].Right}", _s.Body)
            {
                TabStops = [new TabStop(ContentWidth, TabAlignment.Right, TabLeader.Dots)],
                SpaceAfter = i == lines.Length - 1 ? 8 : 2.5,
            });
        }
    }

    /// <summary>
    /// Adds the index: one entry for each term, with the pages of the places it was registered on
    /// as the chapters were written.
    /// </summary>
    /// <param name="terms">The terms, in any order; the index sorts them.</param>
    public void Index(IEnumerable<string> terms)
    {
        var index = new IndexElement
        {
            EntryStyle = _s.Body,
            EntrySpacing = 2.5,
            TermComparer = StringComparer.OrdinalIgnoreCase,
        };
        foreach (var term in terms)
        {
            var anchors = IndexEntries
                .Where(e => string.Equals(e.Term, term, StringComparison.OrdinalIgnoreCase))
                .Select(e => e.Anchor)
                .Distinct()
                .ToArray();
            if (anchors.Length == 0)
                throw new InvalidOperationException($"No element is registered for the index term \"{term}\".");
            index.Add(term, anchors);
        }

        _doc.Add(index);
    }

    /// <summary>Turns inline markup into styled runs.</summary>
    /// <param name="markup">The text.</param>
    /// <param name="baseStyle">The style of unmarked text.</param>
    /// <param name="bold">The style of bold text, or null for the body bold.</param>
    /// <param name="italic">The style of italic text, or null for the body italic.</param>
    /// <param name="code">The style of monospace text, or null for the body monospace.</param>
    /// <param name="collapse">Whether white space, line feeds included, becomes one space.</param>
    /// <returns>The runs, in order.</returns>
    public List<TextRun> Runs(
        string markup, TextStyle baseStyle, TextStyle? bold = null, TextStyle? italic = null,
        TextStyle? code = null, bool collapse = true)
    {
        var boldStyle = bold ?? _s.Bold;
        var italicStyle = italic ?? _s.Italic;
        var codeStyle = code ?? _s.Code;
        var text = collapse ? Collapse(markup) : markup;
        var runs = new List<TextRun>();
        var buffer = new StringBuilder();
        var current = baseStyle;
        var isBold = false;
        var isItalic = false;
        var isCode = false;

        void Flush()
        {
            if (buffer.Length > 0)
                runs.Add(new TextRun(buffer.ToString(), current));
            buffer.Clear();
        }

        void Restyle()
        {
            Flush();
            current = isCode ? codeStyle : isBold ? boldStyle : isItalic ? italicStyle : baseStyle;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (text.AsSpan(i).StartsWith("[["))
            {
                var end = text.IndexOf("]]", i, StringComparison.Ordinal);
                Flush();
                runs.AddRange(Reference(text[(i + 2)..end], current));
                i = end + 1;
            }
            else if (text.AsSpan(i).StartsWith("**"))
            {
                isBold = !isBold;
                Restyle();
                i++;
            }
            else if (text[i] == '*')
            {
                isItalic = !isItalic;
                Restyle();
            }
            else if (text[i] == '`')
            {
                isCode = !isCode;
                Restyle();
            }
            else
            {
                buffer.Append(text[i]);
            }
        }

        Flush();
        return runs;
    }

    /// <summary>
    /// Collapses runs of white space, so a wrapped source string reads as one line.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with every run of white space as one space.</returns>
    public static string Collapse(string text) => Spaces.Replace(text.Trim(), " ");

    // A header cell holds one string in one style, so it gets the text without the markers.
    private static string Plain(string markup) =>
        markup.Replace("*", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);

    // The runs of a body cell: sans bold for **bold**, the cell's own style for everything else,
    // since the sample loads no sans italic. Line feeds stay, because they are line breaks there.
    private List<TextRun> CellRuns(string markup, TextStyle style) =>
        Runs(markup, style, bold: _s.TableBold, italic: style, code: _s.TableCode, collapse: false);

    // Registers each term at the word where the paragraph first says it, with an anchor on the run
    // that starts there, so the index prints the page that word is on and not the page the paragraph
    // starts on. A run that holds the start of the term is split in front of it; the term may go on
    // into the next run. A term the paragraph does not say is a mistake in the chapter.
    private List<TextRun> AnchorTerms(List<TextRun> runs, string[]? terms)
    {
        foreach (var term in terms ?? [])
        {
            var text = string.Concat(runs.Select(r => r.Text));
            var at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                throw new InvalidOperationException($"The paragraph does not say the index term \"{term}\".");
            var anchor = $"ix-{++_indexAnchors}";
            IndexEntries.Add((term, anchor));
            var offset = 0;
            for (var i = 0; i < runs.Count; i++)
            {
                var run = runs[i];
                if (at < offset + run.Text.Length)
                {
                    var cut = at - offset;
                    var tail = new TextRun(run.Text[cut..], run.Style) { Anchor = anchor };
                    runs[i] = tail;
                    if (cut > 0)
                        runs.Insert(i, new TextRun(run.Text[..cut], run.Style));
                    break;
                }

                offset += run.Text.Length;
            }
        }

        return runs;
    }

    // The runs of one reference. The library prints the numbers and the pages, so the text of the
    // chapters names an anchor and never a number that could go out of date.
    private static TextRun[] Reference(string spec, TextStyle style)
    {
        var link = ManualStyles.WithColor(style, ManualStyles.LinkBlue);
        var colon = spec.IndexOf(':', StringComparison.Ordinal);
        var kind = colon < 0 ? "" : spec[..colon];
        var key = spec[(colon + 1)..];
        return kind switch
        {
            "" =>
            [
                new TextRun("section ", style), TextRun.HeadingReference($"sec-{key}", link),
                new TextRun(", page ", style), TextRun.PageReference($"sec-{key}", link),
            ],
            "nl" =>
            [
                new TextRun("paragraaf ", style), TextRun.HeadingReference($"sec-{key}", link),
                new TextRun(", pagina ", style), TextRun.PageReference($"sec-{key}", link),
            ],
            "a" =>
            [
                new TextRun($"appendix {key}", ManualStyles.WithAnchorLink(style, $"app-{key}")),
                new TextRun(", page ", style), TextRun.PageReference($"app-{key}", link),
            ],
            "c" => [TextRun.HeadingReference($"ch{key}", link)],
            "t" => [TextRun.CaptionReference(key, link)],
            "n" => [TextRun.CaptionReference(key, link, includeLabel: false)],
            "p" => [TextRun.PageReference(key, link)],
            _ => throw new ArgumentException($"The reference \"{spec}\" is of no known kind.", nameof(spec)),
        };
    }

    private void AddList(ListStyle style, string? language, Item[] items)
    {
        var list = new ListElement(style)
        {
            DefaultStyle = _s.Body,
            Indent = 20,
            SpaceAfter = 6,
        };
        foreach (var item in items)
            list.Add(ToListItem(item, language));
        _doc.Add(list);
    }

    // Each level of nested items becomes the children of the item above it.
    private ListItem ToListItem(Item item, string? language)
    {
        var result = new ListItem(Runs(item.Text, _s.Body)) { Language = language };
        foreach (var child in item.Children)
            result.AddChild(ToListItem(child, language));
        return result;
    }

    private void AddHeading(
        string text, int level, TextStyle style, string? language, string anchor,
        PageBreakMode breakBefore, EdgeInsets margins, bool numbered)
    {
        _doc.Add(new Heading(text, style)
        {
            Level = level,
            Numbered = numbered,
            Anchor = anchor,
            Language = language,
            BreakBefore = breakBefore,
            KeepWithNext = true,
            Margins = margins,
            SpaceAfter = level == 0 ? 10 : 5,
        });
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MyWhitespace();
}
