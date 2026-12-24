// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #687: a paragraph, heading or list that the document places is split into words as 2.3.3 split
/// it where this version's split reaches the continuation limit and that one does not. One line per
/// page, Helvetica 10, margins 10. The limit is lowered, so that a few lines reach it.
/// </summary>
public sealed class ContinuationSplitVerdictTests
{
    private static readonly TextStyle Style = new() { Font = Standard14.Helvetica, FontSize = 10 };

    // 30 pairs. A figure space holds "a a" together: in a 25pt column main draws one pair on a
    // line (30 lines), 2.3.3 drew three words on a line (20 lines).
    private static string Pairs(int pairs = 30) => string.Join(" ", Enumerable.Repeat("a\u2007a", pairs));

    // 30 pairs of runs with no space between the two. In a 26pt column main draws two "aa" on a
    // line (15 lines), 2.3.3 drew three words on a line (20 lines).
    private static List<TextRun> RunPairs(int pairs = 30)
    {
        var runs = new List<TextRun>();
        for (var i = 0; i < pairs; i++)
        {
            runs.Add(new TextRun("a", Style));
            runs.Add(new TextRun("a ", Style));
        }

        return runs;
    }

    private sealed record Outcome(int Pages, IReadOnlyList<string> Shown, Exception? Error, int Probes, int SplitProbes);

    private static Outcome Render(double width, int limit, Action<DocumentRenderer> add, double height = 33)
    {
        var renderer = new DocumentRenderer(NewPdf(), new PdfRectangle(0, 0, width, height), new EdgeInsets(10))
        {
            ContinuationLimit = limit,
        };
        add(renderer);
        try
        {
            var pdf = PlacementLoopSupport.Render(renderer);
            var shown = Regex.Matches(Normalise(pdf), @"\(((?:[^()\\]|\\.)*)\) Tj").Select(m => m.Groups[1].Value);
            return new Outcome(PageCount(pdf), [.. shown], null, renderer.ContinuationProbes, renderer.SplitProbes);
        }
        catch (InvalidOperationException ex)
        {
            return new Outcome(0, [], ex, renderer.ContinuationProbes, renderer.SplitProbes);
        }
    }

    private static Paragraph Plain(string text) => new(text, Style) { Margins = EdgeInsets.Zero };

    private static Paragraph Runs(List<TextRun> runs) => new(runs) { Margins = EdgeInsets.Zero };

