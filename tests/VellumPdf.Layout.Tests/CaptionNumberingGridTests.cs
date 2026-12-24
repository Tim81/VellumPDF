// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Caption numbering over every kind, caption position and context a caption is drawn in (#301). One
/// generated test saves a document for each cell, in two orders of the elements, with and without
/// <see cref="Caption.Numbered"/> on the captions, under four counter settings and four claims, with
/// the lists and tables laid out as their twins as well. The expected text of each caption is built
/// by <see cref="Expected"/> from the element list and the counter settings alone, with its own
/// numeral writers, and is compared with what the saved file holds: the text a reader extracts, the
/// caption's marked-content sequence (the number and the text are one P), the structure tree
/// (<c>Caption(P)</c>, and a <c>Div(Figure,Caption(P))</c> for an image) and the page the caption is on.
/// </summary>
public sealed class CaptionNumberingGridTests
{
    private enum Kind { Figure, Table, List }

    /// <summary>
    /// One element of the grid. <paramref name="Eligible"/> is the grid's own statement of whether the
    /// placement can take a number (it draws its caption, and is not an image in an artifact block);
    /// <paramref name="Drawn"/> whether the caption is on the page at all; <paramref name="Tagged"/>
    /// whether it is a <c>Caption</c> structure element.
    /// </summary>
    private sealed record El(
        string Id, Kind Kind, bool Eligible, bool Drawn, bool Tagged, Action<Document, TextStyle, Caption> Add);

    private static TableElement Tbl(string tag, int rows, TextStyle style, Caption caption, CaptionPlacement placement)
    {
        var table = new TableElement { DefaultCellStyle = style, Caption = caption, CaptionPlacement = placement };
        table.SetColumnWidths(200);
        for (var i = 1; i <= rows; i++)
            table.AddRow().AddCell(tag + "r" + i.ToString("00", CultureInfo.InvariantCulture));
        return table;
    }

    private static ListElement Lst(string tag, int items, TextStyle style, Caption caption)
    {
        var list = new ListElement(ListStyle.Unordered) { DefaultStyle = style, Caption = caption };
        for (var i = 1; i <= items; i++)
            list.Add(tag + "i" + i.ToString("00", CultureInfo.InvariantCulture));
        return list;
    }

    private static AnchoredBlock Block(bool artifact, LayoutImage image) =>
        new AnchoredBlock(150) { IsArtifact = artifact, Position = artifact ? AnchorPosition.BottomRight : AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page }.Add(image);

