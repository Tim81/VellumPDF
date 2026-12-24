// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.LinkSupport;

namespace VellumPdf.Layout.Tests;

/// <summary><see cref="Document.KeepSpacesInTheirRun"/> (#1039).</summary>
public sealed class RunSpacesTests
{
    private static TextStyle Courier(string? uri = null) =>
        new() { Font = Standard14.Courier, FontSize = 9, LinkUri = uri };

    private static TextStyle Times(string? uri = null) =>
        new() { Font = Standard14.TimesRoman, FontSize = 10, LinkUri = uri };

    private static TextStyle Helvetica() => new() { Font = Standard14.Helvetica, FontSize = 12 };

    // Each fragment as the letter of its style and its text, lines separated by '/'.
    private static string Wrap(TextRun[] runs, TextStyle[] styles, bool on, double width = 1000,
        IReadOnlyList<TabStop>? stops = null)
    {
        var (lines, _) = ParagraphRenderer.WordWrapWith(
            runs, width, out _, stops, atPlaces: false, ownRunSpaces: on);
        return string.Join("/", lines.Select(line => string.Concat(line.Select(f =>
            $"[{(char)('A' + Array.FindIndex(styles, s => ReferenceEquals(s, f.Style)))}:{f.Text}]"))));
    }

    // The runs are "text|style letter"; A, B and C are three styles.
    [Theory]
    [InlineData("a b|A", "[A:a b]", "[A:a b]")]
    [InlineData("a |A;b|B", "[A:a ][B:b]", "[A:a ][B:b]")]
    [InlineData("a|A; b|B", "[A:a ][B:b]", "[A:a][B: b]")]
    [InlineData("a |A; b|B", "[A:a ][B:b]", "[A:a ][B:b]")]
    [InlineData("a|A; |B;b|C", "[A:a ][C:b]", "[A:a][B: ][C:b]")]
    [InlineData("a |A; |B;b|C", "[A:a ][C:b]", "[A:a ][C:b]")]
    [InlineData("a|A;|B; b|C", "[A:a ][C:b]", "[A:a][C: b]")]
    [InlineData("a|A;b|B", "[A:a][B:b]", "[A:a][B:b]")]
    [InlineData("a   |A;b|B", "[A:a ][B:b]", "[A:a ][B:b]")]
    [InlineData("a|A;\n b|B", "[A:a]/[B:b]", "[A:a]/[B:b]")]
    [InlineData("a|A; b|A", "[A:a b]", "[A:a b]")]
    [InlineData("a|A; |A;b|B", "[A:a ][B:b]", "[A:a ][B:b]")]
    [InlineData("a|A;\t|B;b|C", "[A:a ][C:b]", "[A:a][B: ][C:b]")]
    [InlineData("a |A;x|B; y|C", "[A:a ][B:x ][C:y]", "[A:a ][B:x][C: y]")]
    public void TheSpaceStandsInTheRunThatHoldsIt(string spec, string off, string on)
    {
        TextStyle[] styles = [Courier(), Times(), Helvetica()];
        TextRun[] runs = [.. spec.Split(';').Select(part => part.Split('|'))
            .Select(p => new TextRun(p[0], styles[p[1][0] - 'A']))];

        Assert.Equal(off, Wrap(runs, styles, on: false));
        Assert.Equal(on, Wrap(runs, styles, on: true));
    }

