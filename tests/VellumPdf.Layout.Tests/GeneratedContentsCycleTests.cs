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
            "Pagination did not settle: the labels of this pass are those of a pass two or more passes back: " +
            $"the text for '{term}' read '1', 'viii', 'ix', 'viii'.",
            ex.Message);
        Assert.Throws<InvalidOperationException>(() => Save(doc));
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
            "Pagination did not settle: the labels of this pass are those of a pass two or more passes back: " +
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

        // Before any layout every anchor is on page 1, so each line prints one label: its count, then
        // the label. Without the count, a line of two labels and a line of one cannot be told from
        // two lines of one and one of two.
        Assert.Equal(new[] { "1", "1", "1", "1" }, state);
    }
}