    private static void AddKind(DocumentRenderer r, string kind, bool runs)
    {
        switch (kind)
        {
            case "paragraph":
                r.Add(new ParagraphRenderer(runs ? Runs(RunPairs()) : Plain(Pairs())));
                break;
            case "heading":
                r.Add(new HeadingRenderer(runs
                    ? new Heading(RunPairs()) { Margins = EdgeInsets.Zero }
                    : new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero }));
                break;
            case "heading kept with next":
                r.Add(new HeadingRenderer(runs
                    ? new Heading(RunPairs()) { Margins = EdgeInsets.Zero, KeepWithNext = true }
                    : new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero, KeepWithNext = true }));
                r.Add(new ParagraphRenderer(Plain("a")));
                break;
            case "list item":
            case "list child":
                var item = runs ? new ListItem(RunPairs()) : new ListItem(Pairs(), Style);
                var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
                list.Add(kind == "list child" ? new ListItem("a", Style).AddChild(item) : item);
                r.Add(new ListRenderer(list));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such kind.");
        }
    }

    // A list puts its text one indent in, or two for a child.
    private static double Width(string kind, bool runs) =>
        (runs ? 46 : 45) + kind switch { "list item" => 20, "list child" => 40, _ => 0 };

    public static TheoryData<string> Kinds =>
        ["paragraph", "heading", "heading kept with next", "list item", "list child"];

    // Only 2.3.3's split fits: it is placed.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextOnly233SplitFits_isSavedWithThatSplit(string kind)
    {
        var outcome = Render(Width(kind, false), 25, r => AddKind(r, kind, runs: false));

        Assert.Null(outcome.Error);
        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
        Assert.DoesNotContain(outcome.Shown, s => s.Contains('\\', StringComparison.Ordinal));
    }

    // Only this version's split fits (2.3.3 refused these): it is placed.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextOnlyThisSplitFits_isSavedWithThisSplit(string kind)
    {
        var outcome = Render(Width(kind, true), 17, r => AddKind(r, kind, runs: true));

        Assert.Null(outcome.Error);
        Assert.Equal(15, outcome.Shown.Count(s => s.StartsWith("aa aa", StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextBothSplitsFit_keepsThisSplit(string kind)
    {
        var outcome = Render(Width(kind, true), 40, r => AddKind(r, kind, runs: true));

        Assert.Null(outcome.Error);
        Assert.Equal(15, outcome.Shown.Count(s => s.StartsWith("aa aa", StringComparison.Ordinal)));
        Assert.Equal(0, outcome.SplitProbes);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextNeitherSplitFits_isRefusedWithTheMessageOfTheLimit(string kind)
    {
        var outcome = Render(Width(kind, false), 10, r => AddKind(r, kind, runs: false));

        Assert.StartsWith("A single element needed more than 50000 page continuations", outcome.Error?.Message);
        Assert.EndsWith("so pagination refuses and accepts it by turns.", outcome.Error?.Message);
    }

    // 2.3.3's split takes 20 pages, which is 19 continuations.
    [Fact]
    public void TheLimit_isExact()
    {
        Assert.Null(Render(45, 19, r => AddKind(r, "paragraph", runs: false)).Error);
        Assert.NotNull(Render(45, 18, r => AddKind(r, "paragraph", runs: false)).Error);
    }

    // 30 lines: at a limit of 30 nothing is laid out twice; at 29 the paragraph is tried and fits;
    // at 28 it does not fit and the copy is tried.
    [Theory]
    [InlineData(30, 0, 30)]
    [InlineData(29, 1, 30)]
    [InlineData(28, 2, 20)]
    public void TheSecondLayout_isMadeOnlyPastTheLimit(int limit, int splitProbes, int pages)
    {
        var outcome = Render(45, limit, r => AddKind(r, "paragraph", runs: false));

        Assert.Equal(splitProbes, outcome.SplitProbes);
        Assert.Equal(pages, outcome.Pages);
    }

    [Fact]
    public void ALongTextOnOrdinaryPages_isLaidOutOnce()
    {
        var renderer = new DocumentRenderer(NewPdf());
        renderer.Add(new ParagraphRenderer(new Paragraph(
            string.Join(" ", Enumerable.Repeat("a\u2007a", 15_000)), Style)));

        PlacementLoopSupport.Render(renderer);

        Assert.Equal(0, renderer.SplitProbes);
        Assert.Equal(0, renderer.ContinuationProbes);
    }

    [Theory]
    [InlineData("hard breaks")]
    [InlineData("long word")]
    [InlineData("plain")]
    public void ATextBothVersionsSplitAlike_keepsItsOutcome(string shape)
    {
        var text = shape switch
        {
            "hard breaks" => string.Join("\n", Enumerable.Repeat("a", 30)),
            "long word" => new string('a', 120), // four to a line of 25pt
            _ => string.Join(" ", Enumerable.Repeat("aaaa", 30)),
        };

        var saved = Render(45, 29, r => r.Add(new ParagraphRenderer(Plain(text))));
        var refused = Render(45, 28, r => r.Add(new ParagraphRenderer(Plain(text))));

        Assert.Equal(30, saved.Pages);
        Assert.NotNull(refused.Error);
    }

    private sealed class Wrapper(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);

            return result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(
                    result.OccupiedArea!.Value,
                    new Wrapper(result.SplitRenderer!),
                    new Wrapper(result.OverflowRenderer!))
                : result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    // What a renderer of the caller's holds keeps this version's split, and so stays refused where
    // only 2.3.3's would fit.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("list")]
    public void ATextARendererOfTheCallersHolds_keepsThisSplit(string kind)
    {
        IRenderer Inner()
        {
            if (kind == "paragraph") return new ParagraphRenderer(Plain(Pairs()));
            var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
            list.Add(Pairs(), Style);
            return new ListRenderer(list);
        }

        var width = kind == "list" ? 65 : 45;

        Assert.NotNull(Render(width, 25, r => r.Add(new Wrapper(Inner()))).Error);
        var saved = Render(width, 40, r => r.Add(new Wrapper(Inner())));
        Assert.Equal(30, saved.Pages);
        Assert.Equal(0, saved.SplitProbes);
    }

    // A list the document places is tried as 2.3.3 split it also where a renderer of the caller's
    // elsewhere in the document makes it lay out as before two fixes.
    [Fact]
    public void AListAfterARendererOfTheCallers_isSavedWithThe233Split()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(Pairs(), Style);

        var outcome = Render(65, 25, r =>
        {
            r.Add(new Wrapper(new ParagraphRenderer(Plain("x"))));
            r.Add(new ListRenderer(list));
        });

        Assert.Null(outcome.Error);
        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
    }

    // A start line counts lines of this version's split, so no copy is made and every line is
    // drawn once.
    [Fact]
    public void AParagraphStartedAtALine_getsNoCopy()
    {
        var paragraph = Plain(Pairs());

        var refused = Render(45, 20, r => r.Add(new ParagraphRenderer(paragraph, 5)));
        var saved = Render(45, 24, r => r.Add(new ParagraphRenderer(paragraph, 5)));

        Assert.NotNull(refused.Error);
        Assert.Equal(0, refused.SplitProbes);
        Assert.Equal(25, saved.Pages);
    }

    [Fact]
    public void AListStartedAtAnEntry_getsNoCopy()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add("a", Style);
        list.Add(Pairs(), Style);

        var outcome = Render(65, 25, r => r.Add(new ListRenderer(list, 1)));

        Assert.NotNull(outcome.Error);
        Assert.Equal(0, outcome.SplitProbes);
    }

    // A caller laid the paragraph out at 25pt before adding it to a wide page. The paragraph keeps
    // those lines, and the copy wraps at the same width.
    [Fact]
    public void TheCopy_wrapsAtTheWidthOfTheFirstWrap()
    {
        var held = new ParagraphRenderer(Plain(Pairs()));
        held.Layout(new LayoutContext(new LayoutBox(0, 0, 25, 1000)));

        var outcome = Render(200, 25, r => r.Add(held));

        Assert.Null(outcome.Error);
        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
        Assert.Equal(20, outcome.Pages);
    }

    // The entry's word is too wide for a widened gutter as this version reads it, joined at the
    // figure space, and not as 2.3.3 read it.
    [Fact]
    public void TheCopy_sizesItsGutterFromThe233Words()
    {
        var list = new ListElement(ListStyle.OrderedDecimal) { Margins = EdgeInsets.Zero, Indent = 2 };
        list.Add("aaaaaaa\u2007aaaaaaa", Style);

        double TextX(ListRenderer placed)
        {
            var renderer = new DocumentRenderer(NewPdf(), new PdfRectangle(0, 0, 80, 200), new EdgeInsets(10));
            renderer.Add(placed);
            var pdf = PlacementLoopSupport.Render(renderer);
            var at = Regex.Match(Normalise(pdf), @"1 0 0 1 (\S+) \S+ Tm\s+\(aaaa");
            Assert.True(at.Success);
            return double.Parse(at.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        var thisSplit = TextX(new ListRenderer(list).Unclamped());
        var split233 = TextX(new ListRenderer(list).SplitAs233Copy()!);

        Assert.Equal(12, thisSplit);
        Assert.True(split233 > 12, $"the copy's text starts at {split233}");
    }

    // One instance, three layouts: each decides again.
    [Fact]
    public void ARendererPlacedAgain_decidesAgain()
    {
        var held = new ParagraphRenderer(Plain(Pairs()));

        Assert.Equal(20, Render(45, 25, r => r.Add(held)).Pages);
        Assert.Equal(30, Render(45, 40, r => r.Add(held)).Pages);
        Assert.Equal(20, Render(45, 25, r => r.Add(held)).Pages);
    }

    // A footer that reads the page count lays the document out twice; both passes decide the same.
    [Fact]
    public void TheMeasuringPass_decidesAsTheDrawingPass()
    {
        var renderer = new DocumentRenderer(NewPdf(), new PdfRectangle(0, 0, 45, 45), new EdgeInsets(10))
        {
            ContinuationLimit = 25,
            Footer = new RunningBand("{pages}", new TextStyle { Font = Standard14.Helvetica, FontSize = 4 }),
        };
        renderer.Add(new ParagraphRenderer(Plain(Pairs())));

        var pdf = PlacementLoopSupport.Render(renderer);

        var shown = Regex.Matches(Normalise(pdf), @"\(([^()]*)\) Tj").Select(m => m.Groups[1].Value).ToList();
        Assert.Contains(PageCount(pdf).ToString(System.Globalization.CultureInfo.InvariantCulture), shown);
    }

    // The words of the copy are the words 2.3.3 read. The line counts are 2.3.4's page counts for
    // the same text on one-line pages.
    [Theory]
    [InlineData("a\u00A0a a\u00A0a a\u00A0a", 3, 3)]
    [InlineData("aa\u2007aa\u2007aa", 2, 3)]
    [InlineData("aa\u202Faa\u202Faa", 2, 3)]
    public void TheCopy_splitsAtTheNarrowAndTheFigureSpaceAndNotAtTheNoBreakSpace(string text, int thisSplit, int lines)
    {
        Assert.Equal(thisSplit, new ParagraphRenderer(Plain(text)).LineCountAt(25));

        var copy = new ParagraphRenderer(Plain(text)).SplitAs233Copy()!;

        Assert.Equal(lines, copy.LineCountAt(25));
    }

    // 2.3.3 split the words of each run on its own.
    [Fact]
    public void TheCopy_endsAWordAtTheEndOfARun()
    {
        Assert.Equal(20, new ParagraphRenderer(Runs(RunPairs())).SplitAs233Copy()!.LineCountAt(26));
        Assert.Equal(15, new ParagraphRenderer(Runs(RunPairs())).LineCountAt(26));
    }

    // ── An element that cannot reach the limit, and a piece ──────────────────────────────────────

    private static DocumentRenderer Limited(int limit) =>
        new(NewPdf(), new PdfRectangle(0, 0, 220, 220), new EdgeInsets(10)) { ContinuationLimit = limit };

    // The bound of a list of one item of 30 characters is 32: two, and one for each character.
    [Theory]
    [InlineData(100, 0)]
    [InlineData(32, 0)]
    [InlineData(31, 1)]
    public void AListIsBuiltAheadOfItsLayoutOnlyAboveTheBound(int limit, int builds)
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(new string('a', 30), Style);
        var renderer = new ListRenderer(list);
        var before = ListRenderer.BuildCalls;

        Assert.Same(renderer, Limited(limit).SplitWithinTheLimit(renderer, false, false));

        Assert.Equal(builds, ListRenderer.BuildCalls - before);
    }

    [Theory]
    [InlineData(32, 0)]
    [InlineData(31, 1)]
    public void AParagraphIsWrappedAheadOfItsLayoutOnlyAboveTheBound(int limit, int wraps)
    {
        var renderer = new ParagraphRenderer(Plain(new string('a', 30)));

        Assert.Same(renderer, Limited(limit).SplitWithinTheLimit(renderer, false, false));

        Assert.Equal(wraps, renderer.WrapCalls);
    }

    private static LayoutContext Box(double width, double height, bool nested = false) =>
        new(new LayoutBox(10, 10, width, height)) { DrawNestedListLevels = nested };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParagraphPieceAndAHeadingPieceGetNoCopy(bool heading)
    {
        IRenderer whole = heading
            ? new HeadingRenderer(new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero })
            : new ParagraphRenderer(Plain(Pairs()));
        var result = whole.Layout(Box(25, 36));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);

        foreach (var piece in new[] { result.SplitRenderer!, result.OverflowRenderer! })
        {
            if (piece is HeadingRenderer h)
            {
                Assert.Equal(0, h.LinesAt(25, false, false));
                Assert.Null(h.SplitAs233Copy());
            }
            else
            {
                var p = (ParagraphRenderer)piece;
                Assert.Equal(0, p.LinesAt(25, false, false));
                Assert.Null(p.SplitAs233Copy());
            }
        }
    }

    [Fact]
    public void AListPieceGetsNoCopy()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(Pairs(), Style);
        var result = new ListRenderer(list).Layout(Box(65, 36));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);

        foreach (var piece in new[] { (ListRenderer)result.SplitRenderer!, (ListRenderer)result.OverflowRenderer! })
        {
            var before = ListRenderer.BuildCalls;
            Assert.Equal(0, piece.LinesAt(Box(65, 36)));
            Assert.Null(piece.SplitAs233Copy());
            Assert.Equal(before, ListRenderer.BuildCalls);
        }
    }

    // A piece keeps the entries of the layout that made it, also above the limit's bound: a child
    // added since does not appear in it.
    [Fact]
    public void AListPieceTheCallerAdds_keepsItsEntries()
    {
        var first = new ListItem("one", Style);
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(first).Add("two", Style).Add("three", Style);
        var piece = new ListRenderer(list).Layout(Box(65, 24)).SplitRenderer!;
        first.AddChild(new ListItem("late", Style));

        var outcome = Render(65, 1, r => r.Add(piece), height: 220);

        Assert.Null(outcome.Error);
        Assert.Contains("two", outcome.Shown);
        Assert.DoesNotContain("late", outcome.Shown);
    }

    // Its lines are those of the width it was laid out at.
    [Fact]
    public void AListPieceTheCallerAdds_keepsItsWidth()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add("aaaa bbbb cccc dddd", Style).Add("two", Style);
        var piece = new ListRenderer(list).Layout(Box(60, 48)).SplitRenderer!;

        var outcome = Render(200, 1, r => r.Add(piece), height: 220);

        Assert.Null(outcome.Error);
        Assert.DoesNotContain("aaaa bbbb cccc dddd", outcome.Shown);
    }

    [Fact]
    public void AListPieceLaidOutWithTheOtherNestedSetting_isRefusedAsBefore()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(Pairs(), Style);
        var piece = new ListRenderer(list).Layout(Box(65, 36, nested: true)).SplitRenderer!;

        var outcome = Render(65, 1, r => r.Add(piece));

        Assert.Contains("DrawNestedListLevels", Assert.IsType<InvalidOperationException>(outcome.Error).Message);
    }

    // A link in a text placed with 2.3.3's split is described by that split's words. DejaVu at
    // 10pt: two pairs do not fit 27pt, three words of 2.3.3's do.
    [Fact]
    public void ALinkInATextSplitAs233_isDescribedByItsText()
    {
        var document = NewPdf();
        document.Conformance = PdfConformance.PdfUA1;
        document.Tagged = true;
        document.Language = "en-US";
        document.Info.Title = "links";
        var style = new TextStyle
        {
            FontRef = document.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
            FontSize = 10,
            Leading = 12,
            LinkUri = "https://example.org/",
        };
        var renderer = new DocumentRenderer(document, new PdfRectangle(0, 0, 47, 33), new EdgeInsets(10))
        {
            ContinuationLimit = 25,
        };
        renderer.Add(new ParagraphRenderer(new Paragraph(Pairs(), style) { Margins = EdgeInsets.Zero }));

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.True(renderer.SplitProbes > 0, "the paragraph is split as 2.3.3 split it");
        Assert.Equal(20, PageCount(pdf));
        var read = new TaggedLinkSupport(pdf);
        var text = string.Join(" ", Enumerable.Repeat("a", 60));
        Assert.NotEmpty(read.Annotations());
        Assert.All(read.Annotations(), a => Assert.Equal(text, read.Contents(a)));
    }

    // ── What the copy keeps of the element ──────────────────────────────────────────────────────

    [Fact]
    public void ACopiedHeading_keepsItsNumberInTheOutline()
    {
        var renderer = Limited233(NewPdf(), 45);
        renderer.HeadingNumbering = new HeadingNumbering();
        renderer.Add(new HeadingRenderer(new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero }));

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.Equal(2, renderer.SplitProbes);
        var title = Regex.Match(Encoding.Latin1.GetString(pdf), @"/Title \(([^)]*)\)").Groups[1].Value
            .Replace("\0", "", StringComparison.Ordinal);
        Assert.Contains("1 a", title, StringComparison.Ordinal);
    }

    // The lines are counted under the document's settings, which the layout then reads.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ATextUnderADocumentSetting_isCopiedToo(bool nested, bool atPlaces)
    {
        var renderer = Limited233(NewPdf(), nested ? 65 : 45);
        renderer.DrawNestedListLevels = nested;
        renderer.BreakLongWordsAtPlaces = atPlaces;
        if (nested)
        {
            var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
            list.Add(Pairs(), Style);
            renderer.Add(new ListRenderer(list));
        }
        else
        {
            renderer.Add(new ParagraphRenderer(Plain(Pairs())));
        }

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.Equal(20, Regex.Matches(Normalise(pdf), @"\(a a a\) Tj").Count);
    }

    [Fact]
    public void ACopiedList_describesItsMarkerLinkByItsText()
    {
        var document = NewPdf();
        document.Conformance = PdfConformance.PdfUA1;
        document.Tagged = true;
        document.Language = "en-US";
        document.Info.Title = "links";
        var style = new TextStyle
        {
            FontRef = document.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
            FontSize = 10,
            Leading = 12,
            LinkUri = "https://example.org/",
        };
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(Pairs(), style);
        var renderer = Limited233(document, 67);
        renderer.Add(new ListRenderer(list));

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.Equal(2, renderer.SplitProbes);
        var read = new TaggedLinkSupport(pdf);
        var text = string.Join(" ", Enumerable.Repeat("a", 60));
        Assert.NotEmpty(read.Annotations());
        Assert.All(read.Annotations(), a => Assert.Equal(text, read.Contents(a)));
    }

    // The copy of a list names the cause the list itself would have named: here why a list with a
    // third level draws two.
    [Theory]
    [InlineData(false, "the continuation limit chose that layout")]
    [InlineData(true, "the document holds a renderer of yours")]
    public void ACopiedList_namesTheCauseTheListWould(bool holdsACallersRenderer, string cause)
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20, DefaultStyle = Style };
        list.Add(new ListItem(Pairs(), Style).AddChild(new ListItem("b", Style).AddChild(new ListItem("c", Style))));
        var renderer = Limited233(NewPdf(), 85, limit: 14);
        renderer.DrawNestedListLevels = true;
        renderer.Add(new ListRenderer(list));
        if (holdsACallersRenderer) renderer.Add(new Wrapper(new ParagraphRenderer(Plain("a"))));

        PlacementLoopSupport.Render(renderer);

        Assert.Equal(2, renderer.SplitProbes);
        var report = Assert.Single(renderer.Diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn);
        Assert.Contains(cause, report.Message, StringComparison.Ordinal);
    }

    // This split joins the runs "b" and "c " to "bc"; 2.3.3's split, which is drawn, does not.
    [Fact]
    public void ACopiedList_describesItsMarkerLinkByTheWordsOfTheCopy()
    {
        var document = NewPdf();
        document.Conformance = PdfConformance.PdfUA1;
        document.Tagged = true;
        document.Language = "en-US";
        document.Info.Title = "links";
        var style = new TextStyle
        {
            FontRef = document.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
            FontSize = 10,
            Leading = 12,
            LinkUri = "https://example.org/",
        };
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20, DefaultStyle = style };
        list.Add(new ListItem([new TextRun("b", style), new TextRun("c ", style), new TextRun(Pairs(), style)]));
        var renderer = Limited233(document, 67);
        renderer.Add(new ListRenderer(list));

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.Equal(2, renderer.SplitProbes);
        var read = new TaggedLinkSupport(pdf);
        var text = "b c " + string.Join(" ", Enumerable.Repeat("a", 60));
        Assert.NotEmpty(read.Elements("Lbl"));
        Assert.All(read.Annotations(), a => Assert.Equal(text, read.Contents(a)));
    }

    // A list's count is its lines, 30 here, and two more where it has a caption: the second layout is
    // made from the limit that count passes.
    [Theory]
    [InlineData(true, 31, 1)]
    [InlineData(true, 32, 0)]
    [InlineData(false, 31, 0)]
    public void ACaption_addsToTheCountOfAList(bool captioned, int limit, int splitProbes)
    {
        var list = new ListElement(ListStyle.Unordered)
        {
            Margins = EdgeInsets.Zero,
            Indent = 20,
            Caption = captioned ? new Caption("c", Style) : null,
        };
        list.Add(Pairs(), Style);
        var renderer = new DocumentRenderer(NewPdf(), new PdfRectangle(0, 0, 65, 60), new EdgeInsets(10))
        {
            ContinuationLimit = limit,
        };
        renderer.Add(new ListRenderer(list));

        PlacementLoopSupport.Render(renderer);

        Assert.Equal(splitProbes, renderer.SplitProbes);
    }

    [Fact]
    public void ACopiedParagraph_keepsItsLanguage()
    {
        var document = NewPdf();
        document.Tagged = true;
        var renderer = Limited233(document, 45);
        renderer.Add(new ParagraphRenderer(Plain(Pairs())) { ElementLanguage = "nl-NL" });

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.Equal(2, renderer.SplitProbes);
        Assert.True(ClaimReportSupport.HasLangKey(pdf)); // the document has no language
    }

    [Fact]
    public void ACopiedHeading_staysAHeading()
    {
        var document = NewPdf();
        document.Tagged = true;
        var renderer = Limited233(document, 45);
        renderer.Add(new HeadingRenderer(new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero }));

        var pdf = Encoding.Latin1.GetString(PlacementLoopSupport.Render(renderer));

        Assert.Equal(2, renderer.SplitProbes);
        Assert.Matches(@"/S /H1(?![0-9])", pdf);
        Assert.DoesNotMatch(@"/S /P(?![A-Za-z])", pdf);
    }

    private static DocumentRenderer Limited233(PdfDocument document, double width, int limit = 25) =>
        new(document, new PdfRectangle(0, 0, width, 33), new EdgeInsets(10)) { ContinuationLimit = limit };
}
