// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the measuring loop calls a cycle when a document holds an index next to page references or
/// a table of contents (#294). The plan of a pass is the strings of all of them together: a
/// reference that reads the same in every pass beside an index that changes once is a document
/// that settles, and only a vector that returns to an earlier one two passes back is refused.
/// </summary>
public sealed class GeneratedContentsCycleTests
{
    private static IndexElement TermAt(string term, string anchor)
    {
        var index = new IndexElement { EntryStyle = Entry };
        index.Add(term, anchor);
        return index;
    }

    // ── Documents that settle ────────────────────────────────────────────────

    [Fact]
    public void ATableOnPageOne_besideAnIndexWhoseAnchorIsOnPageTwo_saves()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Intro", Helv(14)));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("body", Helv(10)) { Anchor = "p" });
        doc.Add(TermAt("term", "p"));

        var pages = PageTexts(Save(doc));

        Assert.Equal(2, pages.Length);
        Assert.Equal("Intro 1 Intro", pages[0]);
        Assert.Equal("body term, 2", pages[1]);
    }

    [Fact]
    public void APageReferenceToPageOne_besideAnIndexWhoseAnchorIsOnPageTwo_saves()
    {
        using var doc = Page();
        doc.Add(new Paragraph("start", Helv(10)) { Anchor = "s" });
        doc.Add(new Paragraph([new TextRun("see page ", Helv(10)), TextRun.PageReference("s", Helv(10))]));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("body", Helv(10)) { Anchor = "p" });
        doc.Add(TermAt("term", "p"));

        var pages = PageTexts(Save(doc));

        Assert.Equal("start see page 1", pages[0]);
        Assert.Equal("body term, 2", pages[1]);
    }

    [Fact]
    public void AnIndexAlone_whoseAnchorIsOnPageTwo_saves()
    {
        using var doc = Page();
        doc.Add(new Paragraph("start", Helv(10)));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("body", Helv(10)) { Anchor = "p" });
        doc.Add(TermAt("term", "p"));

        Assert.Equal("body term, 2", PageTexts(Save(doc))[1]);
    }

    [Fact]
    public void ATableAndAnIndexThatAreBothOnPageTwo_save()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(new Heading("Intro", Helv(14)));
        doc.Add(new Paragraph("body", Helv(10)) { Anchor = "p" });
        doc.Add(TermAt("term", "p"));

        Assert.Equal(2, PageTexts(Save(doc)).Length);
    }

    [Fact]
    public void ATableAndAnIndexThatAreBothOnPageOne_save()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Intro", Helv(14)) { Anchor = "h" });
        doc.Add(TermAt("term", "h"));

        Assert.Single(PageTexts(Save(doc)));
    }

    // ── A cycle that is real ─────────────────────────────────────────────────

    // The label of the heading's page decides the height of the index line: on page 1 the range
    // prints viii, which does not fit the line with the term, and on page 2 it prints ix, which does.
    // A taller line pushes the heading to page 2 and a shorter one lets it back.
    private static Document IndexThatCycles(string term, double filler)
    {
        var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
        var index = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        index.Add(term, "h");
        doc.Add(index);
        doc.Add(new Paragraph("filler", Helv(9)) { Margins = new EdgeInsets(filler, 0, 0, 0) });
        doc.Add(new Heading("H", Helv(16)) { Anchor = "h" });
        return doc;
    }

    [Fact]
    public void AnIndexWhoseLabelsCycle_isRefused_namingTheTermTheCallerWrote()
    {
        var term = new string('x', 48);
        using var doc = IndexThatCycles(term, 330);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the text for '{term}' read '1', 'viii', 'ix', 'viii'.",
            ex.Message);
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    // The index of IndexThatCycles with more lines: each term is on the heading that moves, so it
    // prints viii or ix as the heading does, and the line of 48 x's is the one whose height decides
    // whether the heading moves. The term "k" is on a paragraph of the first page that never moves.
    // The filler that makes the document cycle depends on how many lines the index has.
    private static Document IndexWithTerms(double filler, params string[] terms)
    {
        var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
        var index = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        foreach (var term in terms)
            index.Add(term, term == "k" ? "s" : "h");
        doc.Add(index);
        doc.Add(new Paragraph("filler", Helv(9))
        {
            Margins = new EdgeInsets(filler, 0, 0, 0),
            Anchor = "s",
        });
        doc.Add(new Heading("H", Helv(16)) { Anchor = "h" });
        return doc;
    }

    [Fact]
    public void AnIndexWithTwoLinesThatCycle_namesBothWithTheirOwnHistory()
    {
        var term = new string('x', 48);
        using var doc = IndexWithTerms(311, term, "zzz");

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the text for '{term}' read '1', 'viii', 'ix', 'viii'; " +
            "the text for 'zzz' read '1', 'viii', 'ix', 'viii'.",
            ex.Message);
    }

    [Fact]
    public void AnIndexWhoseLineStandsStill_besideLinesThatCycle_isNotNamed()
    {
        var term = new string('x', 48);
        using var doc = IndexWithTerms(299, term, "k", "zzz");

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains($"the text for '{term}' read", ex.Message, StringComparison.Ordinal);
        Assert.Contains("the text for 'zzz' read", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'k'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndexWithFiveLinesThatCycle_namesThreeAndCountsTheRest()
    {
        var term = new string('x', 48);
        using var doc = IndexWithTerms(282, term, "y1", "y2", "y3", "y4");

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the text for '{term}' read '1', 'viii', 'ix', 'viii'; " +
            "the text for 'y1' read '1', 'viii', 'ix', 'viii'; " +
            "the text for 'y2' read '1', 'viii', 'ix', 'viii', and 2 more.",
            ex.Message);
    }

    // Each pass moves one more link target to page 2, so the labels keep changing past the fifth
    // pass. Each line is named with its own history: a line that stood still for the passes before
    // its own change is not given the history of the line that changed last.
    [Fact]
    public void AnIndexThatIsStillChangingAtTheCap_namesEachLineWithItsOwnHistory()
    {
        using var doc = Page();
        doc.Add(new Paragraph("s", Helv(9)) { Anchor = "s" });
        var index = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        for (var i = 0; i < 6; i++)
            index.Add("t" + i + new string('x', 45), "s", "y" + i);
        doc.Add(index);
        doc.Add(new Paragraph("f", Helv(9)) { Margins = new EdgeInsets(208, 0, 0, 0) });
        for (var i = 0; i < 6; i++)
            doc.Add(new Paragraph("Y" + i, Helv(10))
            {
                Anchor = "y" + i,
                Margins = new EdgeInsets(0),
            });
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("end", Helv(10)));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle after 5 layout passes: " +
            $"the text for 't2{new string('x', 45)}' read '1', '1', '1', '1', '1, 2'.",
            ex.Message);
    }

    // The labels of a table with no index beside it climb one heading at a time: from 9, the first
    // label that is two digits wraps one more line and moves the next heading. At the cap the
    // message names the headings that moved between the last two passes, with the labels each read
    // in every pass; a heading that moved from "1" to "9" at the first pass and has stood since is
    // not named.
    [Fact]
    public void ATableStillChangingAtTheCap_namesOnlyTheHeadingsThatMovedInTheLastPass()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, null, 9);
        doc.Add(new TableOfContents
        {
            EntryStyle = Entry,
            EntrySpacing = 0,
            Leader = TabLeader.None,
        });
        doc.Add(new Paragraph("f", Helv(9)) { Margins = new EdgeInsets(219, 0, 0, 0) });
        for (var i = 0; i < 6; i++)
        {
            doc.Add(new Heading("H" + i, Helv(10))
            {
                BookmarkTitle = new string('x', 48) + (char)('a' + i),
            });
        }

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels were still changing after 5 layout passes: " +
            $"the page reference to the heading \"{new string('x', 48)}c\" on TableOfContents 0 " +
            "read '1', '9', '9', '9', '10'.",
            ex.Message);
    }

    [Fact]
    public void ATableThatCycles_besideAnIndex_isRefused_namingTheHeadingNotTheGeneratedName()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
        doc.Add(new TableOfContents { EntryStyle = Entry, Leader = TabLeader.None });
        doc.Add(new Paragraph("filler", Helv(9)) { Margins = new EdgeInsets(353, 0, 0, 0) });
        doc.Add(new Heading("H", Helv(16)) { BookmarkTitle = new string('x', 49) });
        doc.Add(new Paragraph("after", Helv(9)) { Anchor = "t" });
        doc.Add(TermAt("term", "t"));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        var title = new string('x', 49);
        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the page reference to the heading \"{title}\" on TableOfContents 0 read '1', 'ix', 'x', 'ix'; " +
            "the text for 'term' read '1', 'ix', 'x', 'ix'.",
            ex.Message);
        Assert.DoesNotContain("_vellum-", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStateOfAnIndex_holdsTheCountOfLabelsBeforeTheLabelsOfEachLine()
    {
        var index = new IndexElement { EntryStyle = Entry };
        index.Add("alpha", "a1", "a2").Add("beta", "a1");
        var renderer = new Rendering.IndexRenderer(index);
        renderer.Prepare(Entry);

        var state = new List<string>();
        renderer.AppendState(state);

        // Before any layout every anchor is on page 1, so each line prints one label and links to
        // the first anchor it was given: its count, then the label and the anchor. Without the
        // count, a line of two labels and a line of one cannot be told from two lines of one and
        // one of two.
        Assert.Equal(new[] { "1", "1", "a1", "1", "1", "a1" }, state);
    }

    [Fact]
    public void TheStateOfAnIndex_holdsTheAnchorEachLabelLinksTo()
    {
        var index = new IndexElement { EntryStyle = Entry };
        index.Add("term", "second", "first");
        var renderer = new Rendering.IndexRenderer(index);
        renderer.Prepare(Entry);

        var state = new List<string>();
        renderer.AppendState(state);

        // Two anchors on one page print one label, and which of them it links to is part of what
        // the pass draws: a pass that moves the link and nothing else is a different pass.
        Assert.Equal(new[] { "1", "1", "second" }, state);
    }

    [Fact]
    public void TwoPassesWithEqualLabelsAndDifferentLinks_differInTheirState_andAreReportedChanged()
    {
        var index = new IndexElement { EntryStyle = Entry };
        index.Add("term", "b", "a");
        var renderer = new Rendering.IndexRenderer(index);
        renderer.Prepare(Entry);
        var before = new List<string>();
        renderer.AppendState(before);

        // Both anchors are on page 0, and "a" stands first in the document.
        var box = new LayoutBox(0, 0, 10, 10);
        var host = new Rendering.ParagraphRenderer(new Paragraph("t"));
        var plan = new Rendering.PaginationPlan(
            [new("a", 0, 0, host, box, "a"), new("b", 0, 1, host, box, "b")], 1);
        var changed = renderer.Resolve(plan);
        var after = new List<string>();
        renderer.AppendState(after);

        // The labels are "1" before and after; the link of that label moved from "b" to "a". The
        // state tells the two passes apart and the resolve says it changed, which is what makes a
        // third pass with the same state a settled one and not a repeat of the first.
        Assert.True(changed);
        Assert.Equal(new[] { "1", "1", "b" }, before);
        Assert.Equal(new[] { "1", "1", "a" }, after);
    }

    // ── A link that moves while every label stands still ──────

    // The anchors are given in the reverse of the order the elements stand in. Before any layout
    // every anchor shares one order, so the label links to the first anchor given; once the anchors
    // are placed it links to the first in the document. The labels read "1" in both, and the second
    // pass is a change that no label shows.
    private static Document AnchorsGivenBackwards(bool indexFirst, bool withTable)
    {
        var doc = Page();
        if (withTable) doc.Add(new TableOfContents { EntryStyle = Entry });
        var index = new IndexElement { EntryStyle = Entry };
        index.Add("term", "b", "a");
        if (indexFirst) doc.Add(index);
        if (withTable) doc.Add(new Heading("Intro", Helv(14)) { Anchor = "a" });
        else doc.Add(new Paragraph("A", Helv(10)) { Anchor = "a" });
        doc.Add(new Paragraph("B", Helv(10)) { Anchor = "b" });
        if (!indexFirst) doc.Add(index);
        return doc;
    }

    [Fact]
    public void AnIndexWhoseAnchorsAreGivenBackwards_saves()
    {
        using var doc = AnchorsGivenBackwards(indexFirst: false, withTable: false);

        Assert.Equal(new[] { "A B term, 1" }, PageTexts(Save(doc)));
    }

    [Fact]
    public void AnIndexAheadOfItsAnchors_givenBackwards_saves()
    {
        using var doc = AnchorsGivenBackwards(indexFirst: true, withTable: false);

        Assert.Equal(new[] { "term, 1 A B" }, PageTexts(Save(doc)));
    }

    [Fact]
    public void AnIndexWhoseAnchorsAreGivenBackwards_besideATable_saves()
    {
        using var doc = AnchorsGivenBackwards(indexFirst: false, withTable: true);

        Assert.Equal(new[] { "Intro 1 Intro B term, 1" }, PageTexts(Save(doc)));
    }

    // The label of the second page moves from the last anchor to the one before it as the plan
    // fills in, while the labels "1, 2" stay: the same change on two pages. The terms and the
    // filler are those at which a document used to be refused.
    [Fact]
    public void AnIndexWhoseSecondLabelMovesToAnEarlierAnchor_saves()
    {
        using var doc = Page();
        var index = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        index.Add(new string('x', 47), "a", "b", "c");
        doc.Add(index);
        doc.Add(new Paragraph("A", Helv(10)) { Anchor = "a" });
        doc.Add(new Paragraph("f", Helv(9)) { Margins = new EdgeInsets(321, 0, 0, 0) });
        doc.Add(new Paragraph("B", Helv(10)) { Anchor = "b" });
        doc.Add(new Paragraph("C", Helv(10)) { Anchor = "c" });

        var pages = PageTexts(Save(doc));

        Assert.Equal(2, pages.Length);
        Assert.StartsWith(new string('x', 47) + ", 1, 2 A", pages[0], StringComparison.Ordinal);
    }

    // The terms of the second index each gain a label on the page after the one before it, so its
    // lines change for three passes in a row while everything else stands still. A check that read
    // only the first index would see the same vector three times and call it a cycle.
    private static Document TwoIndexes()
    {
        var doc = Page();
        doc.Add(new Paragraph("s", Helv(9)) { Anchor = "s" });
        var still = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        still.Add("c", "s");
        doc.Add(still);
        var chain = new IndexElement { EntryStyle = Entry, EntrySpacing = 0 };
        for (var i = 0; i < 3; i++)
            chain.Add("t" + i + new string('x', 45), "s", "y" + i);
        doc.Add(chain);
        doc.Add(new Paragraph("f", Helv(9)) { Margins = new EdgeInsets(270, 0, 0, 0) });
        for (var i = 0; i < 3; i++)
            doc.Add(new Paragraph("Y" + i, Helv(10))
            {
                Anchor = "y" + i,
                Margins = new EdgeInsets(0),
            });
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("end", Helv(10)));
        return doc;
    }

    [Fact]
    public void ASecondIndexThatChangesThreePassesInARow_besideAnIndexThatDoesNot_saves()
    {
        using var doc = TwoIndexes();

        var pages = PageTexts(Save(doc));

        Assert.Equal(3, pages.Length);
        Assert.StartsWith("s c, 1 t0", pages[0], StringComparison.Ordinal);
    }
}
