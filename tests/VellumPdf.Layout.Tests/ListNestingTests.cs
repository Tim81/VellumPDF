// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// List items nest to <see cref="ListItem.MaxNestingDepth"/> levels (#483), and a nested marker is
/// one the item's font encodes (#545). Every row reads the drawn text and its position back from
/// the content stream, so a level that is built and not drawn, or drawn at the wrong indent, fails.
/// </summary>
public sealed class ListNestingTests
{
    private const double Margin = 10;
    private const double Indent = 20;

    private static readonly TextStyle Nine = new() { FontRef = Standard14.Helvetica, FontSize = 9 };

    private static readonly string DejaVu = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    // A page wide enough that a chain of ListItem.MaxNestingDepth levels at 20 points an indent fits.
    private static Document NewDoc(double width = 2400, double height = 800, bool every = true) => new()
    {
        PageSize = new PdfRectangle(0, 0, width, height),
        Margins = new EdgeInsets(Margin),
        DrawNestedListLevels = every,
    };

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static List<ContentStreamReadback.TextPlacement> Shown(byte[] pdf) =>
        ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf));

    /// <summary>A chain of <paramref name="levels"/> items, each the only child of the one above.</summary>
    private static ListItem Chain(int levels, TextStyle? style = null)
    {
        ListItem? below = null;
        for (var level = levels - 1; level >= 0; level--)
        {
            var item = new ListItem($"L{level:00}", style);
            if (below is not null) item.AddChild(below);
            below = item;
        }

        return below!;
    }

    private static ListElement Single(ListItem top, ListStyle style = ListStyle.OrderedDecimal, double indent = Indent) =>
        new(style, [top]) { DefaultStyle = Nine, Indent = indent };

    private static IEnumerable<LayoutDiagnostic> Of(Document doc, LayoutDiagnosticCode code) =>
        doc.Diagnostics.Where(d => d.Code == code);

    private sealed class CallerRenderer : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area.WithHeight(1));

        public void Draw(DrawContext ctx)
        {
        }
    }


    // ── The setting ──────────────────────────────────────────────────────────

    [Fact]
    public void WithTheSettingOff_aListDrawsTwoLevels_andReportsTheRestOnce()
    {
        using var doc = NewDoc(every: false);
        doc.Add(Single(Chain(5)));

        var shown = Shown(Save(doc));

        Assert.Equal(["L00", "L01"], shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("DrawNestedListLevels", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithTheSettingOff_aLoopAndAChainPastTheBound_areNotReadAndSave()
    {
        var loop = new ListItem("alpha");
        loop.AddChild(loop);
        using var doc = NewDoc(every: false);
        doc.Add(Single(loop));
        doc.Add(Single(Chain(ListItem.MaxNestingDepth + 50)));

        Save(doc);

        Assert.All(doc.Diagnostics, d => Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, d.Code));
    }

    [Fact]
    public void WithTheSettingOff_aListWithTwoLevelsReportsNothing()
    {
        using var doc = NewDoc(every: false);
        doc.Add(Single(Chain(2)));

        Save(doc);

        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void WithTheSettingOff_strictModeRefusesAListThatHoldsMoreLevels()
    {
        using var doc = NewDoc(every: false);
        doc.StrictDiagnostics = true;
        doc.Add(Single(Chain(3)));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListLevelsNotDrawn), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSettingIsCopiedByWithArea()
    {
        var context = new LayoutContext(new LayoutBox(0, 0, 100, 100)) { DrawNestedListLevels = true };

        Assert.True(context.WithArea(new LayoutBox(0, 0, 50, 50)).DrawNestedListLevels);
        Assert.False(new LayoutContext(new LayoutBox(0, 0, 100, 100)).WithArea(new LayoutBox(0, 0, 50, 50)).DrawNestedListLevels);
    }

    [Fact]
    public void AListRenderer_laidOutUnderTheOtherValueInOneSave_isRefused()
    {
        var renderer = new ListRenderer(Single(Chain(3)));
        var area = new LayoutBox(0, 0, 400, 400);
        using var pdf = new PdfDocument();
        var run = ListLayoutRun.Begin(pdf, out var previous);
        try
        {
            renderer.Layout(new LayoutContext(area) { DrawNestedListLevels = true });

            var ex = Assert.Throws<InvalidOperationException>(() => renderer.Layout(new LayoutContext(area)));
            Assert.Contains("DrawNestedListLevels", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            ListLayoutRun.End(previous);
        }

        _ = run;
    }

    // ── Refusals with every level drawn ──────────────────────────────────────

    [Fact]
    public void AChainOneLevelPastTheBound_isRefused_namingTheItemAndItsLevel()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth + 1)));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("\"L100\" at level 101", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AChainOfExactlyTheBound_isDrawn()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth)));

        Assert.Equal(ListItem.MaxNestingDepth, Shown(Save(doc)).Count(p => p.Text.StartsWith('L')));
    }

    [Fact]
    public void ASelfLoop_isRefused_namingTheItem()
    {
        var alpha = new ListItem("alpha");
        alpha.AddChild(alpha);
        using var doc = NewDoc();
        doc.Add(Single(alpha));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("\"alpha\" at level 3", ex.Message, StringComparison.Ordinal);
        Assert.Contains("its own ancestor", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALoopOfTwo_isRefused()
    {
        var alpha = new ListItem("alpha");
        var bravo = new ListItem("bravo");
        alpha.AddChild(bravo);
        bravo.AddChild(alpha);
        using var doc = NewDoc();
        doc.Add(Single(alpha));

        Assert.Contains("its own ancestor", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoreItemsBelowTheSecondLevelThanAListDraws_areRefused()
    {
        var middle = new ListItem("middle");
        for (var i = 0; i < ListRenderer.MaxItemsBelowSecondLevel + 1; i++) middle.AddChild(new ListItem("c"));
        using var doc = NewDoc();
        doc.Add(Single(new ListItem("top").AddChild(new ListItem("S").AddChild(middle))));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("items a list draws below its second level", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddChild_takesAnyChain_andAnyLoop_andThrowsNothing()
    {
        var loop = new ListItem("loop");
        loop.AddChild(loop);

        Assert.Single(Chain(ListItem.MaxNestingDepth + 50).Children!);
        Assert.Same(loop, Assert.Single(loop.Children!));
    }

    [Fact]
    public void ANullTextBelowTheSecondLevel_isRefused_asItIsAtTheSecond()
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(new ListItem(null!), depth: 2)));

        var ex = Assert.Throws<ArgumentNullException>(() => Save(doc));

        Assert.Equal("text", ex.ParamName);
    }

    [Fact]
    public void ANullChildBelowTheSecondLevel_isRefused_asItIsAtTheFirst()
    {
        var third = new ListItem("third").AddChild(null!);
        using var doc = NewDoc();
        doc.Add(Single(new ListItem("first").AddChild(new ListItem("second").AddChild(third))));

        var ex = Assert.Throws<ArgumentNullException>(() => Save(doc));

        Assert.Equal("child", ex.ParamName);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public void AFaultBelowTheSecondLevel_isRefusedWithTheExceptionTheSecondLevelGets(string fault)
    {
        Exception AtDepth(int depth)
        {
            using var doc = NewDoc();
            doc.Add(Single(Defective(FaultyItem(fault, doc), depth)));
            return Record.Exception(() => Save(doc))!;
        }

        var second = AtDepth(1);
        var third = AtDepth(2);

        Assert.NotNull(second);
        if (fault == "font")
        {
            // A font the document cannot draw makes every list its twin, which draws two levels: the
            // item at the third is not drawn, so nothing is raised for it, and the twin says so.
            Assert.Null(third);
            return;
        }

        Assert.IsType(second.GetType(), third);
    }

    [Fact]
    public void AFontTheDocumentCannotDrawBelowTheSecondLevel_laysEveryListOutAsItsTwin_andReportsIt()
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(FaultyItem("font", doc), depth: 2)));

        Save(doc);

        var report = Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListLevelsNotDrawn));
        Assert.Contains("font", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndentSoNegativeThatADeepLevelOverflows_isRefusedAtTheLevelThatOverflows()
    {
        using var doc = NewDoc(width: 400, height: 400);
        doc.Add(Single(Chain(3), indent: -1e308));

        Assert.IsType<ArgumentException>(Assert.Throws<ArgumentException>(() => Save(doc)));
    }

    [Fact]
    public void AClampedEntryBelowTheSecondLevel_isCountedLikeTheOthers()
    {
        using var doc = NewDoc(width: 200, height: 200);
        doc.Add(Single(new ListItem("parent").AddChild(new ListItem("child").AddChild("zdeep clamped text")), indent: 60));

        Save(doc);

        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.ListIndentClamped)).Count);
    }

    [Fact]
    public void TheSizeTheDocumentReadsOfAList_countsEveryLevelWhenTheyAreDrawn_andTwoWhenNot()
    {
        var list = new ListElement(ListStyle.Unordered, [
            new ListItem("aaaa").AddChild(new ListItem("bb").AddChild("cccccc").AddChild("")),
            new ListItem("d")]);
        var on = new DocumentRenderer(new PdfDocument()) { DrawNestedListLevels = true };
        var off = new DocumentRenderer(new PdfDocument());

        // 2 for the element, then each item adds its characters, and one for an empty item.
        Assert.Equal(2 + 4 + 2 + 6 + 1 + 1, on.ContinuationBoundOf(new ListRenderer(list)));
        Assert.Equal(2 + 4 + 2 + 1, off.ContinuationBoundOf(new ListRenderer(list)));
    }

    // ── Anchors, references and the plan ─────────────────────────────────────

    private static readonly TextStyle LinkToDeep = new() { FontRef = Standard14.Helvetica, FontSize = 9, LinkAnchor = "deep" };

    [Fact]
    public void AnAnchorBelowTheSecondLevel_ofAListLaidOutAsItsTwin_isRefusedAfterTheLayout_asWithTheSettingOff()
    {
        string Refusal(bool setting)
        {
            using var doc = NewDoc(every: setting);
            doc.Add(Single(new ListItem("top").AddChild(new ListItem("child").AddChild(new ListItem("deep") { Anchor = "deep" }))));
            doc.Add(new CallerRenderer());
            return Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
        }

        var on = Refusal(true);

        Assert.Contains("never placed", on, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", on, StringComparison.Ordinal);
        Assert.Equal(Refusal(false), on);
    }

    [Fact]
    public void ALinkToAnAnchorBelowTheSecondLevel_ofAListLaidOutAsItsTwin_isRefusedBeforeTheLayout_asWithTheSettingOff()
    {
        string Refusal(bool setting)
        {
            using var doc = NewDoc(every: setting);
            doc.Add(Single(new ListItem("top").AddChild(new ListItem("child").AddChild(new ListItem("deep") { Anchor = "deep" }))));
            doc.Add(new Paragraph("see", LinkToDeep));
            doc.Add(new CallerRenderer());
            var message = Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
            Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
            return message;
        }

        var on = Refusal(true);

        Assert.Contains("Nothing has been laid out", on, StringComparison.Ordinal);
        Assert.Equal(Refusal(false), on);
    }

    // What main refuses in the items of a list, it refuses with the setting on in every list, a twin
    // included, whatever lies before the item in reading order: a loop, a chain past the bound and a
    // list of more than the items a list draws leave the rest of it as main reads it.
    public static TheoryData<string, string, bool> PastWhatAListCannotDraw()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var shape in new[] { "loop", "chain", "cap" })
            foreach (var payload in new[] { "anchor", "both links", "missing link", "reference to nowhere" })
                foreach (var pastFirst in new[] { false, true })
                    data.Add(shape, payload, pastFirst);
        return data;
    }

    [Theory]
    [MemberData(nameof(PastWhatAListCannotDraw))]
    public void WhatMainRefusesPastALoopAChainOrTheCap_isRefusedInATwin_withTheSettingOn(string shape, string payload, bool pastFirst)
    {
        string Outcome(bool setting)
        {
            var past = payload switch
            {
                "anchor" => new ListItem("past") { Anchor = "a" },
                "both links" => new ListItem("past", new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, LinkUri = "https://example.org/", LinkAnchor = "a" }),
                "missing link" => new ListItem("past", new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, LinkAnchor = "nowhere" }),
                _ => new ListItem([new TextRun("see ", Nine), TextRun.PageReference("nowhere", Nine)]),
            };
            var holder = new ListItem("holder");
            if (pastFirst) holder.AddChild(past);
            switch (shape)
            {
                case "loop":
                    var lp = new ListItem("lp");
                    lp.AddChild(lp);
                    holder.AddChild(lp);
                    break;
                case "chain":
                    holder.AddChild(Chain(ListItem.MaxNestingDepth + 2));
                    break;
                default:
                    for (var i = 0; i < ListRenderer.MaxItemsBelowSecondLevel + 1; i++) holder.AddChild(new ListItem("w"));
                    break;
            }

            if (!pastFirst) holder.AddChild(past);
            using var doc = NewDoc(every: setting);
            doc.Add(Single(new ListItem("top").AddChild(new ListItem("second").AddChild(holder))));
            doc.Add(new CallerRenderer());
            var ex = Record.Exception(() => Save(doc));
            return ex is null ? "saved" : ex.GetType().Name + ": " + ex.Message;
        }

        var off = Outcome(false);

        Assert.StartsWith("InvalidOperationException", off, StringComparison.Ordinal);
        Assert.Equal(off, Outcome(true));
    }

    // ── The twin is decided before anything below the second level is refused ───

    private static ListItem Fault(string kind) => kind switch
    {
        "nan" => new ListItem("nan", new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN }),
        "colour" => new ListItem("colour", new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, Color = new ColorRgb(0, 0, double.NaN) }),
        "null text" => new ListItem(null!),
        _ => LoopItem(),
    };

    private static ListItem LoopItem()
    {
        var item = new ListItem("loop");
        item.AddChild(item);
        return item;
    }

    private static ListItem BigEntry()
    {
        var huge = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 500 };
        return new ListItem([new TextRun("big", huge)]) { Style = Nine };
    }

    private static (string Outcome, IReadOnlyList<LayoutDiagnostic> Diagnostics) SaveRenderer(
        Action<DocumentRenderer> add, double width = 300, double height = 300, int? limit = null, bool every = true)
    {
        var pdf = new PdfDocument();
        var area = new PdfRectangle(0, 0, width, height);
        var renderer = limit is { } l
            ? new DocumentRenderer(pdf, area, new EdgeInsets(10)) { DrawNestedListLevels = every, ContinuationLimit = l }
            : new DocumentRenderer(pdf, area, new EdgeInsets(10)) { DrawNestedListLevels = every };
        add(renderer);
        try
        {
            using var ms = new MemoryStream();
            renderer.Render(ms);
            return ("saved", renderer.Diagnostics);
        }
        catch (Exception ex)
        {
            return (ex.GetType().Name + ": " + ex.Message, renderer.Diagnostics);
        }
    }

    private static ListRenderer ListOf(params ListItem[] tops) =>
        new(new ListElement(ListStyle.OrderedDecimal, tops) { DefaultStyle = Nine, Indent = 10 });

    private static ListItem Held(params ListItem[] deep)
    {
        var child = new ListItem("child");
        foreach (var d in deep) child.AddChild(d);
        return new ListItem("parent").AddChild(child);
    }

    [Theory]
    [InlineData("nan")]
    [InlineData("colour")]
    [InlineData("null text")]
    [InlineData("loop")]
    public void AFaultInAnotherTopItem_doesNotStopTheContinuationLimitFromChoosingTheTwin(string kind)
    {
        // 400 lines of 12 points on pages of 60 points are about 80 continuations, past the limit of 60.
        var many = Enumerable.Range(0, 400).Select(i => new ListItem("deep " + i, Nine)).ToArray();
        foreach (var faultFirst in new[] { true, false })
        {
            var (outcome, diagnostics) = SaveRenderer(
                r =>
                {
                    var tops = faultFirst ? new[] { Held(Fault(kind)), Held(many) } : new[] { Held(many), Held(Fault(kind)) };
                    r.Add(ListOf(tops));
                },
                width: 200, height: 80, limit: 60);

            Assert.True(outcome == "saved", $"{kind}, fault first {faultFirst}: {outcome}");
            Assert.Contains("continuation limit", Assert.Single(diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("nan")]
    [InlineData("colour")]
    [InlineData("null text")]
    [InlineData("loop")]
    public void AnEntryBelowTheSecondLevelThatFitsNoPage_makesTheListItsTwin_whereverTheFaultSits(string kind)
    {
        foreach (var order in new[] { "fault in the first top item", "fault in the last", "one item, fault first", "one item, entry first" })
        {
            var (outcome, diagnostics) = SaveRenderer(r =>
            {
                var tops = order switch
                {
                    "fault in the first top item" => new[] { Held(Fault(kind)), Held(BigEntry()) },
                    "fault in the last" => new[] { Held(BigEntry()), Held(Fault(kind)) },
                    "one item, fault first" => new[] { Held(Fault(kind), BigEntry()) },
                    _ => new[] { Held(BigEntry(), Fault(kind)) },
                };
                r.Add(ListOf(tops));
            });

            Assert.True(outcome == "saved", $"{kind}, {order}: {outcome}");
            Assert.Contains("fits no page", Assert.Single(diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnEntryBelowTheSecondLevelThatFitsNoPage_makesTheListItsTwin_withNoFaultAtAll()
    {
        var (outcome, diagnostics) = SaveRenderer(r => r.Add(ListOf(Held(BigEntry()))));

        Assert.Equal("saved", outcome);
        Assert.Contains("fits no page", Assert.Single(diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeepFault_isStillRefused_whenNothingMakesTheListItsTwin()
    {
        foreach (var kind in new[] { "nan", "colour", "null text", "loop" })
        {
            var (outcome, _) = SaveRenderer(r => r.Add(ListOf(Held(Fault(kind)), Held(new ListItem("fine", Nine)))));

            Assert.StartsWith(kind == "null text" ? "ArgumentNullException" : "InvalidOperationException", outcome, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WhatTheLimitDecidesWithTheLayerOnItsOwn_isReportedWithItsReason()
    {
        var many = Enumerable.Range(0, 400).Select(i => new ListItem("deep " + i, Nine)).ToArray();

        var (outcome, diagnostics) = SaveRenderer(r => r.Add(ListOf(Held(many))), width: 200, height: 80, limit: 60);

        Assert.Equal("saved", outcome);
        Assert.Contains("continuation limit chose", Assert.Single(diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReasonOfATwin_tellsAHeldListFromADocumentThatHoldsARenderer()
    {
        using var held = NewDoc();
        held.Add(new Holder(new ListRenderer(Single(Chain(4))), withArea: true, plainContext: false));
        Save(held);
        using var wide = NewDoc();
        wide.Add(Single(Chain(4)));
        wide.Add(new CallerRenderer());
        Save(wide);

        Assert.Contains("lays the list out", Assert.Single(Of(held, LayoutDiagnosticCode.NestedListLevelsNotDrawn)).Message, StringComparison.Ordinal);
        Assert.Contains("the document holds a renderer of yours", Assert.Single(Of(wide, LayoutDiagnosticCode.NestedListLevelsNotDrawn)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void ADeepEntryBeforeAnEntryNoPageHolds_doesNotMoveWhichEntryTheTwinReports(int deepBefore)
    {
        // Entries after the unplaceable one are there so that a wrong index marks a sound entry.
        var second = new ListItem("m0", Nine);
        for (var k = 0; k < deepBefore; k++) second.AddChild(new ListItem("d" + k, Nine));
        var items = new List<ListItem> { new ListItem("t0", Nine).AddChild(second), BigEntry() };
        for (var k = 0; k < 6; k++) items.Add(new ListItem("tail" + k, Nine));
        using var doc = NewDoc(width: 400, height: 200);
        doc.Add(new ListElement(ListStyle.Unordered, items) { DefaultStyle = Nine, Indent = Indent });

        Save(doc);

        var dropped = Of(doc, LayoutDiagnosticCode.ListEntryPartDropped);
        Assert.Equal(1, Assert.Single(dropped).Count);
    }

    // ── A list that becomes its twin during the layout (ListItem.Anchor) ─────────

    private static void SharedDeepAnchor(bool linked, out ListItem top)
    {
        // Linked: one anchored third-level item for a link to name. Not linked: the same item
        // twice under one parent, which a list drawing every level draws twice.
        var anchored = new ListItem("x") { Anchor = linked ? "deep" : "g" };
        var middle = new ListItem("m").AddChild(anchored);
        if (!linked) middle.AddChild(anchored);
        top = new ListItem("t").AddChild(middle);
    }

    // The list is made its twin during the layout, by an entry no page holds at level 1, 2 or 3,
    // or by the continuation limit; the document cannot know it before the layout.
    public static TheoryData<string> BecomesATwinDuringTheLayout() =>
        ["a top item no page holds", "a second-level item no page holds", "a third-level item no page holds", "the continuation limit"];

    private static (string Outcome, string Retry) TwinDuringLayout(string how, bool linked, bool setting)
    {
        SharedDeepAnchor(linked, out var top);
        var items = new List<ListItem> { top };
        var many = Enumerable.Range(0, 400).Select(i => new ListItem("deep " + i, Nine)).ToArray();
        switch (how)
        {
            case "a top item no page holds": items.Add(BigEntry()); break;
            case "a second-level item no page holds": top.AddChild(BigEntry()); break;
            case "a third-level item no page holds": top.Children![0].AddChild(BigEntry()); break;
            default: foreach (var m in many) top.Children![0].AddChild(m); break;
        }

        var link = new Paragraph("see", LinkToDeep);
        if (how == "the continuation limit")
        {
            var (o, _) = SaveRenderer(
                r =>
                {
                    if (linked) r.Add(new ParagraphRenderer(link));
                    r.Add(new ListRenderer(new ListElement(ListStyle.OrderedDecimal, items) { DefaultStyle = Nine, Indent = 10 }));
                },
                width: 200, height: 80, limit: 60, every: setting);
            return (o, "");
        }

        using var doc = NewDoc(width: 300, height: 300, every: setting);
        if (linked) doc.Add(link);
        doc.Add(new ListElement(ListStyle.OrderedDecimal, items) { DefaultStyle = Nine, Indent = 10 });
        string Attempt()
        {
            var ex = Record.Exception(() => Save(doc));
            return ex is null ? "saved" : ex.GetType().Name + ": " + ex.Message;
        }

        return (Attempt(), Attempt());
    }

    [Theory]
    [MemberData(nameof(BecomesATwinDuringTheLayout))]
    public void AnAnchorAListWouldDrawTwice_inAListThatBecomesItsTwinDuringTheLayout_isRefused(string how)
    {
        var (off, offRetry) = TwinDuringLayout(how, linked: false, setting: false);
        var (on, onRetry) = TwinDuringLayout(how, linked: false, setting: true);

        // Off the list is its twin and the anchor is never placed, after the layout, so the
        // document is spent; on it is refused before the layout as held by two elements.
        Assert.Contains("never placed", off, StringComparison.Ordinal);
        Assert.Contains("held by two elements", on, StringComparison.Ordinal);
        if (how != "the continuation limit")
        {
            Assert.Contains("cannot be saved again", offRetry, StringComparison.Ordinal);
            Assert.Contains("held by two elements", onRetry, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(BecomesATwinDuringTheLayout))]
    public void ALinkToADeepAnchor_inAListThatBecomesItsTwinDuringTheLayout_isRefused(string how)
    {
        var (off, offRetry) = TwinDuringLayout(how, linked: true, setting: false);
        var (on, onRetry) = TwinDuringLayout(how, linked: true, setting: true);

        // Off the link is refused before the layout, with nothing laid out; on the document can
        // only learn the list is its twin from the layout, so the anchor is never placed and a
        // second save is refused.
        Assert.Contains("Nothing has been laid out", off, StringComparison.Ordinal);
        Assert.Contains("never placed", on, StringComparison.Ordinal);
        if (how != "the continuation limit")
        {
            Assert.Contains("Nothing has been laid out", offRetry, StringComparison.Ordinal);
            Assert.Contains("cannot be saved again", onRetry, StringComparison.Ordinal);
        }
    }

    // The first fault is the one named, whatever sits after it.
    [Fact]
    public void WhenTwoDeepItemsAreRefused_theFirstInReadingOrderIsNamed()
    {
        ListItem NullChild()
        {
            var item = new ListItem("nc");
            item.AddChild(null!);
            return item;
        }

        string Named(params ListItem[] deep)
        {
            var (outcome, _) = SaveRenderer(r => r.Add(ListOf(Held(deep))));
            return outcome;
        }

        string NamedAcrossTops(ListItem first, ListItem second)
        {
            var (outcome, _) = SaveRenderer(r => r.Add(ListOf(Held(first), Held(second))));
            return outcome;
        }

        Assert.Contains("text", Named(new ListItem(null!), NullChild()), StringComparison.Ordinal);
        Assert.Contains("child", Named(NullChild(), new ListItem(null!)), StringComparison.Ordinal);
        Assert.Contains("text", NamedAcrossTops(new ListItem(null!), NullChild()), StringComparison.Ordinal);
        Assert.Contains("child", NamedAcrossTops(NullChild(), new ListItem(null!)), StringComparison.Ordinal);

        // Two loops under one item: the first is named, which only the walk's own record shows.
        ListItem Loop(string text)
        {
            var item = new ListItem(text);
            item.AddChild(item);
            return item;
        }

        var loops = Named(Loop("loopA"), Loop("loopB"));
        Assert.Contains("loopA", loops, StringComparison.Ordinal);
        Assert.DoesNotContain("loopB", loops, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnchoredDeepItemTwoListsShare_isRefusedAsHeldByTwoElements()
    {
        var shared = new ListItem("shared") { Anchor = "g" };
        using var doc = NewDoc();
        doc.Add(Single(new ListItem("a").AddChild(new ListItem("b").AddChild(shared))));
        doc.Add(Single(new ListItem("c").AddChild(new ListItem("d").AddChild(shared))));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("held by two elements", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnchoredItemBelowTheDepthBound_isNotCountedTwice_beforeTheLayout()
    {
        // The shared item is at level 101, which no list draws, so the layout refuses the chain
        // and the document does not name the anchor.
        var shared = new ListItem("shared") { Anchor = "g" };
        ListItem tail = shared;
        for (var level = ListItem.MaxNestingDepth; level >= 3; level--) tail = new ListItem("c" + level).AddChild(tail);
        var top = new ListItem("top").AddChild(new ListItem("m1").AddChild(tail)).AddChild(new ListItem("m2").AddChild(tail));
        using var doc = NewDoc();
        doc.Add(Single(top));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.DoesNotContain("held by two elements", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnchoredItemAListDrawsTwiceAtTheDepthBound_isRefusedBeforeTheLayout()
    {
        // The shared item is at level 100, the last a list draws: both paths to it are counted.
        var shared = new ListItem("shared") { Anchor = "g" };
        ListItem tail = shared;
        for (var level = ListItem.MaxNestingDepth - 1; level >= 3; level--) tail = new ListItem("c" + level).AddChild(tail);
        var top = new ListItem("top").AddChild(new ListItem("m1").AddChild(tail)).AddChild(new ListItem("m2").AddChild(tail));
        using var doc = NewDoc();
        doc.Add(Single(top));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("held by two elements", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);
    }

    // A page reference in an item below the second level prints a label, and the width of the label
    // can move its target across a page boundary, so the pagination cycles. The same shape at the
    // first level is refused with or without the setting. With the setting off the item is not drawn
    // and the document saves, as it did; with it on the save is refused, naming the reference.
    private static Document ReferenceCycle(bool every)
    {
        var doc = NewDoc(width: 300, height: 300, every: every);
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman);
        for (var i = 0; i < 195; i++) doc.Add(new Paragraph("f" + i, Nine) { Margins = EdgeInsets.Zero });
        var runs = new List<TextRun>
        {
            new(string.Join(" ", Enumerable.Repeat("ww", 31)) + " lll ", Nine), TextRun.PageReference("t", Nine),
        };
        var item = new ListItem(runs) { Style = Nine };
        var top = new ListItem("top", Nine).AddChild(new ListItem("mid", Nine).AddChild(item));
        doc.Add(new ListElement(ListStyle.Unordered, [top]) { DefaultStyle = Nine, Indent = 10 });
        doc.Add(new Paragraph("TARGET", Nine) { Anchor = "t", Margins = EdgeInsets.Zero });
        return doc;
    }

    [Fact]
    public void APageReferenceBelowTheSecondLevel_thatMakesThePaginationCycle_saves_whenTheyAreNotDrawn()
    {
        using var doc = ReferenceCycle(every: false);

        Assert.Contains("TARGET", Shown(Save(doc)).Select(p => p.Text));
        Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, Assert.Single(doc.Diagnostics).Code);
    }

    [Fact]
    public void APageReferenceBelowTheSecondLevel_thatMakesThePaginationCycle_isRefused_whenTheyAreDrawn()
    {
        using var doc = ReferenceCycle(every: true);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("Pagination did not settle", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'t'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemWithAnAnchor_thatAListDrawsTwice_isRefusedBeforeLayout_whenEveryLevelIsDrawn()
    {
        var shared = new ListItem("shared") { Anchor = "g" };
        var top = new ListItem("top").AddChild(new ListItem("m1").AddChild(shared)).AddChild(new ListItem("m2").AddChild(shared));
        using var doc = NewDoc();
        doc.Add(Single(top));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("held by two elements", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePathsToAnItemWithAnAnchor_areCountedUpToWhatAListDraws()
    {
        // 2^14 paths through a chain of diamonds are refused at the first repeat, long before the
        // number of paths matters.
        var anchored = new ListItem("end") { Anchor = "g" };
        var next = anchored;
        for (var d = 0; d < 14; d++)
        {
            var l = new ListItem("l" + d).AddChild(next);
            var r = new ListItem("r" + d).AddChild(next);
            next = new ListItem("t" + d).AddChild(l).AddChild(r);
        }

        using var doc = NewDoc();
        doc.Add(Single(next));

        Assert.Contains("held by two elements", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
    }

    // ── The gutter of a level below the second ───────────────────────────────

    [Fact]
    public void AWideMarkerBelowTheSecondLevel_pushesItsTextPastItsRightEdge()
    {
        var parent = new ListItem("mid");
        for (var i = 0; i < 28; i++) parent.AddChild(new ListItem("q" + i));
        using var doc = NewDoc();
        doc.Add(new ListElement(ListStyle.OrderedRoman, [new ListItem("top").AddChild(parent)]) { DefaultStyle = Nine, Indent = 10 });

        var shown = Shown(Save(doc));

        // "xxviii." is the 28th marker, "i." the first, both at level 3: the marker starts two
        // indents in, and the text at three indents, or at the marker's right edge when that is
        // further.
        var wide = shown.IndexOf(shown.First(p => p.Text == "xxviii."));
        var narrow = shown.IndexOf(shown.First(p => p.Text == "i." && p.X > 25));
        Assert.Equal("q27", shown[wide + 1].Text);
        Assert.Equal(shown[wide].X + Nine.MeasureString("xxviii."), shown[wide + 1].X, precision: 2);
        Assert.Equal(Margin + (3 * 10), shown[narrow + 1].X, precision: 2);
    }

    // ── Depth ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(ListItem.MaxNestingDepth)]
    public void AChain_drawsEveryLevelOnce_inOrder_atItsMarkerAndTextIndent(int levels)
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(levels)));

        var shown = Shown(Save(doc));

        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        var markers = shown.Where(p => p.Text == "1.").ToList();
        Assert.Equal(Enumerable.Range(0, levels).Select(l => $"L{l:00}"), labels.Select(p => p.Text));
        Assert.Equal(levels, markers.Count);
        for (var level = 0; level < levels; level++)
        {
            // Level n + 1 starts its marker n indents in and its text one indent further.
            Assert.Equal(Margin + (level * Indent), markers[level].X, precision: 3);
            Assert.Equal(Margin + ((level + 1) * Indent), labels[level].X, precision: 3);
            Assert.Equal(markers[level].Y, labels[level].Y, precision: 3);
        }
    }

    [Fact]
    public void AChain_atTheBound_isCountedLevelByLevel()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(ListItem.MaxNestingDepth)));

        var shown = Shown(Save(doc));

        // 100 lines of 10.8 points do not fit the 780 points of the page: the chain runs over two.
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        Assert.Equal(ListItem.MaxNestingDepth, labels.Count);
        Assert.Contains(Enumerable.Range(1, labels.Count - 1), i => labels[i].Y > labels[i - 1].Y);
        Assert.Empty(doc.Diagnostics);
    }

    // ── The bound ────────────────────────────────────────────────────────────

    [Fact]
    public void AddChild_takesAnyChain_andAnyLoop_asItAlwaysDid()
    {
        var chain = Chain(ListItem.MaxNestingDepth + 50);
        var loop = new ListItem("loop");
        loop.AddChild(loop);

        Assert.Single(chain.Children!);
        Assert.Same(loop, Assert.Single(loop.Children!));
    }

    [Fact]
    public void ALoopThatTheTwinWalks_endsToo()
    {
        var a = new ListItem("alpha");
        var b = new ListItem("bravo");
        var c = new ListItem("charlie");
        a.AddChild(b);
        b.AddChild(c);
        c.AddChild(a);
        using var doc = NewDoc();
        doc.Add(Single(a));
        doc.Add(new CallerRenderer());

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped && d.Count > 1);
    }

    [Fact]
    public void AnItemUnderTwoParents_isDrawnUnderEach()
    {
        var shared = new ListItem("shared").AddChild("below");
        var a = new ListItem("alpha").AddChild(shared);
        var b = new ListItem("bravo").AddChild(shared);
        using var doc = NewDoc();
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [a, b]) { DefaultStyle = Nine });

        var texts = Shown(Save(doc)).Select(p => p.Text).Where(t => t.Length > 1 && char.IsLetter(t[0])).ToList();

        Assert.Equal(["alpha", "shared", "below", "bravo", "shared", "below"], texts);
    }

    // ── Markers ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ListStyle.OrderedDecimal, "1.", "2.")]
    [InlineData(ListStyle.OrderedAlpha, "a.", "b.")]
    [InlineData(ListStyle.OrderedRoman, "i.", "ii.")]
    public void AnOrderedList_marksEveryLevelWithItsOwnStyle_restartingUnderEachParent(ListStyle style, string first, string second)
    {
        // P1 holds C1 (holding G1 and G2) and C2 (holding G3); P2 follows.
        var c1 = new ListItem("C1").AddChild("G1").AddChild("G2");
        var c2 = new ListItem("C2").AddChild("G3");
        var p1 = new ListItem("P1").AddChild(c1).AddChild(c2);
        var p2 = new ListItem("P2");
        using var doc = NewDoc();
        doc.Add(new ListElement(style, [p1, p2]) { DefaultStyle = Nine });

        var shown = Shown(Save(doc));

        var order = new[] { "P1", "C1", "G1", "G2", "C2", "G3", "P2" };
        var texts = shown.Select(p => p.Text).ToList();
        var markers = new List<string>();
        foreach (var name in order)
        {
            var at = texts.IndexOf(name);
            Assert.True(at > 0, name);
            markers.Add(texts[at - 1]);
        }

        Assert.Equal([first, first, first, second, second, first, second], markers);
    }

    [Fact]
    public void AnUnorderedList_cyclesBulletWhiteBulletAndSquareByLevel_inAStandard14Font()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(7), ListStyle.Unordered));

        var shown = Shown(Save(doc));

        // WinAnsiEncoding has the bullet (0x95) and the en dash (0x96), and neither the white
        // bullet nor the black small square, which give way to the en dash and the bullet.
        var markers = shown.Where(p => !p.Text.StartsWith('L')).Select(p => p.Text).ToList();
        Assert.Equal(["\u0095", "\u0096", "\u0095", "\u0095", "\u0096", "\u0095", "\u0095"], markers);
        Assert.Empty(doc.TextEncodingWarnings);
        Assert.Empty(doc.Diagnostics);
    }

    public static TheoryData<Standard14> TheStandard14FontsThatUseWinAnsi()
    {
        var data = new TheoryData<Standard14>();
        foreach (var font in Enum.GetValues<Standard14>())
            if (font is not (Standard14.Symbol or Standard14.ZapfDingbats)) data.Add(font);
        return data;
    }

    [Theory]
    [InlineData(Standard14.Symbol)]
    [InlineData(Standard14.ZapfDingbats)]
    public void ANestedMarker_inSymbolOrZapfDingbats_keepsTheCharacterTheLevelStartsWith_asItWasDrawnBefore(Standard14 font)
    {
        // These two fonts read a byte through their built-in encodings, in which the WinAnsi bytes of
        // the bullet and the en dash are not defined, so no marker stands in for another. Level 2
        // writes '?' and records a warning, as before the markers were chosen by font, and so does
        // each level that starts with a character WinAnsiEncoding lacks.
        using var doc = NewDoc();
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(6, style)]) { DefaultStyle = style });

        var shown = Shown(Save(doc));

        var markers = shown.Where(p => !p.Text.StartsWith('L')).Select(p => p.Text).ToList();
        Assert.Equal(["", "?", "?", "", "?", "?"], markers);
        Assert.Equal(4, doc.TextEncodingWarnings.Count);
    }

    [Theory]
    [MemberData(nameof(TheStandard14FontsThatUseWinAnsi))]
    public void ANestedMarker_inAWinAnsiStandard14Font_isNeverAQuestionMark_atAnyLevel(Standard14 font)
    {
        using var doc = NewDoc();
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(6, style)]) { DefaultStyle = style });

        var shown = Shown(Save(doc));

        Assert.Equal(12, shown.Count);
        Assert.DoesNotContain(shown, p => p.Text.Contains('?'));
        Assert.Empty(doc.TextEncodingWarnings);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void AnEmbeddedFontThatHasTheWhiteBullet_drawsItAsItself()
    {
        using var doc = NewDoc();
        var font = doc.LoadTrueTypeFont(DejaVu);
        var style = new TextStyle { FontRef = font, FontSize = 9 };
        doc.Add(new ListElement(ListStyle.Unordered, [Chain(3, style)]) { DefaultStyle = style });

        var content = PdfTestUtil.DecompressAllFlatStreams(Save(doc));

        // One glyph per marker, in the glyph id the font gives that character.
        foreach (var codePoint in new[] { 0x2022, 0x25E6, 0x25AA })
            Assert.Contains($"<{font.GetGlyphId(codePoint):X4}>", content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"<{font.GetGlyphId(0x2013):X4}>", content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AMarkerTheFontCannotEncode_givesWayToTheFirstOneItCan()
    {
        // Standard 14 fonts encode through WinAnsiEncoding.
        var helvetica = new TextStyle { FontRef = Standard14.Helvetica };
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(1, helvetica));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(2, helvetica));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(3, helvetica));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(4, helvetica));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(5, helvetica));

        // An embedded font encodes what it holds a glyph for.
        using var doc = NewDoc();
        var dejaVu = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVu) };
        Assert.Equal("\u25E6", ListRenderer.UnorderedMarker(2, dejaVu));
        Assert.Equal("\u25AA", ListRenderer.UnorderedMarker(3, dejaVu));

        // A font with the bullet and the en dash and neither of the others uses those.
        var bare = new TextStyle { FontRef = doc.UseTrueTypeFont(SyntheticFont(0x2022, 0x2013)) };
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(1, bare));
        Assert.Equal("\u2013", ListRenderer.UnorderedMarker(2, bare));
        Assert.Equal("\u2022", ListRenderer.UnorderedMarker(3, bare));

        // A font with none of them keeps the level's own marker, as it would draw any character it
        // lacks.
        var empty = new TextStyle { FontRef = doc.UseTrueTypeFont(SyntheticFont()) };
        Assert.Equal("\u25E6", ListRenderer.UnorderedMarker(2, empty));
        Assert.Equal("\u25AA", ListRenderer.UnorderedMarker(3, empty));
    }

    // A TrueType font with the given characters mapped to glyphs 1, 2, 3 ... and .notdef at 0. It has
    // a cmap and metrics and no outlines, which is what the marker choice reads.
    private static byte[] SyntheticFont(params int[] codePoints)
    {
        var glyphs = codePoints.Length + 1;
        var head = new byte[54];
        U16(head, 18, 1000);
        var hhea = new byte[36];
        U16(hhea, 4, 800);
        U16(hhea, 6, 0xFCE8);
        U16(hhea, 34, (ushort)glyphs);
        var maxp = new byte[6];
        U16(maxp, 0, 0x0005);
        U16(maxp, 4, (ushort)glyphs);
        var hmtx = new byte[glyphs * 4];
        for (var i = 0; i < glyphs; i++) U16(hmtx, i * 4, 500);
        var os2 = new byte[96];
        U16(os2, 0, 4);
        U16(os2, 68, 800);
        U16(os2, 70, 0xFCE8);
        var post = new byte[32];
        U32(post, 0, 0x00020000);

        const int first = 0x20;
        var last = Math.Max(codePoints.DefaultIfEmpty(first).Max(), first);
        var count = last - first + 1;
        var subtable = new byte[10 + (count * 2)];
        U16(subtable, 0, 6);
        U16(subtable, 2, (ushort)subtable.Length);
        U16(subtable, 6, first);
        U16(subtable, 8, (ushort)count);
        for (var i = 0; i < codePoints.Length; i++) U16(subtable, 10 + ((codePoints[i] - first) * 2), (ushort)(i + 1));
        var cmap = new byte[12 + subtable.Length];
        U16(cmap, 2, 1);
        U16(cmap, 4, 3);
        U16(cmap, 6, 1);
        U32(cmap, 8, 12);
        subtable.CopyTo(cmap, 12);

        var text = Encoding.BigEndianUnicode.GetBytes("Test");
        var name = new byte[18 + text.Length];
        U16(name, 2, 1);
        U16(name, 4, 18);
        U16(name, 6, 3);
        U16(name, 8, 1);
        U16(name, 10, 0x0409);
        U16(name, 12, 6);
        U16(name, 14, (ushort)text.Length);
        text.CopyTo(name, 18);

        (string Tag, byte[] Data)[] tables =
            [("head", head), ("hhea", hhea), ("maxp", maxp), ("hmtx", hmtx), ("OS/2", os2), ("post", post), ("name", name), ("cmap", cmap)];
        var pos = 12 + (tables.Length * 16);
        var offsets = new int[tables.Length];
        for (var i = 0; i < tables.Length; i++)
        {
            offsets[i] = pos;
            pos += (tables[i].Data.Length + 3) & ~3;
        }

        var font = new byte[pos];
        U32(font, 0, 0x00010000);
        U16(font, 4, (ushort)tables.Length);
        for (var i = 0; i < tables.Length; i++)
        {
            var record = 12 + (i * 16);
            Encoding.ASCII.GetBytes(tables[i].Tag.PadRight(4)[..4]).CopyTo(font, record);
            U32(font, record + 8, (uint)offsets[i]);
            U32(font, record + 12, (uint)tables[i].Data.Length);
            tables[i].Data.CopyTo(font, offsets[i]);
        }

        return font;
    }

    private static void U16(byte[] b, int offset, ushort value)
    {
        b[offset] = (byte)(value >> 8);
        b[offset + 1] = (byte)value;
    }

    private static void U32(byte[] b, int offset, uint value)
    {
        b[offset] = (byte)(value >> 24);
        b[offset + 1] = (byte)(value >> 16);
        b[offset + 2] = (byte)(value >> 8);
        b[offset + 3] = (byte)value;
    }

    // ── Pages ────────────────────────────────────────────────────────────────

    // A page of 80 points of content holds seven lines of 9 point text.
    private const int LinesPerPage = 7;

    [Fact]
    public void ANestedList_splitAcrossPages_drawsEveryLabelOnce_andEveryPageStartsAtTheTop()
    {
        using var doc = NewDoc(width: 400, height: 100);
        var top = new ListItem("T0");
        var parents = Enumerable.Range(0, 4).Select(i => new ListItem($"P{i}")).ToList();
        foreach (var parent in parents)
        {
            top.AddChild(parent);
            var middle = new ListItem($"{parent.Text}-M");
            parent.AddChild(middle);
            middle.AddChild($"{parent.Text}-M-a").AddChild($"{parent.Text}-M-b");
        }

        doc.Add(Single(top, indent: 10));

        var labels = Shown(Save(doc)).Where(p => p.Text.Length > 1 && char.IsLetter(p.Text[0])).ToList();

        var expected = new List<string> { "T0" };
        foreach (var parent in parents)
            expected.AddRange([parent.Text, $"{parent.Text}-M", $"{parent.Text}-M-a", $"{parent.Text}-M-b"]);
        Assert.Equal(expected, labels.Select(p => p.Text));

        // Seventeen entries over pages of seven: a page starts where Y goes back up, and each
        // starts at the first line of the content area and holds a whole number of lines.
        var pageStarts = Enumerable.Range(0, labels.Count).Where(i => i == 0 || labels[i].Y > labels[i - 1].Y).ToList();
        Assert.Equal(3, pageStarts.Count);
        Assert.All(pageStarts, i => Assert.Equal(labels[0].Y, labels[i].Y, precision: 3));
        Assert.Equal([0, LinesPerPage, 2 * LinesPerPage], pageStarts);
    }

    // Five filler lines of 10.8 points leave 26 of the 80 points of a page.
    private static ListElement Filler(int lines)
    {
        var filler = new ListElement(ListStyle.Unordered) { DefaultStyle = Nine, Indent = 10 };
        for (var i = 0; i < lines; i++) filler.Add($"F{i}");
        return filler;
    }

    [Fact]
    public void KeepTogether_movesANestedListWhole_toTheNextPage_whenItFitsThere()
    {
        using var doc = NewDoc(width: 400, height: 100);
        doc.Add(Filler(5));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10, KeepTogether = true });

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        Assert.Equal(["L00", "L01", "L02"], labels.Select(p => p.Text));
        Assert.Equal(first.Y, labels[0].Y, precision: 3);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void WithoutKeepTogether_theSameListSplitsWhereThePageEnds()
    {
        using var doc = NewDoc(width: 400, height: 100);
        doc.Add(Filler(5));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10 });

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        // Two entries fit under the filler and the third starts the next page.
        Assert.True(labels[0].Y < first.Y);
        Assert.True(labels[1].Y < first.Y);
        Assert.Equal(first.Y, labels[2].Y, precision: 3);
    }

    [Fact]
    public void KeepWithNext_keepsANestedListWithTheParagraphThatFollowsIt()
    {
        using var doc = NewDoc(width: 400, height: 100);
        // Four filler lines leave 36.8 points: the list's 32.4 fit, and the paragraph's 10.8 more do not.
        doc.Add(Filler(4));
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(3)]) { DefaultStyle = Nine, Indent = 10, KeepWithNext = true });
        doc.Add(new Paragraph("after", Nine));

        var shown = Shown(Save(doc));

        var first = shown.Single(p => p.Text == "F0");
        var labels = shown.Where(p => p.Text.StartsWith('L')).ToList();
        var after = shown.Single(p => p.Text == "after");
        Assert.Equal(3, labels.Count);
        Assert.Equal(first.Y, labels[0].Y, precision: 3);
        Assert.Equal(labels[2].Y - Nine.EffectiveLeading, after.Y, precision: 3);
    }

    // ── A list laid out as its twin ──────────────────────────────────────────

    // A list laid out as its twin draws two levels, looks one level below the second for items that
    // hold children, reports them once as 209 and refuses nothing there, whatever the setting says
    // and whatever the reason the document chose that layout.

    private sealed class Holder(IRenderer inner, bool withArea, bool plainContext) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(
            plainContext ? new LayoutContext(context.Area) { DrawNestedListLevels = true }
            : withArea ? context.WithArea(context.Area)
            : context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    [Fact]
    public void ADocumentThatHoldsARendererOfTheCaller_laysTheListOutAsItWas_andReportsTheLevelsItDidNotDraw()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(5)));
        doc.Add(new CallerRenderer());

        var shown = Shown(Save(doc));

        Assert.Equal(["L00", "L01"], shown.Where(p => p.Text.StartsWith('L')).Select(p => p.Text));
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("renderer of yours", report.Message, StringComparison.Ordinal);
        Assert.Contains("laid out as it was before", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThatReport_makesStrictModeRefuseTheSave()
    {
        using var doc = NewDoc();
        doc.StrictDiagnostics = true;
        doc.Add(Single(Chain(5)));
        doc.Add(new CallerRenderer());

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListLevelsNotDrawn), ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    public void AListARendererOfYoursHolds_drawsTwoLevelsAndReportsTheRest_underEveryContextItPassesOn(
        bool setting, bool withArea, bool plainContext)
    {
        var list = new ListRenderer(Single(Chain(4)));
        using var doc = NewDoc(every: setting);
        doc.StrictDiagnostics = true;
        doc.Add(new Holder(list, withArea, plainContext));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListLevelsNotDrawn), ex.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> TwinReasons() => ["renderer", "entry no page holds"];

    private static Document TwinDocument(string reason, ListItem top, bool setting = true)
    {
        var doc = NewDoc(width: 400, height: 200, every: setting);
        if (reason == "renderer")
        {
            doc.Add(Single(top));
            doc.Add(new CallerRenderer());
        }
        else
        {
            var huge = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 500 };
            doc.Add(new ListElement(ListStyle.OrderedDecimal, [top, new ListItem([new TextRun("big", huge)]) { Style = Nine }]) { DefaultStyle = Nine, Indent = Indent });
        }

        return doc;
    }

    [Theory]
    [MemberData(nameof(TwinReasons))]
    public void ATwin_refusesNothingBelowTheSecondLevel_whateverTheReasonItIsATwin(string reason)
    {
        var loop = new ListItem("alpha");
        loop.AddChild(loop);
        var cases = new Dictionary<string, ListItem>
        {
            ["a self-loop"] = new ListItem("top").AddChild(new ListItem("mid").AddChild(loop)),
            ["a chain past the bound"] = Chain(ListItem.MaxNestingDepth + 3),
            ["a null text"] = new ListItem("top").AddChild(new ListItem("mid").AddChild(new ListItem(null!))),
            ["a null child"] = new ListItem("top").AddChild(new ListItem("mid").AddChild(new ListItem("x").AddChild(null!))),
            ["a size that is not finite"] = new ListItem("top").AddChild(new ListItem("mid").AddChild(
                new ListItem("x", new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN }))),
        };

        foreach (var (name, top) in cases)
        {
            using var doc = TwinDocument(reason, top);

            var ex = Record.Exception(() => Save(doc));

            Assert.True(ex is null, $"{name} under {reason}: {ex}");
            Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListLevelsNotDrawn));
        }
    }

    [Theory]
    [MemberData(nameof(TwinReasons))]
    public void ATwin_withALoopBelowTheSecondLevel_reportsIt_andStrictModeRefusesIt(string reason)
    {
        var alpha = new ListItem("alpha");
        alpha.AddChild(alpha);
        using var doc = TwinDocument(reason, alpha);
        doc.StrictDiagnostics = true;

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains(nameof(LayoutDiagnosticCode.NestedListLevelsNotDrawn), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATwinWithTheSettingOff_reportsTheLevelsItDidNotDraw_asTheSettingOffDoes()
    {
        using var doc = NewDoc(every: false);
        doc.Add(Single(Chain(5)));
        doc.Add(new CallerRenderer());

        Save(doc);

        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, report.Code);
        Assert.Contains("DrawNestedListLevels is off", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCountOfTheLevelsNotDrawn_isTheNumberOfSecondLevelItemsThatHoldChildren()
    {
        var one = new ListItem("one").AddChild(new ListItem("a").AddChild("a1")).AddChild(new ListItem("b").AddChild("b1").AddChild("b2"));
        var two = new ListItem("two").AddChild("c").AddChild(new ListItem("d").AddChild("d1"));
        foreach (var setting in new[] { false, true })
        {
            using var doc = NewDoc(every: setting);
            doc.Add(new ListElement(ListStyle.OrderedDecimal, [one, two]) { DefaultStyle = Nine, Indent = Indent });
            doc.Add(new CallerRenderer());

            Save(doc);

            Assert.Equal(3, Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListLevelsNotDrawn)).Count);
        }
    }

    [Fact]
    public void AListThatHoldsAnEntryNoPageHolds_isLaidOutAsItsTwin_andSaysWhy()
    {
        using var doc = NewDoc(width: 400, height: 200);
        var huge = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 500 };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [Chain(4), new ListItem([new TextRun("big", huge)]) { Style = Nine }]) { DefaultStyle = Nine, Indent = Indent });

        Save(doc);

        Assert.Equal(1, Assert.Single(Of(doc, LayoutDiagnosticCode.ListEntryPartDropped)).Count);
        var report = Assert.Single(Of(doc, LayoutDiagnosticCode.NestedListLevelsNotDrawn));
        Assert.Contains("fits no page", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATwoLevelListLaidOutAsItsTwin_reportsNothingForLevels()
    {
        using var doc = NewDoc();
        doc.Add(Single(Chain(2)));
        doc.Add(new CallerRenderer());

        Save(doc);

        Assert.Empty(doc.Diagnostics);
    }

    // ── Items the layout cannot lay out ──────────────────────────────────────

    private static ListItem Defective(ListItem fault, int depth)
    {
        // A chain of `depth` good items ending in the faulty one, with a good child under it.
        fault.AddChild("under the fault");
        ListItem current = fault;
        for (var level = depth - 1; level >= 0; level--)
            current = new ListItem($"L{level:00}").AddChild(current);
        return current;
    }

    [Fact]
    public void ANullTextAtTheSecondLevel_stillThrows()
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(new ListItem(null!), depth: 1)));

        var ex = Assert.Throws<ArgumentNullException>(() => Save(doc));

        Assert.Equal("text", ex.ParamName);
    }

    public static TheoryData<string> Faults() => ["size", "colour", "font", "surrogate"];

    private static TextStyle FaultyStyle(string fault, Document doc) => fault switch
    {
        "size" => new TextStyle { FontRef = Standard14.Helvetica, FontSize = double.NaN },
        "colour" => new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9, Color = new ColorRgb(double.NaN, 0, 0) },
        "font" => new TextStyle { FontRef = new FontReference((Standard14)99), FontSize = 9 },
        _ => new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVu), FontSize = 9 },
    };

    private static ListItem FaultyItem(string fault, Document doc) =>
        new(fault == "surrogate" ? "broken \uD800 text" : "faulty", FaultyStyle(fault, doc));

    [Theory]
    [MemberData(nameof(Faults))]
    public void TheSameFaultAtTheSecondLevel_stillThrows(string fault)
    {
        using var doc = NewDoc();
        doc.Add(Single(Defective(FaultyItem(fault, doc), depth: 1)));

        var ex = Record.Exception(() => Save(doc));

        var expected = fault switch
        {
            "size" or "colour" => typeof(InvalidOperationException),
            "font" => typeof(IndexOutOfRangeException),
            _ => typeof(ArgumentException),
        };
        Assert.IsType(expected, ex);
    }

    // ── The continuation bound ───────────────────────────────────────────────

    // ── A cut of a long word at its places (#594) ────────────────────────────

    [Theory]
    [InlineData(false, new[] { "aa/bb/ccccccccc", "c" })]
    [InlineData(true, new[] { "aa/bb/", "cccccccccc" })]
    public void AnItemBelowTheSecondLevel_isCutLikeAFirstLevelOne(bool atPlaces, string[] expected)
    {
        // 120 points of content, an indent of 10: the text of the third level has 90 points, and
        // the word is 96 wide in Courier 10.
        var courier = new TextStyle { FontRef = Standard14.Courier, FontSize = 10 };
        var third = new ListItem("aa/bb/cccccccccc", courier);
        var chain = new ListItem("one", courier).AddChild(new ListItem("two", courier).AddChild(third));
        using var doc = NewDoc(width: 160, height: 300);
        doc.Margins = new EdgeInsets(20);
        doc.BreakLongWordsAtPlaces = atPlaces;
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [chain]) { DefaultStyle = courier, Indent = 10 });

        var shown = Shown(Save(doc)).Select(p => p.Text).ToArray();

        Assert.Equal(expected, shown[^2..]);
    }

    // ── Anchors, links and tags ──────────────────────────────────────────────

    [Fact]
    public void ATaggedChain_givesEveryLevelOneLabelledItemUnderTheOneList()
    {
        using var doc = NewDoc();
        doc.Tagged = true;
        doc.Add(Single(Chain(4)));

        var pdf = Encoding.Latin1.GetString(Save(doc));

        Assert.Single(Regex.Matches(pdf, @"/S /L(?![A-Za-z])"));
        Assert.Equal(4, Regex.Matches(pdf, @"/S /LI(?![A-Za-z])").Count);
        Assert.Equal(4, Regex.Matches(pdf, @"/S /Lbl(?![A-Za-z])").Count);
        Assert.Equal(4, Regex.Matches(pdf, @"/S /LBody(?![A-Za-z])").Count);
    }

    [Fact]
    public void ALinkToAnAnchorOnAFourthLevelItem_resolvesToThatItem()
    {
        var leaf = new ListItem("target") { Anchor = "deep" };
        var chain = new ListItem("one").AddChild(new ListItem("two").AddChild(new ListItem("three").AddChild(leaf)));
        using var doc = NewDoc();
        doc.Add(Single(chain));
        doc.Add(new Paragraph([TextRun.PageReference("deep", Nine)]));

        var shown = Shown(Save(doc));

        // The reference prints the page the item is on.
        Assert.Contains(shown, p => p.Text == "1");
    }
}
