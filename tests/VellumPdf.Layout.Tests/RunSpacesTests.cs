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
            new("help", courier), new(" to see the", times), new(" list of ", sans), new("all", courier),
            new(" commands", sans), new(" that ", times), new("are", sans), new("here", courier),
            new(" for you", times),
        ];

        for (var width = 4 * size; width < 30 * size; width += size / 7)
        {
            var (lines, _) = ParagraphRenderer.WordWrapWith(
                runs, width, out _, null, atPlaces: false, ownRunSpaces: true);

            Assert.Equal(
                new CellRunText(runs).Lines(width, honourBreaks: true),
                lines.Select(line => string.Concat(line.Select(f => f.Text))));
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
        using var fonts = new Document();
        var font = fonts.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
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

        Assert.StartsWith(
            "A paragraph renderer, or a piece it was split into, was first laid out with LayoutContext.KeepSpacesInTheirRun",
            ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithAreaKeepsTheValue()
    {
        var context = new LayoutContext(new LayoutBox(0, 0, 10, 10)) { KeepSpacesInTheirRun = true };

        Assert.True(context.WithArea(new LayoutBox(0, 0, 5, 5)).KeepSpacesInTheirRun);
    }
}