    [Fact]
    public void ARunOfSpacesWithNoStyleGivesTheSpaceToTheTextBefore()
    {
        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [new("a", styles[0]), new(" ", null!), new(" b", styles[1])];

        Assert.Equal("[A:a ][B:b]", Wrap(runs, styles, on: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSpaceHasTheWidthOfItsStyle(bool on)
    {
        TextStyle courier = Courier(), times = Times();
        TextRun[] runs = [new("help", courier), new(" to", times)];
        var (lines, _) = ParagraphRenderer.WordWrapWith(
            runs, 1000, out _, null, atPlaces: false, ownRunSpaces: on);

        var space = (on ? times : courier).MeasureString(" ");
        Assert.Equal(
            courier.MeasureString("help") + space + times.MeasureString("to"),
            Assert.Single(lines).Sum(f => f.Width),
            precision: 9);
    }

    [Fact]
    public void TheWidthOfTheSpaceDecidesWhereTheLineBreaks()
    {
        TextStyle courier = Courier(), times = Times();
        TextStyle[] styles = [courier, times];
        TextRun[] runs = [new("help", courier), new(" to", times)];
        var width = courier.MeasureString("help") + times.MeasureString(" to") + 0.1;

        Assert.Equal("[A:help]/[B:to]", Wrap(runs, styles, on: false, width));
        Assert.Equal("[A:help][B: to]", Wrap(runs, styles, on: true, width));
    }

    // A space on a justified line is a space wherever its fragment starts.
    [Fact]
    public void AJustifiedLineStillReachesTheRightEdge()
    {
        TextStyle courier = Courier(), times = Times();
        using var doc = ShortPage();
        doc.KeepSpacesInTheirRun = true;
        doc.Add(new Paragraph([new("help", courier), new(" to see the list of the commands that are", times),
            new(" here and", courier), new(" there in this manual of the sample for all of them", times)])
        {
            Alignment = HorizontalAlignment.Justify,
        });

        var content = Content(Save(doc));
        var placements = ContentStreamReadback.TextPlacements(content);
        var last = placements.Last(p => p.Y == placements[0].Y && p.Text.Length > 0);
        // The first word spacing in the stream is the first line's.
        var spacing = double.Parse(
            Regex.Match(content, @"(?<v>[\d.]+) Tw").Groups["v"].Value, CultureInfo.InvariantCulture);
        Assert.Equal(
            290, last.X + times.MeasureString(last.Text) + last.Text.Count(c => c == ' ') * spacing, precision: 2);
    }

    public static TheoryData<double> Sizes() => [6, 9, 10, 12.5, 24];

    // One space between two words, where a cell and a paragraph read the same text.
    [Theory]
    [MemberData(nameof(Sizes))]
    public void AParagraphBreaksAsATableCellOfTheSameRuns(double size)
    {
        using var doc = new Document();
        var embedded = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        TextStyle courier = new() { Font = Standard14.Courier, FontSize = size };
        TextStyle times = new() { Font = Standard14.TimesRoman, FontSize = size * 1.1 };
        TextStyle sans = new() { FontRef = embedded, FontSize = size * 0.9 };
        TextRun[] runs =
        [
            new("help", courier), new(" to see the", times), new(" list of ", sans), new("all", courier), new(" ", times),
            new("commands", sans), new(" that ", times), new("are", sans), new("here", courier),
            new(" for you", times),
        ];

        for (var width = 4 * size; width < 30 * size; width += size / 7)
        {
            // Without a tab stop and with one: the two wraps of a paragraph.
            foreach (var stops in new IReadOnlyList<TabStop>?[] { null, [new TabStop(1000)] })
            {
                var (lines, _) = ParagraphRenderer.WordWrapWith(
                    runs, width, out _, stops, atPlaces: false, ownRunSpaces: true);

                // A cell keeps a space run at the end of a line, and a paragraph does not.
                Assert.Equal(
                    new CellRunText(runs).Lines(width, honourBreaks: true).Select(l => l.TrimEnd()),
                    lines.Select(line => string.Concat(line.Select(f => f.Text)).TrimEnd()));
            }
        }
    }

    // A space written before a tab is the space the draw writes there; else it is the tab's.
    [Theory]
    [InlineData("a|A;\tb|B", "[A:a][B: ][B:b]")]
    [InlineData("a |A;\tb|B", "[A:a ][B:b]")]
    [InlineData("a|A; \tb|B", "[A:a][B: ][B:b]")]
    public void TheSpaceBeforeATabStandsInItsRun(string spec, string on)
    {
        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [.. spec.Split(';').Select(part => part.Split('|'))
            .Select(p => new TextRun(p[0], styles[p[1][0] - 'A']))];

        Assert.Equal(on, Wrap(runs, styles, on: true, width: 300, stops: [new TabStop(100)]));
    }

    [Fact]
    public void ATabWithNoStopToItsRightAdvancesByTheSpaceOfItsRun()
    {
        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [new("abcdefgh", styles[0]), new("\tb", styles[1])];

        Assert.Equal(
            "[A:abcdefgh][B: b]", Wrap(runs, styles, on: true, width: 300, stops: [new TabStop(10)]));
    }

    private static List<Link> LinksOf(bool on, PdfConformance claim, params TextRun[] runs)
    {
        var doc = ShortPage();
        using (doc)
        {
            doc.Conformance = claim;
            if (claim == PdfConformance.PdfUA1)
            {
                doc.Info.Title = "Links";
                doc.Language = "en-US";
                doc.Tagged = true;
            }

            doc.KeepSpacesInTheirRun = on;
            doc.Add(new Paragraph(runs));
            return Links(Save(doc));
        }
    }

    [Fact]
    public void ALinkStartsAtTheSpaceWrittenInItsRun()
    {
        TextStyle plain = Times(), linked = Times("https://example.org/");

        var off = Assert.Single(LinksOf(false, PdfConformance.None, new("see", plain), new(" this", linked)));
        var on = Assert.Single(LinksOf(true, PdfConformance.None, new("see", plain), new(" this", linked)));

        Assert.Equal(plain.MeasureString(" "), off.X0 - on.X0, precision: 3);
        Assert.Equal(off.X1, on.X1, precision: 3);
    }

    [Fact]
    public void SpacesAloneMakeNoLink()
    {
        TextStyle plain = Times(), linked = Courier("https://example.org/");

        Assert.Empty(LinksOf(true, PdfConformance.None, new("a", plain), new(" ", linked), new("b", plain)));
    }

    // The space at the end of a line stays with the text before it, so a link that starts the next
    // line holds its word alone.
    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALinkThatStartsALineDoesNotHoldTheSpaceAtTheBreak(PdfConformance claim)
    {
        var doc = ShortPage();
        using (doc)
        {
            var embedded = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
            TextStyle plain = new() { FontRef = embedded, FontSize = 12 };
            TextStyle linked = new() { FontRef = embedded, FontSize = 12, LinkUri = "https://example.org/" };
            doc.Conformance = claim;
            doc.Info.Title = "Links";
            doc.Language = "en-US";
            doc.Tagged = true;
            doc.KeepSpacesInTheirRun = true;
            var first = string.Join(' ', Enumerable.Repeat("word", 7));
            doc.Add(new Paragraph([new(first, plain), new(" elsewhere", linked)]));

            var link = Assert.Single(Links(Save(doc)));

            Assert.Equal(10, link.X0, precision: 3);
            Assert.Equal(10 + linked.MeasureString("elsewhere"), link.X1, precision: 3);
        }
    }

    [Fact]
    public void AReplacedRunKeepsTheSpaceOutsideItsReplacement()
    {
        TextStyle courier = Courier(), times = Times();
        var (lines, _) = ParagraphRenderer.WordWrapWith(
            [new("a", courier), new(" x", times) { ActualText = "y" }], 1000, out _, null,
            atPlaces: false, ownRunSpaces: true);

        var fragments = Assert.Single(lines);
        Assert.Equal(["a", " ", "x"], fragments.Select(f => f.Text));
        Assert.Same(times, fragments[1].Style);
        Assert.NotSame(times, fragments[2].Style);
    }

    private static TextRun[] TwoRuns() => [new("help", Courier()), new(" to", Times())];

    public static TheoryData<string> Elements() =>
        ["paragraph", "heading", "list item", "note block", "table caption"];

    [Theory]
    [MemberData(nameof(Elements))]
    public void EveryElementMadeOfRunsFollowsTheSetting(string element)
    {
        foreach (var on in new[] { false, true })
        {
            using var doc = new Document { KeepSpacesInTheirRun = on };
            switch (element)
            {
                case "paragraph": doc.Add(new Paragraph(TwoRuns())); break;
                case "heading": doc.Add(new Heading(TwoRuns())); break;
                case "list item": doc.Add(new ListElement().Add(new ListItem(TwoRuns()))); break;
                case "note block": doc.Add(new NoteBlock().Add(new Paragraph(TwoRuns()))); break;
                default:
                    var table = new TableElement { Caption = new Caption(TwoRuns()) };
                    table.Add(new Row().AddCell("cell"));
                    doc.Add(table);
                    break;
            }

            var shown = Shown(Save(doc));

            Assert.Contains(on ? " to" : "to", shown);
            Assert.Contains(on ? "help" : "help ", shown);
        }
    }

    // One style for both runs: there is one place for the space, with the setting or without it.
    [Fact]
    public void RunsOfOneStyleSaveTheSameBytes()
    {
        var style = Times();
        static byte[] SaveWith(bool on, TextStyle style)
        {
            using var doc = FontReportSupport.NewDocument(PdfConformance.None);
            doc.KeepSpacesInTheirRun = on;
            doc.Add(new Paragraph([new("help", style), new(" to see", style), new(" the list", style)]));
            return Save(doc);
        }

        Assert.Equal(SaveWith(false, style), SaveWith(true, style));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ARendererLaidOutUnderOneValueRefusesTheOther(bool first, bool second)
    {
        var renderer = new ParagraphRenderer(new Paragraph(TwoRuns()));
        var area = new LayoutBox(0, 0, 200, 200);
        renderer.Layout(new LayoutContext(area) { KeepSpacesInTheirRun = first });

        var ex = Assert.Throws<InvalidOperationException>(
            () => renderer.Layout(new LayoutContext(area) { KeepSpacesInTheirRun = second }));

        Assert.Equal(
            "A paragraph renderer, or a piece it was split into, was first laid out with LayoutContext.KeepSpacesInTheirRun " +
            $"set to {(first ? "true" : "false")} and is now laid out with it set to {(second ? "true" : "false")}. Its lines " +
            "and the start lines of its pieces belong to the first value. Lay a new renderer out for the other value.",
            ex.Message);
    }

    // An index line holds each space in the run of the word before it.
    [Fact]
    public void IndexLinesAreTheSameEitherWay()
    {
        static byte[] SaveWith(bool on)
        {
            using var doc = FontReportSupport.NewDocument(PdfConformance.None);
            doc.KeepSpacesInTheirRun = on;
            doc.Add(new Paragraph([new("see the term", Times()) { Anchor = "one" }]));
            doc.Add(new PageBreak());
            doc.Add(new Paragraph([new("and again here", Times()) { Anchor = "two" }]));
            doc.Add(new IndexElement { EntryStyle = Courier() }.Add("a term of words", "one", "two"));
            return Save(doc);
        }

        Assert.Equal(SaveWith(false), SaveWith(true));
    }

    // The library writes the space before the leader, in the title's style, so the setting changes
    // no contents line. After a replaced run of the title that does not end in a space the next
    // space is outside that run's string; the link covers the same area.
    [Theory]
    [InlineData("plain", false)]
    [InlineData("replaced at the end", true)]
    [InlineData("replaced in the middle", true)]
    [InlineData("replaced ending in a space, in the middle", false)]
    [InlineData("replaced ending in a space, at the end", false)]
    [InlineData("replaced text ending in a space, its value not", false)]
    [InlineData("replaced value ending in a space, its text not", true)]
    public void ContentsLinesDifferOnlyAfterAReplacedRun(string title, bool differs)
    {
        static byte[] SaveWith(bool on, string title)
        {
            using var doc = FontReportSupport.NewDocument(PdfConformance.None);
            doc.KeepSpacesInTheirRun = on;
            doc.Add(new TableOfContents());
            var times = Times();
            doc.Add(title switch
            {
                "replaced at the end" => new Heading([new("Several ", times), new("wrds", times) { ActualText = "words" }]),
                "replaced in the middle" => new Heading([new("x", times) { ActualText = "a" }, new(" rest", times)]),
                "replaced ending in a space, in the middle" =>
                    new Heading([new("x ", times) { ActualText = "a " }, new("rest", times)]),
                "replaced ending in a space, at the end" =>
                    new Heading([new("Several ", times), new("wrds ", times) { ActualText = "words " }]),
                "replaced text ending in a space, its value not" =>
                    new Heading([new("x ", times) { ActualText = "a" }, new("rest", times)]),
                "replaced value ending in a space, its text not" =>
                    new Heading([new("x", times) { ActualText = "a " }, new(" rest", times)]),
                _ => new Heading("Several words", times),
            });
            return Save(doc);
        }

        static (string?, double, double) Extent(byte[] pdf) =>
            (Links(pdf)[0].Dest, Links(pdf).Min(l => l.X0), Links(pdf).Max(l => l.X1));

        var (off, on) = (SaveWith(false, title), SaveWith(true, title));

        Assert.Equal(Extent(off), Extent(on));
        Assert.Equal(string.Concat(Shown(off)), string.Concat(Shown(on)));
        if (differs) Assert.NotEqual(off, on);
        else Assert.Equal(off, on);
    }

    [Fact]
    public void AnAnchoredBlockFollowsTheSetting()
    {
        using var doc = new Document { KeepSpacesInTheirRun = true };
        doc.Add(new AnchoredBlock(200).Add(new Paragraph(TwoRuns())));

        Assert.Contains(" to", Shown(Save(doc)));
    }

    // Row 16: the space keeps its link when the text beside it has the same target.
    [Fact]
    public void ARunOfSpacesBesideTextOfItsTargetKeepsItsLink()
    {
        TextStyle before = Times("https://example.org/"), space = Courier("https://example.org/");

        var links = LinksOf(true, PdfConformance.None, new("a", before), new(" ", space), new("b", Times()));

        Assert.Equal(
            10 + before.MeasureString("a") + space.MeasureString(" "), links.Max(l => l.X1), precision: 3);
    }

    // Row 20: the space before a word that starts a line is not drawn there.
    [Fact]
    public void AWordWiderThanTheLineStartsWithNoSpace()
    {
        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [new("a", styles[0]), new(" mmmmmmmmmmmmmmmm", styles[1])];

        var wrapped = Wrap(runs, styles, on: true, width: 40);

        Assert.StartsWith("[A:a]/[B:m", wrapped, StringComparison.Ordinal);
        Assert.DoesNotContain(": ", wrapped, StringComparison.Ordinal);
    }

    // Row 22: a no-break space is a character of its word.
    [Fact]
    public void ANoBreakSpaceStaysInItsWord()
    {
        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [new("x", styles[0]), new(" \u00A0y\u202Fz", styles[1])];

        Assert.Equal("[A:x][B: \u00A0y\u202Fz]", Wrap(runs, styles, on: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AJustifiedLineInEmbeddedFontsReachesTheRightEdge(bool on)
    {
        using var doc = ShortPage();
        doc.KeepSpacesInTheirRun = on;
        var sans = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var mono = doc.UseTrueTypeFont(FontReportSupport.LiberationMonoBytes);
        TextStyle first = new() { FontRef = mono, FontSize = 9, LinkUri = "https://example.org/" };
        TextStyle second = new() { FontRef = sans, FontSize = 10, LinkUri = "https://example.org/" };
        doc.Add(new Paragraph([new("help", first), new(" to see the list of the commands that are", second),
            new(" here and", first), new(" there in this manual of the sample for all of them", second)])
        {
            Alignment = HorizontalAlignment.Justify,
        });

        var links = Links(Save(doc));
        var top = links.Max(l => l.Y0);

        // The rectangles of the two fonts differ in height, so take those of the first line by half a line.
        Assert.Equal(290, links.Where(l => l.Y0 > top - 6).Max(l => l.X1), precision: 2);
    }

    // The space is drawn in its run's font, so under PDF/A that font must be embedded.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARunOfSpacesIsHeldToTheClaimWhereItIsDrawn(bool on)
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfA2b);
        doc.KeepSpacesInTheirRun = on;
        var embedded = new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph([new("a", embedded), new(" ", Courier()), new("b", embedded)]));

        Save(doc);

        Assert.Equal(on, doc.Diagnostics.Any(d => d.Code == LayoutDiagnosticCode.UnembeddedFont));
    }

    // A list whose text has no width reports how many entries the clamp of 2.4 would narrow. The
    // font of a run of spaces alone is not looked at for that count, so the entry is counted also
    // where the setting draws the space and the new layout could not be saved.
    [Theory]
    [InlineData("foreign", false)]
    [InlineData("foreign", true)]
    [InlineData("undefined", false)]
    [InlineData("undefined", true)]
    public void AListEntryWhoseSpaceCannotBeDrawnIsStillCounted(string font, bool on)
    {
        var helvetica = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var space = new TextStyle
        {
            FontRef = font switch
            {
                "foreign" => new Document().UseTrueTypeFont(FontReportSupport.DejaVuBytes),
                "undefined" => new FontReference((Standard14)99),
                _ => throw new ArgumentOutOfRangeException(nameof(font)),
            },
            FontSize = 10,
        };
        TextRun[] runs = [new("a", helvetica), new(" ", space), new("b abcdefghij", helvetica)];

        using var doc = new Document { KeepSpacesInTheirRun = on };
        doc.Add(new ListElement(ListStyle.Unordered) { Indent = 1000 }.Add(new ListItem(runs) { Style = helvetica }));
        Save(doc);

        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped);

        // Where the text has width, the setting draws the space and the save refuses the font.
        using var drawn = new Document { KeepSpacesInTheirRun = on };
        drawn.Add(new Paragraph(runs));
        Assert.Equal(on, Record.Exception(() => Save(drawn)) is not null);
    }

    private static string Letters(IEnumerable<string> texts) =>
        string.Concat(texts).Replace(" ", "", StringComparison.Ordinal).Replace("\t", "", StringComparison.Ordinal);

    // A tab with no stop to its right writes a space of its own, which a word can join and a later
    // tab can end the line with. The two found by review, then every shape of the class.
    [Theory]
    [InlineData("\tb\t", 300)]
    [InlineData("\tname\tvalue", 0)]
    public void AWordBetweenTwoTabsIsDrawn(string second, double width)
    {
        TextStyle courier = Courier(), times = Times();
        TextRun[] runs = [new("abcdefgh", courier), new(second, times)];
        if (width == 0) width = courier.MeasureString("abcdefgh ") + times.MeasureString("name ") + 1;

        foreach (var on in new[] { false, true })
        {
            var (lines, _) = ParagraphRenderer.WordWrapWith(
                runs, width, out _, [new TabStop(10)], atPlaces: false, ownRunSpaces: on);

            Assert.Equal(Letters(runs.Select(r => r.Text)), Letters(lines.SelectMany(l => l).Select(f => f.Text)));
        }
    }

    public static TheoryData<string, bool> TabShapes()
    {
        var data = new TheoryData<string, bool>();
        foreach (var stops in new[] { "10", "150", "40,90", "10,150", "right120", "leader200" })
        {
            data.Add(stops, false);
            data.Add(stops, true);
        }

        return data;
    }

    // One to three tabs, a space before, after or neither side of each, with and without a tab or a
    // word at the end, the later runs in the first style, another one, a linked one or all in turn,
    // one run or a run for each tab, at widths that end a line after every one of them.
    [Theory]
    [MemberData(nameof(TabShapes))]
    public void EveryWordAroundTabsIsDrawn(string stopSpec, bool on)
    {
        IReadOnlyList<TabStop> stops = stopSpec switch
        {
            "right120" => [new TabStop(120, TabAlignment.Right)],
            "leader200" => [new TabStop(200, TabAlignment.Right, TabLeader.Dots)],
            _ => [.. stopSpec.Split(',').Select(s => new TabStop(double.Parse(s, CultureInfo.InvariantCulture)))],
        };
        TextStyle first = Courier(), other = Times(), linked = Helvetica().WithLinkAnchor("x");
        TextStyle[][] turns = [[first], [other], [linked], [other, first, linked]];
        string[] separators = ["\t", " \t", "\t "];
        string[] words = ["b", "name", "value"];
        var failures = new List<string>();

        for (var tabs = 1; tabs <= 3; tabs++)
        {
            for (var shape = 0; shape < Math.Pow(separators.Length, tabs); shape++)
            {
                foreach (var trailing in new[] { false, true })
                {
                    // The segments: a separator and, but for a trailing tab, the word after it.
                    var segments = new List<string>();
                    for (int i = 0, rest = shape; i < tabs; i++, rest /= separators.Length)
                        segments.Add(separators[rest % separators.Length] + (trailing && i == tabs - 1 ? "" : words[i]));

                    foreach (var styles in turns)
                    {
                        foreach (var split in new[] { false, true })
                        {
                            List<TextRun> runs = [new("abcdefgh", first)];
                            if (split)
                                runs.AddRange(segments.Select((s, i) => new TextRun(s, styles[i % styles.Length])));
                            else
                                runs.Add(new TextRun(string.Concat(segments), styles[0]));
                            var given = Letters(runs.Select(r => r.Text));

                            for (var width = 30.0; width <= 260; width += 2.5)
                            {
                                var (lines, _) = ParagraphRenderer.WordWrapWith(
                                    runs, width, out _, stops, atPlaces: false, ownRunSpaces: on);
                                var drawn = Letters(lines.SelectMany(l => l).Select(f => f.Text));
                                if (drawn != given)
                                    failures.Add($"tabs {tabs} shape {shape} trailing {trailing} split {split} width {width}: {drawn}");
                            }
                        }
                    }
                }
            }
        }

        Assert.Empty(failures.Take(5));
    }

    // A size that is not finite on a run of spaces alone: measured with the setting on, so refused.
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ASpaceOfANonFiniteSizeIsRefusedWhereItIsMeasured(double size)
    {
        var bad = new TextStyle { Font = Standard14.Courier, FontSize = size };
        foreach (var stops in new IReadOnlyList<TabStop>?[] { null, [new TabStop(100)] })
        {
            using var doc = new Document { KeepSpacesInTheirRun = true };
            doc.Add(new Paragraph([new("a", Times()), new(" ", bad), new("b", Times())]) { TabStops = stops });

            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

            Assert.Contains("font size", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    // The words that follow a space in a tabbed paragraph: the second wrap, with no tab between.
    [Fact]
    public void TheTabbedWrapPutsTheSpaceInItsRunBetweenWords()
    {
        TextStyle narrow = Courier(), wide = Times();
        TextRun[] withASpaceAlone = [new("a", narrow), new(" b", wide), new(" ", Helvetica()), new("c", narrow)];
        var (placed, _) = ParagraphRenderer.WordWrapWith(
            withASpaceAlone, 300, out _, [new TabStop(500)], atPlaces: false, ownRunSpaces: true);
        Assert.Equal(
            narrow.MeasureString("ac") + wide.MeasureString("b ") + Helvetica().MeasureString(" "),
            Assert.Single(placed).Sum(f => f.Width), precision: 9);
        // The run of one space in the style of the word before it joins that fragment.
        TextRun[] joined = [new("a", narrow), new(" b", wide), new(" ", wide), new("c", narrow)];
        var (merged, _) = ParagraphRenderer.WordWrapWith(
            joined, 300, out _, [new TabStop(500)], atPlaces: false, ownRunSpaces: true);
        Assert.Equal(
            narrow.MeasureString("ac") + wide.MeasureString("b") + 2 * wide.MeasureString(" "),
            Assert.Single(merged).Sum(f => f.Width), precision: 9);

        TextStyle[] styles = [Courier(), Times()];
        TextRun[] runs = [new("a", styles[0]), new(" b", styles[1]), new(" c", styles[0])];

        Assert.Equal("[A:a][B: b][A: c]", Wrap(runs, styles, on: true, width: 300, stops: [new TabStop(500)]));

        var width = styles[0].MeasureString("help") + styles[1].MeasureString(" to") + 0.1;
        TextRun[] fits = [new("help", styles[0]), new(" to", styles[1])];
        Assert.Equal("[A:help][B: to]", Wrap(fits, styles, on: true, width, [new TabStop(500)]));
    }

    [Fact]
    public void ALineThatEndsAtTheSpaceOfATabKeepsNoEmptyFragment()
    {
        TextStyle[] styles = [Courier(), Times()];

        Assert.Equal(
            "[A:abcdefgh]",
            Wrap([new("abcdefgh", styles[0]), new("\t", styles[1])], styles, on: true, width: 300,
                stops: [new TabStop(10)]));
    }

    // The text after a right, centre or decimal tab is measured with each space in its run.
    [Theory]
    [InlineData(TabAlignment.Right)]
    [InlineData(TabAlignment.Center)]
    [InlineData(TabAlignment.Decimal)]
    public void TheTextAtAStopIsMeasuredWithTheSpaceOfItsRun(TabAlignment alignment)
    {
        TextStyle courier = Courier(), times = Times();
        var second = alignment == TabAlignment.Decimal ? " .5" : " bbbb";
        TextRun[] runs = [new("x\ta", courier), new(second, times)];
        var (lines, _) = ParagraphRenderer.WordWrapWith(
            runs, 300, out _, [new TabStop(200, alignment)], atPlaces: false, ownRunSpaces: true);

        var segment = courier.MeasureString("a") + times.MeasureString(second);
        var expected = alignment switch
        {
            TabAlignment.Right => 200 - segment,
            TabAlignment.Center => 200 - segment / 2,
            _ => 200 - courier.MeasureString("a") - times.MeasureString(" "),
        };
        Assert.Equal(expected, Assert.Single(lines).First(f => f.StartX is not null).StartX!.Value, precision: 9);
    }

    // The pen after that text decides whether the next stop is still to the right.
    [Fact]
    public void ThePenAfterARightTabCountsTheSpaceOfItsRun()
    {
        TextStyle courier = Courier(), times = Times();
        TextRun[] runs = [new("x\ta", courier), new(" b", times), new("\tc", courier)];
        var (lines, _) = ParagraphRenderer.WordWrapWith(
            runs, 300, out _, [new TabStop(100, TabAlignment.Right), new TabStop(101)], atPlaces: false,
            ownRunSpaces: true);

        Assert.NotNull(Assert.Single(lines)[^1].StartX);
    }

    [Fact]
    public void TheSpaceBeforeATabKeepsALinkTheTextAfterItShares()
    {
        TextStyle plain = Courier(), linked = Times("https://example.org/");
        using var doc = ShortPage();
        doc.KeepSpacesInTheirRun = true;
        doc.Add(new Paragraph([new("see", plain), new(" \tthis", linked)]) { TabStops = [new TabStop(100)] });

        var links = Links(Save(doc));

        Assert.Equal(10 + plain.MeasureString("see"), links.Min(l => l.X0), precision: 3);
    }

    // The stretch on both sides of a space goes with the space, so a link stops at its own text.
    [Fact]
    public void AJustifiedLineGivesTheStretchToTheRunOfTheSpace()
    {
        using var doc = ShortPage();
        doc.KeepSpacesInTheirRun = true;
        var sans = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        TextStyle first = new() { FontRef = sans, FontSize = 9, LinkUri = "https://example.org/a" };
        TextStyle second = new() { FontRef = sans, FontSize = 10 };
        doc.Add(new Paragraph([new("help", first), new(" to see the list of the commands that are here and there", second),
            new(" in this manual of the sample for all of them", second)])
        {
            Alignment = HorizontalAlignment.Justify,
        });

        var link = Assert.Single(Links(Save(doc)));

        Assert.Equal(10 + first.MeasureString("help"), link.X1, precision: 3);
    }

    // The gap count of a justified line with a font that measures zero counts a space that opens a
    // fragment, so the word spacing is what it is without the setting.
    [Fact]
    public void ASpaceThatOpensASymbolFragmentIsCounted()
    {
        static string SpacingWith(bool on)
        {
            var symbol = new TextStyle { Font = Standard14.Symbol, FontSize = 10 };
            using var doc = ShortPage();
            doc.KeepSpacesInTheirRun = on;
            doc.Add(new Paragraph([new("help", Times()), new(" a", symbol),
                new(" to see the list of the commands that are here and there in this manual of the sample", Times())])
            {
                Alignment = HorizontalAlignment.Justify,
            });
            return Regex.Match(Content(Save(doc)), @"[\d.]+ Tw").Value;
        }

        Assert.NotEqual("", SpacingWith(false));
        Assert.Equal(SpacingWith(false), SpacingWith(true));
    }

    // Under PDF/A-2a a word's space is in the string of the word (ISO 19005-2, 6.7.3.2). Elsewhere
    // the space is shown with the run that holds it. The claim moves no text.
    [Theory]
    [InlineData("a b", false)]
    [InlineData("alone", false)]
    [InlineData("tab", false)]
    [InlineData("link before", false)]
    [InlineData("link after", false)]
    [InlineData("line end", false)]
    [InlineData("replaced", false)]
    [InlineData("replaced after", false)]
    [InlineData("pages", false)]
    [InlineData("pages", true)]
    [InlineData("a b", true)]
    [InlineData("alone", true)]
    [InlineData("line end", true)]
    public void UnderPdfA2aTheWordsStringShowsTheSpace(string row, bool justified)
    {
        byte[] SaveAs(PdfConformance claim)
        {
            using var doc = FontReportSupport.NewDocument(claim);
            doc.Tagged = true;
            doc.Info.Title = "Spaces";
            doc.Language = "en-US";
            doc.KeepSpacesInTheirRun = true;
            doc.PageSize = row == "pages" ? new PdfRectangle(0, 0, 90, 80) : new PdfRectangle(0, 0, row == "line end" ? 90 : 300, 400);
            doc.Margins = new EdgeInsets(20);
            var sans = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
            TextStyle small = new() { FontRef = sans, FontSize = 10 };
            TextStyle large = new() { FontRef = sans, FontSize = 14 };
            TextStyle linked = new() { FontRef = sans, FontSize = 14, LinkUri = "https://example.org/" };
            TextRun[] runs = row switch
            {
                "alone" => [new("aa", small), new(" ", large), new("bb", small)],
                "tab" => [new("aa", small), new(" \tbb", large)],
                "link before" => [new("aa", linked), new(" bb", small)],
                "link after" => [new("aa", small), new(" bb", linked)],
                "line end" => [new("aa", small), new(" bb", large), new(" cc", small), new(" dd", large), new(" ee", small), new(" ff", large)],
                "replaced" => [new("xx", small) { ActualText = "aa" }, new(" bb", large)],
                "replaced after" => [new("aa", small), new(" xx", large) { ActualText = "dd" }],
                "pages" => [.. Enumerable.Range(0, 8).SelectMany(_ => new TextRun[] { new("aa", small), new(" bb ", large) })],
                _ => [new("aa", small), new(" bb", large)],
            };
            if (justified && row is not ("line end" or "pages"))
                runs = [.. runs, new(" cc dd ee ff gg hh ii jj kk ll mm nn oo pp qq rr ss tt uu vv ww", small)];

            doc.Add(new Paragraph(runs)
            {
                TabStops = row == "tab" ? [new TabStop(100)] : null,
                Alignment = justified ? HorizontalAlignment.Justify : HorizontalAlignment.Left,
            });
            return Save(doc);
        }

        var a = SaveAs(PdfConformance.PdfA2a);
        var ua = SaveAs(PdfConformance.PdfUA1);

        var strings = Strings(a);
        if (row == "pages")
            Assert.True(Regex.Matches(System.Text.Encoding.Latin1.GetString(a), @"/Type /Page\b").Count > 2);
        Assert.DoesNotContain(strings, s => s.StartsWith(' '));
        Assert.All(strings, s => Assert.EndsWith(" ", s, StringComparison.Ordinal));
        Assert.Contains(Strings(ua), s => s.StartsWith(' '));
        Assert.Equal(string.Concat(Strings(ua)).TrimEnd(), string.Concat(strings).TrimEnd());
        // Where the other claim opens a string with the space, the word starts that space later.
        var (from, to) = (WordPlaces(ua), WordPlaces(a));
        Assert.Equal(from.Count, to.Count);
        Assert.All(from.Zip(to), pair =>
        {
            var moved = pair.Second.X - pair.First.X;
            if (pair.First.Text.StartsWith(' '))
                Assert.True(Math.Abs(moved - 3.179) < 0.01 || Math.Abs(moved - 4.450) < 0.01, $"moved {moved}");
            else
                Assert.Equal(0, moved, precision: 3);
        });
        Assert.Equal(Links(ua), Links(a));
        if (row == "replaced")
        {
            var values = Regex.Matches(Content(a), "/ActualText (<[0-9A-F]*>|\\([^)]*\\))").Select(m => m.Value).ToList();
            Assert.Contains(values, v => v.Contains("00610020", StringComparison.Ordinal) || v.Contains("aa ", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a", false)]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    [InlineData(PdfConformance.PdfA2u, "2u", false)]
    [InlineData(PdfConformance.PdfUA1, "ua1", false)]
    public void VeraPdfAcceptsAFileWithTheSetting(PdfConformance claim, string flavour, bool justified)
    {
        using var doc = FontReportSupport.NewDocument(claim);
        doc.Tagged = true;
        doc.Info.Title = "Spaces";
        doc.Language = "en-US";
        doc.KeepSpacesInTheirRun = true;
        var sans = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        TextStyle small = new() { FontRef = sans, FontSize = 10 };
        TextStyle large = new() { FontRef = sans, FontSize = 14 };
        doc.Add(new Paragraph([new("aa", small), new(" ", large), new("bb", small), new(" \tcc", large),
            new("xx", small) { ActualText = "dd" }, new(" ee ff gg hh ii jj kk ll mm nn oo pp qq rr ss tt uu vv ww xx yy zz", large),
            new(" and so on to the end of a second line of this paragraph", small)])
        {
            TabStops = [new TabStop(200)],
            Alignment = justified ? HorizontalAlignment.Justify : HorizontalAlignment.Left,
        });

        var report = FontReportSupport.VeraPdf(flavour, Save(doc));

        Assert.Contains("isCompliant=\"true\"", report, StringComparison.Ordinal);
    }

    // The text of each shown string of a file with one embedded font.
    private static List<string> Strings(byte[] pdf)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in FontReportSupport.BfcharLines(pdf))
        {
            var pair = Regex.Match(line, "^<([0-9A-F]{4})> <([0-9A-F]{4,8})>$");
            if (pair.Success)
                map[pair.Groups[1].Value] = char.ConvertFromUtf32(
                    int.Parse(pair.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return [.. FontReportSupport.ShowLines(pdf).Select(l =>
            string.Concat(Enumerable.Range(0, (l.Length - 5) / 4).Select(i => map[l.Substring(1 + i * 4, 4)])))];
    }

    // Each string that shows more than spaces, and where it starts.
    private static List<(string Text, double X)> WordPlaces(byte[] pdf)
    {
        var places = Regex.Matches(
            Content(pdf), @"(?<x>[-\d.]+) [-\d.]+ Tm\s*(?:/\S+ <<[^>]*>>\s*BDC\s*)?<[0-9A-F]+> Tj");
        var strings = Strings(pdf);
        Assert.Equal(strings.Count, places.Count);
        return [.. places.Select((m, i) => (strings[i], double.Parse(m.Groups["x"].Value, CultureInfo.InvariantCulture)))
            .Where(p => p.Item1.Trim().Length > 0)];
    }

    // A space that is drawn brings its leading to the whole paragraph, as in a table cell.
    [Theory]
    [InlineData(false, 12)]
    [InlineData(true, 28.8)]
    public void ARunOfSpacesSetsTheLineHeightWhereItIsDrawn(bool on, double pitch)
    {
        var small = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var large = new TextStyle { Font = Standard14.Helvetica, FontSize = 24 };
        using var doc = ShortPage();
        doc.KeepSpacesInTheirRun = on;
        doc.Add(new Paragraph([new("a", small), new(" ", large), new("b\nc\nd", small)]));

        var placed = ContentStreamReadback.TextPlacements(Content(Save(doc))).Where(p => p.Text.Trim().Length > 0).ToList();

        // The last two lines hold small text only, so their baselines are one line height apart.
        Assert.Equal(pitch, placed[^2].Y - placed[^1].Y, precision: 3);
    }

    // As for a run with text, a size of zero or less is accepted.
    [Theory]
    [InlineData(0)]
    [InlineData(-12)]
    public void ASpaceOfZeroOrNegativeSizeSaves(double size)
    {
        var odd = new TextStyle { Font = Standard14.Courier, FontSize = size };
        using var doc = new Document { KeepSpacesInTheirRun = true };
        doc.Add(new Paragraph([new("a", Times()), new(" ", odd), new("b", Times())]));

        Assert.Null(Record.Exception(() => Save(doc)));
    }

    // Each piece of a split keeps the value of the whole.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("heading")]
    [InlineData("list item")]
    public void APieceOnALaterPageKeepsTheSetting(string element)
    {
        using var doc = ShortPage();
        doc.PageSize = new PdfRectangle(0, 0, 120, 60);
        doc.KeepSpacesInTheirRun = true;
        TextRun[] runs = [.. Enumerable.Range(0, 12).SelectMany(_ => new TextRun[] { new("help", Courier()), new(" to ", Times()) })];
        switch (element)
        {
            case "paragraph": doc.Add(new Paragraph(runs)); break;
            case "heading": doc.Add(new Heading(runs)); break;
            default: doc.Add(new ListElement().Add(new ListItem(runs))); break;
        }

        var pdf = Save(doc);

        Assert.True(Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type /Page\b").Count > 1);
        Assert.Contains(" to", Shown(pdf));
    }

    [Fact]
    public void APieceOfAParagraphIsBoundToTheValueItWasCutUnder()
    {
        var renderer = new ParagraphRenderer(new Paragraph(string.Join(' ', Enumerable.Repeat("word", 40)), Times()));
        var area = new LayoutBox(0, 0, 100, 30);
        var piece = renderer.Layout(new LayoutContext(area) { KeepSpacesInTheirRun = true }).OverflowRenderer!;

        Assert.Throws<InvalidOperationException>(() => { piece.Layout(new LayoutContext(area)); });
    }

    [Fact]
    public void AListLaidOutTwiceInOneSaveRefusesTheOtherValue()
    {
        var renderer = new ListRenderer(new ListElement().Add(new ListItem(TwoRuns())));
        var area = new LayoutBox(0, 0, 200, 200);
        renderer.Layout(new LayoutContext(area) { KeepSpacesInTheirRun = true });

        Assert.Throws<InvalidOperationException>(() => { renderer.Layout(new LayoutContext(area)); });
    }

    [Theory]
    [InlineData("image")]
    [InlineData("list")]
    public void ACaptionOfAnImageOrAListFollowsTheSetting(string element)
    {
        using var doc = new Document { KeepSpacesInTheirRun = true };
        var caption = new Caption(TwoRuns());
        if (element == "image") doc.Add(CaptionSupport.Image(20, 20, caption));
        else doc.Add(new ListElement { Caption = caption }.Add(new ListItem("item")));

        Assert.Contains(" to", Shown(Save(doc)));
    }

    [Fact]
    public void ANonFiniteColourOfASpaceAtALineBreakIsRefused()
    {
        var bad = new TextStyle { Font = Standard14.Courier, FontSize = 10, Color = new ColorRgb(double.NaN, 0, 0) };
        var good = Courier();
        using var doc = new Document { KeepSpacesInTheirRun = true };
        doc.PageSize = new PdfRectangle(0, 0, 20 + good.MeasureString("aaaa") + 1, 400);
        doc.Margins = new EdgeInsets(10);
        doc.Add(new Paragraph([new("aaaa", good), new(" ", bad), new("bbbb", good)]));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("colour", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // A font the document cannot use is met in the save, with the type the font's kind gives.
    [Theory]
    [InlineData("foreign", typeof(ArgumentException))]
    [InlineData("undefined", typeof(IndexOutOfRangeException))]
    public void ASpaceInAFontTheDocumentCannotUseIsRefusedFromTheSave(string font, Type expected)
    {
        var bad = new TextStyle
        {
            FontRef = font == "foreign"
                ? new Document().UseTrueTypeFont(FontReportSupport.DejaVuBytes)
                : new FontReference((Standard14)99),
            FontSize = 10,
        };
        using var doc = new Document { KeepSpacesInTheirRun = true };
        doc.Add(new Paragraph([new("a", Times()), new(" ", bad), new("b", Times())]));

        Assert.IsType(expected, Record.Exception(() => Save(doc)));
    }

    [Fact]
    public void WithAreaKeepsTheValue()
    {
        var context = new LayoutContext(new LayoutBox(0, 0, 10, 10)) { KeepSpacesInTheirRun = true };

        Assert.True(context.WithArea(new LayoutBox(0, 0, 5, 5)).KeepSpacesInTheirRun);
    }
}