    private static readonly El[] Elements =
    [
        new("F1", Kind.Figure, true, true, true, (d, s, c) => d.Add(Image(10, 10, c, width: 50))),
        new("F2", Kind.Figure, true, true, true, (d, s, c) => d.Add(Block(false, Image(10, 10, c, width: 50)))),
        new("F3", Kind.Figure, false, true, false, (d, s, c) => d.Add(Block(true, Image(10, 10, c, width: 50)))),
        new("T1", Kind.Table, true, true, true, (d, s, c) => d.Add(Tbl("t1", 3, s, c, CaptionPlacement.Before))),
        new("T2", Kind.Table, true, true, true, (d, s, c) => d.Add(Tbl("t2", 3, s, c, CaptionPlacement.After))),
        new("T3", Kind.Table, true, true, true, (d, s, c) => d.Add(Tbl("t3", 30, s, c, CaptionPlacement.Before))),
        new("T4", Kind.Table, true, true, true, (d, s, c) => d.Add(Tbl("t4", 30, s, c, CaptionPlacement.After))),
        new("T5", Kind.Table, true, true, true, (d, s, c) => d.Add(new TableRenderer(Tbl("t5", 3, s, c, CaptionPlacement.Before)))),
        new("T6", Kind.Table, true, true, true, (d, s, c) => d.Add(new TableRenderer(Tbl("t6", 3, s, c, CaptionPlacement.After)))),
        new("T7", Kind.Table, false, false, false, (d, s, c) => d.Add(new TableRenderer(Tbl("t7", 6, s, c, CaptionPlacement.Before), 2))),
        new("T8", Kind.Table, true, true, true, (d, s, c) => d.Add(new TableRenderer(Tbl("t8", 6, s, c, CaptionPlacement.After), 2))),
        new("T9", Kind.Table, true, true, true, (d, s, c) =>
        {
            var table = Tbl("t9", 6, s, c, CaptionPlacement.Before);
            d.Add(new TableRenderer(table));
            d.Add(new TableRenderer(table, 3));
        }),
        new("L1", Kind.List, true, true, true, (d, s, c) => d.Add(Lst("l1", 3, s, c))),
        new("L2", Kind.List, true, true, true, (d, s, c) => d.Add(Lst("l2", 40, s, c))),
        new("L3", Kind.List, true, true, true, (d, s, c) => d.Add(new ListRenderer(Lst("l3", 3, s, c)))),
        new("L4", Kind.List, false, false, false, (d, s, c) => d.Add(new ListRenderer(Lst("l4", 6, s, c), 2))),
        new("L5", Kind.List, true, true, true, (d, s, c) =>
        {
            var list = Lst("l5", 6, s, c);
            d.Add(new ListRenderer(list));
            d.Add(new ListRenderer(list, 2));
        }),
        new("L6", Kind.List, true, true, true, (d, s, c) => d.Add(Lst("l6", 0, s, c))),
    ];

    /// <summary>The settings of the three counters of one cell, and the writer of its counts.</summary>
    private sealed record Setting(string Name, Func<CaptionNumbering> Make, Func<Kind, CounterModel?> Model);

    /// <summary>What the model needs of a counter: its text and its numeral writer, written out here.</summary>
    private sealed record CounterModel(string Label, string LabelSeparator, string Suffix, string TextSeparator, int Start, string Numeral);

    private static CaptionCounter Counter(CounterModel m) => new()
    {
        Label = m.Label,
        LabelSeparator = m.LabelSeparator,
        Suffix = m.Suffix,
        TextSeparator = m.TextSeparator,
        Start = m.Start,
        Format = m.Numeral switch
        {
            "upper-roman" => NumberingFormat.UpperRoman,
            "lower-roman" => NumberingFormat.LowerRoman,
            "upper-alpha" => NumberingFormat.UpperAlpha,
            "lower-alpha" => NumberingFormat.LowerAlpha,
            _ => NumberingFormat.Decimal,
        },
    };

    private static readonly CounterModel Fig = new("Figuur", " ", ":", " ", 1, "decimal");
    private static readonly CounterModel Tab = new("Tabel", " ", ":", " ", 1, "decimal");
    private static readonly CounterModel Lis = new("Lijst", " ", ":", " ", 1, "decimal");
    private static readonly CounterModel Shared = new("No.", " ", ".", " ", 1, "decimal");

    private static readonly Setting[] Settings =
    [
        new("plain", () => new CaptionNumbering { Figures = Counter(Fig), Tables = Counter(Tab), Lists = Counter(Lis) },
            k => k switch { Kind.Figure => Fig, Kind.Table => Tab, _ => Lis }),

        // The five formats over the three kinds, other labels and separators, and two starts.
        new("formats", () => new CaptionNumbering
        {
            Figures = Counter(new CounterModel("Fig", "", ".", " - ", 3, "upper-roman")),
            Tables = Counter(new CounterModel("Tab", "_", ")", ": ", 1, "lower-alpha")),
            Lists = Counter(new CounterModel("L", "-", "", " ", 25, "upper-alpha")),
        },
            k => k switch
            {
                Kind.Figure => new CounterModel("Fig", "", ".", " - ", 3, "upper-roman"),
                Kind.Table => new CounterModel("Tab", "_", ")", ": ", 1, "lower-alpha"),
                _ => new CounterModel("L", "-", "", " ", 25, "upper-alpha"),
            }),

        // One instance for two kinds: each kind counts from the start on its own. Lists are not numbered.
        new("shared", () =>
        {
            var one = Counter(Shared);
            return new CaptionNumbering { Figures = one, Tables = one };
        },
            k => k == Kind.List ? null : Shared),

        // No label: the separator after it is not written. Tables are not numbered; lists use lower Roman.
        new("empty-label", () => new CaptionNumbering
        {
            Figures = Counter(new CounterModel("", "###", ".", " ", 1, "decimal")),
            Lists = Counter(new CounterModel("", "###", ".", " ", 4, "lower-roman")),
        },
            k => k switch
            {
                Kind.Figure => new CounterModel("", "###", ".", " ", 1, "decimal"),
                Kind.List => new CounterModel("", "###", ".", " ", 4, "lower-roman"),
                _ => null,
            }),
    ];

