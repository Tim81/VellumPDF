// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #687: at the continuation limit a paragraph, heading or list item keeps the outcome 2.3.3 gave
/// it, although #562 changed where its words end. One line per page, Helvetica 10, margins 10. The
/// limit is lowered, so that a few lines reach it.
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

    private sealed record Outcome(int Pages, IReadOnlyList<string> Shown, Exception? Error, int Probes);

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
            return new Outcome(PageCount(pdf), [.. shown], null, renderer.ContinuationProbes);
        }
        catch (InvalidOperationException ex)
        {
            return new Outcome(0, [], ex, renderer.ContinuationProbes);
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

    // 2.3.3 saved, main refused: the file is the one 2.3.3's split gives.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextThat233SavedAtTheLimit_isSavedWithIts233Split(string kind)
    {
        var outcome = Render(Width(kind, false), 25, r => AddKind(r, kind, runs: false));

        Assert.Null(outcome.Error);
        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
        Assert.DoesNotContain(outcome.Shown, s => s.Contains('\\', StringComparison.Ordinal));
    }

    // 2.3.3 refused, main saved: refused again.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextThat233RefusedAtTheLimit_isRefused(string kind)
    {
        var outcome = Render(Width(kind, true), 17, r => AddKind(r, kind, runs: true));

        Assert.StartsWith("A single element needed more than 50000 page continuations", outcome.Error?.Message);
    }

    // Both splits save: main's split, as #562 left it.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("heading")]
    [InlineData("heading kept with next")]
    [InlineData("list child")]
    public void ATextThatBothSplitsSave_keepsMainsSplit(string kind)
    {
        var outcome = Render(Width(kind, true), 40, r => AddKind(r, kind, runs: true));

        Assert.Null(outcome.Error);
        Assert.Equal(15, outcome.Shown.Count(s => s.StartsWith("aa aa", StringComparison.Ordinal)));
    }

    [Fact]
    public void AListWhoseEntriesFitAPage_keepsMainsSplitWhereBothSplitsSave()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        for (var i = 0; i < 15; i++) list.Add(new ListItem(RunPairs(2)));

        // A marker takes the default 12pt style, 14.4pt tall, so the content area is 15pt.
        var outcome = Render(66, 40, r => r.Add(new ListRenderer(list)), height: 35);

        Assert.Equal(15, outcome.Pages);
        Assert.Equal(2, outcome.Probes);
    }

    // An entry taller than a page makes the list lay out as it did before two fixes, with no
    // decision to take; above the bound it then splits its words as 2.3.3 did.
    [Theory]
    [InlineData(500, 0)]
    [InlineData(40, 20)]
    public void AListWithAnEntryNoPageHolds_isSplitByTheBound(int limit, int linesAs233)
    {
        var outcome = Render(66, limit, r => AddKind(r, "list item", runs: true));

        Assert.Equal(linesAs233, outcome.Shown.Count(s => s == "a a a"));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATextThatNeitherSplitSaves_isRefused(string kind)
    {
        var outcome = Render(Width(kind, false), 10, r => AddKind(r, kind, runs: false));

        Assert.NotNull(outcome.Error);
    }

    // 2.3.3's split takes 20 pages, which is 19 continuations.
    [Fact]
    public void TheLimit_isExact()
    {
        Assert.Null(Render(45, 19, r => AddKind(r, "paragraph", runs: false)).Error);
        Assert.NotNull(Render(45, 18, r => AddKind(r, "paragraph", runs: false)).Error);
    }

    // A text both versions split alike keeps its outcome: 30 lines are 29 continuations.
    [Theory]
    [InlineData("paragraph", "hard breaks")]
    [InlineData("paragraph", "long word")]
    [InlineData("paragraph", "plain")]
    [InlineData("heading", "hard breaks")]
    [InlineData("list item", "plain")]
    public void ATextBothVersionsSplitAlike_keepsItsOutcome(string kind, string shape)
    {
        var text = shape switch
        {
            "hard breaks" => string.Join("\n", Enumerable.Repeat("a", 30)),
            "long word" => new string('a', 120), // four to a line of 25pt
            _ => string.Join(" ", Enumerable.Repeat("aaaa", 30)),
        };
        Action<DocumentRenderer> add = r =>
        {
            if (kind == "paragraph") r.Add(new ParagraphRenderer(Plain(text)));
            else if (kind == "heading") r.Add(new HeadingRenderer(new Heading(text, Style) { Margins = EdgeInsets.Zero }));
            else
            {
                var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
                list.Add(text, Style);
                r.Add(new ListRenderer(list));
            }
        };
        var width = kind == "list item" ? 65 : 45;

        var saved = Render(width, 29, add);
        var refused = Render(width, 28, add);

        Assert.Null(saved.Error);
        if (kind != "list item") Assert.Equal(0, saved.Probes); // a list also reports for its lines
        Assert.Equal(30, saved.Pages);
        Assert.NotNull(refused.Error);
    }

    // The bound is the characters and the runs, plus two: 30 pairs are 119 characters in one run.
    [Theory]
    [InlineData(122, 0)]
    [InlineData(121, 2)]
    public void ATextAtOrUnderTheBound_isLaidOutOnce(int limit, int probes)
    {
        var outcome = Render(45, limit, r => AddKind(r, "paragraph", runs: false));

        Assert.Equal(30, outcome.Pages);
        Assert.Equal(probes, outcome.Probes);
    }

    [Fact]
    public void TheBound_countsTheCharactersAndTheRuns()
    {
        Assert.Equal(2 + 119 + 1, new ParagraphRenderer(Plain(Pairs())).LineBound);
        Assert.Equal(2 + 90 + 60, new ParagraphRenderer(Runs(RunPairs())).LineBound);
    }

    private sealed class Wrapper(IRenderer inner, int how) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(how switch
            {
                0 => context,
                1 => context.WithArea(context.Area),
                _ => new LayoutContext(context.Area),
            });

            return result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(
                    result.OccupiedArea!.Value,
                    new Wrapper(result.SplitRenderer!, how),
                    new Wrapper(result.OverflowRenderer!, how))
                : result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    // A caller's renderer that holds a text above the bound gets 2.3.3's split, however it passes
    // the context on.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AParagraphARendererOfTheCallersHolds_isSplitAs233AboveTheBound(int how)
    {
        var outcome = Render(45, 25, r => r.Add(new Wrapper(new ParagraphRenderer(Plain(Pairs())), how)));

        Assert.Null(outcome.Error);
        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AHeadingARendererOfTheCallersHolds_isSplitAs233AboveTheBound(int how)
    {
        var heading = new Heading(Pairs(), Style) { Margins = EdgeInsets.Zero };
        var outcome = Render(45, 25, r => r.Add(new Wrapper(new HeadingRenderer(heading), how)));

        Assert.Equal(20, outcome.Shown.Count(s => s == "a a a"));
    }

    [Fact]
    public void AParagraphARendererOfTheCallersHolds_keepsMainsSplitUnderTheBound()
    {
        var outcome = Render(45, 500, r => r.Add(new Wrapper(new ParagraphRenderer(Plain(Pairs())), 0)));

        Assert.Equal(30, outcome.Pages);
    }

    // A list a caller's renderer holds is laid out as its twin, which keeps main's split under the
    // bound and takes 2.3.3's above it.
    [Theory]
    [InlineData(500, 0)]
    [InlineData(25, 20)]
    public void AListARendererOfTheCallersHolds_isSplitByTheBound(int limit, int linesAs233)
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero, Indent = 20 };
        list.Add(Pairs(), Style);

        var outcome = Render(65, limit, r => r.Add(new Wrapper(new ListRenderer(list), 0)));

        Assert.Equal(linesAs233, outcome.Shown.Count(s => s == "a a a"));
    }

    // A text with a tab stop, a line count, a cut at places or a caption could not be laid out by
    // 2.3.3, so there is no verdict of its to keep.
    [Theory]
    [InlineData("tab stops")]
    [InlineData("line counts")]
    public void ATextThat233CouldNotLayOut_keepsMainsVerdict(string member)
    {
        var paragraph = member == "tab stops"
            ? new Paragraph(Pairs(), Style) { Margins = EdgeInsets.Zero, TabStops = [new TabStop(20)] }
            : new Paragraph(Pairs(), Style) { Margins = EdgeInsets.Zero, MinLinesAfterBreak = 2 };

        var outcome = Render(45, 25, r => r.Add(new ParagraphRenderer(paragraph)));

        Assert.NotNull(outcome.Error);
    }

    private static ListElement Captioned(string caption, string item)
    {
        var list = new ListElement(ListStyle.Unordered)
        {
            Margins = EdgeInsets.Zero,
            Indent = 20,
            Caption = new Caption(caption, Style) { Numbered = false, Spacing = 0 },
        };
        list.Add("c", Style);
        list.Add(item, Style);
        return list;
    }

    // Two lines a page: main's 31 lines need 15 continuations and 2.3.3's 21 would need 10.
    [Fact]
    public void AListWithACaption_keepsMainsVerdict()
    {
        var outcome = Render(65, 12, r => r.Add(new ListRenderer(Captioned("c", Pairs()))), height: 45);

        Assert.StartsWith("A single element needed more than 50000 page continuations", outcome.Error?.Message);
    }

    [Fact]
    public void AListWithACaptionThatARendererHolds_keepsMainsSplit()
    {
        var outcome = Render(
            65, 25, r => r.Add(new Wrapper(new ListRenderer(Captioned("c", Pairs())), 0)), height: 45);

        Assert.Null(outcome.Error);
        Assert.DoesNotContain("a a a", outcome.Shown);
    }

    // A caption is a part of its owner, which answers for the split: it keeps main's.
    [Fact]
    public void ALongCaption_keepsMainsSplit()
    {
        var outcome = Render(45, 25, r => r.Add(new ListRenderer(Captioned(Pairs(), "c"))), height: 500);

        Assert.Null(outcome.Error);
        Assert.DoesNotContain("a a a", outcome.Shown);
    }

    [Fact]
    public void AParagraphHeldByARendererAtTheBound_keepsMainsSplit()
    {
        var outcome = Render(45, 122, r => r.Add(new Wrapper(new ParagraphRenderer(Plain(Pairs())), 0)));

        Assert.Equal(30, outcome.Pages);
    }

    // The twin's words are the words 2.3.3 read. The line counts are 2.3.4's page counts for the
    // same text on one-line pages.
    [Theory]
    [InlineData("a\u00A0a a\u00A0a a\u00A0a", 3)]
    [InlineData("a\u2007a\u2007a\u2007a", 2)]
    [InlineData("a\u202Fa\u202Fa\u202Fa", 2)]
    public void TheTwin_splitsAtTheNarrowAndTheFigureSpaceAndNotAtTheNoBreakSpace(string text, int lines)
    {
        var twin = new ParagraphRenderer(Plain(text)).TwinAs233();

        Assert.Equal(lines, twin.LineCountAt(25));
    }

    public static TheoryData<string, string> Refusals => new()
    {
        { "paragraph", "The element is the paragraph that starts \"a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a ...\"" },
        { "heading", "The element is the heading that starts \"a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a ...\"" },
        { "list item", "The element is the list whose first item starts \"a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a a\u2007a ...\"" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void TheRefusal_namesTheElement(string kind, string sentence)
    {
        var outcome = Render(Width(kind, false), 10, r => AddKind(r, kind, runs: false));

        Assert.Equal(
            "A single element needed more than 50000 page continuations, so its layout is not converging. "
            + "Either an overflow renderer never advances, or the element genuinely spans more pages than one "
            + "element may and should be split into several, or its height sits within a rounding error of the "
            + "content area, so pagination refuses and accepts it by turns. " + sentence + "; correct it in a new document.",
            outcome.Error!.Message);
    }
}