    private static string Numeral(int value, string format)
    {
        switch (format)
        {
            case "upper-roman":
            case "lower-roman":
                var roman = new StringBuilder();
                foreach (var (n, s) in new (int, string)[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
                    while (value >= n) { roman.Append(s); value -= n; }
                return format == "upper-roman" ? roman.ToString() : roman.ToString().ToLowerInvariant();
            case "upper-alpha":
            case "lower-alpha":
                var letters = new StringBuilder();
                while (value > 0)
                {
                    value--;
                    letters.Insert(0, (char)((format == "upper-alpha" ? 'A' : 'a') + value % 26));
                    value /= 26;
                }

                return letters.ToString();
            default:
                return value.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// The text of each caption as the document should show it, by element id: the caller's text with
    /// the number in front when the element takes one. Written from the settings and the order of the
    /// elements, never from the library.
    /// </summary>
    private static Dictionary<string, (string Text, bool Numbered)> Expected(
        IReadOnlyList<El> order, Func<int, bool> numbered, Setting setting, Func<El, string> text)
    {
        var counts = new Dictionary<Kind, int>();
        var result = new Dictionary<string, (string, bool)>();
        for (var i = 0; i < order.Count; i++)
        {
            var el = order[i];
            var model = setting.Model(el.Kind);
            if (!el.Eligible || !numbered(i) || model is null)
            {
                result[el.Id] = (text(el), false);
                continue;
            }

            counts[el.Kind] = counts.TryGetValue(el.Kind, out var c) ? c + 1 : model.Start;
            var prefix = (model.Label.Length > 0 ? model.Label + model.LabelSeparator : "")
                + Numeral(counts[el.Kind], model.Numeral) + model.Suffix + model.TextSeparator;
            result[el.Id] = (prefix + text(el), true);
        }

        return result;
    }

    // A caption that wraps in the 200 pt a table gives it, so that the number and the text share a line break.
    private static string TextOf(El el) =>
        "cap-" + el.Id + (el.Id == "T4" ? " words that fill the line and then go over to the next one again" : "");

    private sealed class Wrapper(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static readonly PdfConformance[] Claims = [PdfConformance.None, PdfConformance.PdfA2a, PdfConformance.PdfA2u, PdfConformance.PdfUA1];

    public static TheoryData<string> Cells()
    {
        var data = new TheoryData<string>();
        foreach (var setting in Settings)
            foreach (var claim in Claims)
                foreach (var reverse in new[] { false, true })
                    foreach (var pattern in new[] { "all", "alternate" })
                        foreach (var twin in new[] { false, true })
                        {
                            if (twin && claim is not (PdfConformance.None or PdfConformance.PdfA2a)) continue;
                            data.Add($"{setting.Name}|{claim}|{(reverse ? "reverse" : "forward")}|{pattern}|{(twin ? "twin" : "own")}");
                        }

        return data;
    }

    private static string Collapse(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    private static int CountWhole(string all, string needle)
    {
        var count = 0;
        for (var at = all.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = all.IndexOf(needle, at + 1, StringComparison.Ordinal))
            if (at == 0 || all[at - 1] == ' ') count++;
        return count;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void EveryCountedCaptionShowsItsNumberInTheOneParagraphOfItsCaption(string cell)
    {
        var parts = cell.Split('|');
        var setting = Settings.Single(s => s.Name == parts[0]);
        var claim = Enum.Parse<PdfConformance>(parts[1]);
        var order = parts[2] == "reverse" ? Elements.Reverse().ToArray() : Elements;
        Func<int, bool> numbered = parts[3] == "all" ? _ => true : i => i % 3 != 1;
        var twin = parts[4] == "twin";

        using var doc = Doc(height: 300, tagged: claim is PdfConformance.None or PdfConformance.PdfA2a or PdfConformance.PdfUA1);
        doc.Timestamp = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Conformance = claim;
        var style = claim == PdfConformance.None
            ? Courier10
            : new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        doc.CaptionNumbering = setting.Make();

        var expected = Expected(order, numbered, setting, TextOf);
        for (var i = 0; i < order.Length; i++)
        {
            var el = order[i];
            order[i].Add(doc, style, new Caption(TextOf(el), style) { Numbered = numbered(i) });
        }

        // A renderer of the caller's anywhere in the document makes every list and table lay out as its twin.
        if (twin) doc.Add(new Wrapper(new ParagraphRenderer(new Paragraph("end", style))));

        var pdf = PreformattedSupport.Save(doc);
        var contents = PageContents(pdf);
        var lines = contents.Select(c => Tjs(c).Select(Decode).ToList()).ToList();

        // The number is in the line the caption is drawn on, once, in front of the caller's text, and a
        // caption that takes none is the caller's text alone. An element whose placement draws no caption
        // shows none. Each caption is one line in front of its text, which is how a number can only be
        // told from a neighbour's here: the line starts with the number the model gives it.
        var numberedCount = 0;
        foreach (var el in order)
        {
            var (text, isNumbered) = expected[el.Id];
            var marker = "cap-" + el.Id;
            var shown = lines.SelectMany(p => p).Where(l => l.Contains(marker, StringComparison.Ordinal)).ToList();
            Assert.True(shown.Count == (el.Drawn ? 1 : 0), $"{cell}: {el.Id} is shown {shown.Count} times");
            if (shown.Count == 1)
            {
                var through = text[..(text.IndexOf(marker, StringComparison.Ordinal) + marker.Length)];
                Assert.True(shown[0].StartsWith(through, StringComparison.Ordinal), $"{cell}: {el.Id} reads '{shown[0]}', expected it to start '{through}'");
                if (el.Id != "T4") Assert.Equal(text, shown[0]);
            }

            if (isNumbered) numberedCount++;
        }

        // A separator after an empty label is not written.
        Assert.DoesNotContain(lines.SelectMany(p => p), l => l.Contains("###", StringComparison.Ordinal));

        // The page: a caption placed before a table or a list that splits is on the page of its first
        // part, one placed after is on the page of its last.
        PageOf(lines, "cap-T3", "t3r01");
        PageOf(lines, "cap-T4", "t4r30");
        PageOf(lines, "cap-L2", "l2i01");

        // The number and the text are one marked-content sequence, the content of the one P.
        if (doc.Tagged)
        {
            var sequences = contents
                .SelectMany(c => Regex.Matches(c, @"/P <</MCID \d+>> BDC(?<b>.*?)EMC", RegexOptions.Singleline)
                    .Select(m => string.Concat(Tjs(m.Groups["b"].Value).Select(Decode))))
                .ToList();
            foreach (var el in order.Where(e => e.Tagged && e.Id != "T4"))
                Assert.True(
                    sequences.Count(s => s == expected[el.Id].Text) == 1,
                    $"{cell}: no single P holds '{expected[el.Id].Text}': {string.Join(" | ", sequences.Where(s => s.Contains("cap-" + el.Id, StringComparison.Ordinal)))}");
        }

        // The tree: one Caption(P) for each caption the document tags, nothing else under a Caption, and
        // an image's Caption beside its Figure in one Div.
        if (doc.Tagged)
        {
            var tree = Tree(pdf);
            var tagged = order.Count(e => e.Tagged);
            Assert.Equal(tagged, Regex.Matches(tree, @"Caption\(P\)").Count);
            Assert.Equal(tagged, Regex.Matches(tree, @"Caption").Count);
            Assert.Equal(order.Count(e => e.Tagged && e.Kind == Kind.Figure), Regex.Matches(tree, @"Div\(Figure,Caption\(P\)\)").Count);
            Assert.DoesNotContain("Lbl(Caption", tree, StringComparison.Ordinal);
            Assert.DoesNotMatch(@"Document\((?:[^()]*,)?Caption", tree);
        }

        Assert.True(numberedCount > 0);
    }

    // The number is part of what the caption measures: a caption that fits one line without it and
    // wraps to two with it pushes what follows down by one line (12 pt in Courier at 10 pt), whatever
    // the kind and the position, and in a document laid out with every list and table as its twin.
    [Theory]
    [InlineData("image", "after", false)]
    [InlineData("table", "before", false)]
    [InlineData("table", "after", false)]
    [InlineData("list", "before", false)]
    [InlineData("image", "after", true)]
    [InlineData("table", "before", true)]
    [InlineData("table", "after", true)]
    [InlineData("list", "before", true)]
    public void TheNumberIsPartOfTheHeightTheCaptionReserves(string kind, string position, bool twin)
    {
        double Next(bool numbered)
        {
            using var doc = Doc(height: 300);
            doc.CaptionNumbering = numbered
                ? new CaptionNumbering
                {
                    Figures = new CaptionCounter { Label = "N", Suffix = ":" },
                    Tables = new CaptionCounter { Label = "N", Suffix = ":" },
                    Lists = new CaptionCounter { Label = "N", Suffix = ":" },
                }
                : null;

            // One word that fills a line but for a few characters: a line holds 33 characters in the 200 pt
            // a table gives and 43 in the 260 pt of the page, and the number "N 1: " takes 5 more, so the
            // word moves to a second line.
            var caption = new Caption(new string('x', kind == "table" ? 30 : 40), Courier10);
            string marker;
            switch (kind)
            {
                case "image":
                    doc.Add(Image(10, 10, caption, width: 60));
                    doc.Add(new Paragraph("next", Courier10));
                    marker = "next";
                    break;
                case "table":
                    doc.Add(Table(2, caption, position == "before" ? CaptionPlacement.Before : CaptionPlacement.After));
                    doc.Add(new Paragraph("next", Courier10));
                    marker = position == "before" ? "R01" : "next";
                    break;
                default:
                    doc.Add(List(2, caption));
                    marker = "I01";
                    break;
            }

            if (twin) doc.Add(new Wrapper(new ParagraphRenderer(new Paragraph("end", Courier10))));
            var content = string.Concat(PageContents(PreformattedSupport.Save(doc)));
            var at = Regex.Match(content, @"1 0 0 1 \S+ (?<y>\S+) Tm\n\(" + marker + @"\) Tj");
            Assert.True(at.Success, $"{kind} {position}: '{marker}' not found in: {content}");
            return double.Parse(at.Groups["y"].Value, CultureInfo.InvariantCulture);
        }

        Assert.Equal(12.0, Next(false) - Next(true), 6);
    }

    // The chapter prefix (ChapterLevel). Tokens: F figure, T table, L list; H0 to H5 a numbered heading of
    // that level, U0 to U5 one with Numbered = false. The expected number of each caption is written by
    // ChapterModel from the tokens and the settings alone, in plain arithmetic, never from the library.
    private sealed record ChapterCase(string Name, string Tokens, string[] Formats, int HeadingStart);

    private static readonly ChapterCase[] ChapterCases =
    [
        // The worked example: F0, H0 "A", F1, H1 "a", F2, H0 "B", F3, F4, H1 "b", F5.
        new("worked", "F H0 F H1 F H0 F F H1 F", ["decimal"], 1),

        // The three kinds count and restart on their own.
        new("mixed", "T F H0 L T H1 F L H0 T L F L", ["decimal"], 1),

        // An unnumbered heading restarts nothing and changes no chapter part.
        new("unnumbered", "F H0 F U0 F U1 F H0 F H1 F U0 F", ["decimal"], 1),

        // Roman and alphabetic heading formats; a level no heading reached prints the literal 0.
        new("roman-alpha", "H0 H0 F H1 F H1 H0 F H1 F", ["upper-roman", "lower-alpha"], 1),

        // Level-skipping: a level-2 heading under a level-0 one has the number 1.0.1.
        new("skip", "H0 H2 F H2 F H1 F H0 F H0 H3 F", ["decimal"], 1),

        // HeadingNumbering.Start = 5: a level no heading reached stays 0, a reached one starts at 5.
        new("start-5", "F H0 F H1 F H1 H0 F", ["decimal"], 5),
    ];

    private static readonly CounterModel[] ChapterCounters =
    [
        new("Figuur", " ", ":", " ", 1, "decimal"),
        new("Tabel", " ", ":", " ", 3, "decimal"),
        new("Lijst", " ", ":", " ", 1, "lower-alpha"),
    ];

    private static NumberingFormat FormatNamed(string name) => name switch
    {
        "upper-roman" => NumberingFormat.UpperRoman,
        "lower-roman" => NumberingFormat.LowerRoman,
        "upper-alpha" => NumberingFormat.UpperAlpha,
        "lower-alpha" => NumberingFormat.LowerAlpha,
        _ => NumberingFormat.Decimal,
    };

    // One level for all three kinds ("1"), or one per kind as figures/tables/lists ("0/2/null"); "null" is
    // no chapter part.
    private static int?[] Levels(string spec)
    {
        int? One(string s) => s == "null" ? null : int.Parse(s, CultureInfo.InvariantCulture);
        var each = spec.Split('/').Select(One).ToArray();
        return each.Length == 3 ? each : [each[0], each[0], each[0]];
    }

    private static List<(int Token, string Text)> ChapterModel(ChapterCase c, int?[] levels, string headingSeparator, string chapterSeparator)
    {
        var tokens = c.Tokens.Split(' ');
        var parts = new int[6];
        var counts = new int[3];
        var result = new List<(int, string)>();
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token[0] is 'H' or 'U')
            {
                if (token[0] == 'U') continue;
                var at = token[1] - '0';
                parts[at] = parts[at] == 0 ? c.HeadingStart : parts[at] + 1;
                for (var k = at + 1; k < parts.Length; k++) parts[k] = 0;
                for (var k = 0; k < counts.Length; k++)
                    if (levels[k] is { } restart && restart >= at) counts[k] = 0;
                continue;
            }

            var kind = token == "F" ? 0 : token == "T" ? 1 : 2;
            var model = ChapterCounters[kind];
            counts[kind] = counts[kind] == 0 ? model.Start : counts[kind] + 1;
            var chapter = levels[kind] is { } through
                ? string.Join(headingSeparator, Enumerable.Range(0, through + 1).Select(k => parts[k] == 0 ? "0" : Numeral(parts[k], c.Formats[Math.Min(k, c.Formats.Length - 1)]))) + chapterSeparator
                : "";
            result.Add((i, model.Label + model.LabelSeparator + chapter + Numeral(counts[kind], model.Numeral) + model.Suffix + model.TextSeparator + "cap-c" + i.ToString(CultureInfo.InvariantCulture)));
        }

        return result;
    }

    // Saves the document of a case and returns the text of each caption by token index, with the page
    // contents the tagged-content check reads.
    private static (byte[] Pdf, Dictionary<int, string> Captions, List<string> Contents, bool Tagged) SaveChapter(
        ChapterCase c, int?[] levels, string headingSeparator, string chapterSeparator, PdfConformance claim)
    {
        using var doc = Doc(height: 300, tagged: claim is PdfConformance.None or PdfConformance.PdfA2a);
        doc.Timestamp = new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);
        doc.DocumentId = new byte[16];
        doc.Conformance = claim;
        var style = claim == PdfConformance.None
            ? Courier10
            : new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        doc.HeadingNumbering = new HeadingNumbering
        {
            Formats = [.. c.Formats.Select(FormatNamed)],
            Start = c.HeadingStart,
            Separator = headingSeparator,
        };
        CaptionCounter Make(CounterModel m, int? level) => new()
        {
            Label = m.Label,
            LabelSeparator = m.LabelSeparator,
            Suffix = m.Suffix,
            TextSeparator = m.TextSeparator,
            Start = m.Start,
            Format = FormatNamed(m.Numeral),
            ChapterLevel = level,
            ChapterSeparator = chapterSeparator,
        };
        doc.CaptionNumbering = new CaptionNumbering
        {
            Figures = Make(ChapterCounters[0], levels[0]),
            Tables = Make(ChapterCounters[1], levels[1]),
            Lists = Make(ChapterCounters[2], levels[2]),
        };

        var tokens = c.Tokens.Split(' ');
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var caption = new Caption("cap-c" + i.ToString(CultureInfo.InvariantCulture), style);
            switch (token[0])
            {
                case 'F': doc.Add(Image(10, 10, caption, width: 50)); break;
                case 'T': doc.Add(Tbl("t" + i, 2, style, caption, CaptionPlacement.Before)); break;
                case 'L': doc.Add(Lst("l" + i, 2, style, caption)); break;
                default:
                    doc.Add(new Heading("hd-c" + i.ToString(CultureInfo.InvariantCulture), style) { Level = token[1] - '0', Numbered = token[0] == 'H' });
                    break;
            }
        }

        var pdf = PreformattedSupport.Save(doc);
        var contents = PageContents(pdf);
        var shown = contents.SelectMany(p => Tjs(p).Select(Decode)).ToList();
        var captions = new Dictionary<int, string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i][0] is 'H' or 'U') continue;
            var marker = "cap-c" + i.ToString(CultureInfo.InvariantCulture);
            var lines = shown.Where(l => l.EndsWith(marker, StringComparison.Ordinal)).ToList();
            Assert.True(lines.Count == 1, $"{marker} is shown {lines.Count} times");
            captions[i] = lines[0];
        }

        return (pdf, captions, contents, doc.Tagged);
    }

    public static TheoryData<string> ChapterCells()
    {
        var data = new TheoryData<string>();
        foreach (var c in ChapterCases)
            foreach (var level in new[] { "null", "0", "1", "2", "5", "0/2/null", "null/0/1", "2/null/0" })
                foreach (var separators in new[] { ".|.", "/|-" })
                    foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2a })
                        data.Add($"{c.Name}|{level}|{separators}|{claim}");
        return data;
    }

    [Theory]
    [MemberData(nameof(ChapterCells))]
    public void ACaptionWithAChapterLevelShowsTheNumberOfTheChapterItIsIn(string cell)
    {
        var parts = cell.Split('|');
        var c = ChapterCases.Single(x => x.Name == parts[0]);
        var levels = Levels(parts[1]);
        var (headingSeparator, chapterSeparator) = (parts[2], parts[3]);
        var claim = Enum.Parse<PdfConformance>(parts[4]);

        var (_, captions, contents, tagged) = SaveChapter(c, levels, headingSeparator, chapterSeparator, claim);
        var expected = ChapterModel(c, levels, headingSeparator, chapterSeparator);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, captions.Count);
        foreach (var (token, text) in expected)
            Assert.True(captions[token] == text, $"{cell}: caption {token} reads '{captions[token]}', expected '{text}'");

        // The chapter part, the count and the text are one marked-content sequence, the content of the one P.
        if (tagged)
        {
            var sequences = contents
                .SelectMany(p => Regex.Matches(p, @"/P <</MCID \d+>> BDC(?<b>.*?)EMC", RegexOptions.Singleline)
                    .Select(m => string.Concat(Tjs(m.Groups["b"].Value).Select(Decode))))
                .ToList();
            foreach (var (_, text) in expected)
                Assert.True(sequences.Count(s => s == text) == 1, $"{cell}: no single P holds '{text}'");
        }
    }

    // The worked example of the chapter rule, from the numbers the saved file holds. The rows are written
    // out here from the rule: a level no numbered heading has reached is 0, and a heading of a level
    // above the chapter level restarts nothing.
    [Theory]
    [InlineData("null", "1 2 3 4 5 6")]
    [InlineData("0", "0.1 1.1 1.2 2.1 2.2 2.3")]
    [InlineData("1", "0.0.1 1.0.1 1.1.1 2.0.1 2.0.2 2.1.1")]
    public void TheWorkedExampleReadsAsTheRuleSaysFromTheSavedFile(string level, string row)
    {
        var (_, captions, _, _) = SaveChapter(
            ChapterCases[0], Levels(level), ".", ".", PdfConformance.None);
        var figures = new[] { 0, 2, 4, 6, 7, 9 };
        var numbers = row.Split(' ');
        for (var i = 0; i < figures.Length; i++)
            Assert.Equal($"Figuur {numbers[i]}: cap-c{figures[i]}", captions[figures[i]]);
    }

    private static void PageOf(List<List<string>> lines, string caption, string row)
    {
        var captionPage = lines.FindIndex(p => p.Any(l => l.Contains(caption, StringComparison.Ordinal)));
        var rowPage = lines.FindIndex(p => p.Any(l => l.Contains(row, StringComparison.Ordinal)));
        Assert.True(captionPage >= 0 && rowPage >= 0, $"{caption} on page {captionPage}, {row} on page {rowPage}");
        Assert.Equal(rowPage, captionPage);
    }

    // The glyph ids DejaVu Sans gives the characters the grid draws, read back through a font loaded the
    // same way, so a Tj of an embedded font can be read as text.
    private static readonly Lazy<Dictionary<string, char>> Glyphs = new(() =>
    {
        var map = new Dictionary<string, char>(StringComparer.Ordinal);
        foreach (var c in Enumerable.Range(32, 95).Select(i => (char)i).Append('•'))
            map[Gid(DejaVuPath, c).ToString("X4", CultureInfo.InvariantCulture)] = c;
        return map;
    });

    // The operand of every Tj of a content stream, in the order drawn.
    internal static List<string> Tjs(string content) =>
        [.. Regex.Matches(content, @"^(?<o>\((?:\\.|[^\\)])*\)|<[0-9A-F]*>) Tj$", RegexOptions.Multiline).Select(m => m.Groups["o"].Value)];

    // The text of one Tj operand: a literal string for a standard font, a hex string for an embedded one.
    internal static string Decode(string operand) => Decode(operand, false);

    internal static string Decode(string operand, bool loose)
    {
        if (operand[0] == '(') return Regex.Replace(operand[1..^1], @"\\(.)", "$1");
        var text = new StringBuilder();
        for (var i = 1; i + 4 <= operand.Length - 1; i += 4)
        {
            var glyph = operand.Substring(i, 4);

            // A glyph outside the map (a list marker of a deeper level, say) reads as '?' when loose.
            text.Append(loose && !Glyphs.Value.ContainsKey(glyph) ? '?' : Glyphs.Value[glyph]);
        }

        return text.ToString();
    }
}
