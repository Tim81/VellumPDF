// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The index (#294): the lines it prints, the page labels it collapses, the order it sorts in and
/// what it refuses. The body is a run of pages that each hold the anchors the entries name.
/// </summary>
public sealed class IndexElementTests
{
    // The index is on page 1. Page 2 holds a1 then a2, page 3 holds b1, and page 4 holds c1.
    private static Document Body(IndexElement index, Action<Document>? configure = null)
    {
        var doc = Page();
        configure?.Invoke(doc);
        doc.Add(index);
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("first on two", Helv(9)) { Anchor = "a1" });
        doc.Add(new Paragraph("second on two", Helv(9)) { Anchor = "a2" });
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("on three", Helv(9)) { Anchor = "b1" });
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("on four", Helv(9)) { Anchor = "c1" });
        return doc;
    }

    private static IndexElement Index(params IndexEntry[] entries)
    {
        var index = new IndexElement { EntryStyle = Entry };
        foreach (var entry in entries) index.Add(entry);
        return index;
    }

    private static string Printed(byte[] pdf) => PageTexts(pdf)[0];

    [Fact]
    public void AnEntry_printsOneLabelForEachDistinctPage_inAscendingOrder()
    {
        using var doc = Body(Index(new IndexEntry("alpha", "c1", "a1", "a2", "b1")));

        var printed = Printed(Save(doc));

        // a1 and a2 share page 2, so it prints once; the anchors were given in another order.
        Assert.Equal("alpha, 2, 3, 4", printed);
    }

    [Fact]
    public void ALabel_linksToTheFirstAnchorOfTheEntryOnItsPage_inDocumentOrder()
    {
        using var doc = Body(Index(new IndexEntry("alpha", "c1", "a2", "a1", "b1")));

        var links = PageLinks(Save(doc));

        // a1 stands before a2 on page 2, whatever order the entry lists them in.
        Assert.Equal(new[] { "a1", "b1", "c1" }, links.Select(l => l.Dest));
        Assert.All(links, l => Assert.Equal(0, l.Page));
    }

    [Fact]
    public void TheLabels_arePageLabels_notPageNumbers()
    {
        using var doc = Body(Index(new IndexEntry("beta", "a1", "b1", "c1")), d => d.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman));

        Assert.Equal("beta, ii, iii, iv", Printed(Save(doc)));
    }

    [Fact]
    public void TwoPagesThatPrintTheSameLabel_printItOnce_andLinkToTheFirstAnchor()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman);
        doc.Add(Index(new IndexEntry("beta", "q", "p")));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) });
        doc.Add(new Paragraph("on the restarted page, labelled i", Helv(9)) { Anchor = "p" });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) });
        doc.Add(new Paragraph("on the page after, also labelled i", Helv(9)) { Anchor = "q" });

        var pdf = Save(doc);

        // The index is on page i as well; p and q are on two later pages that are each labelled i,
        // so one label is printed, and it links to p, which stands first in the document.
        Assert.Equal("beta, i", Printed(pdf));
        Assert.Equal("p", Assert.Single(PageLinks(pdf), l => l.Page == 0 && l.Dest is "p" or "q").Dest);
    }

    [Fact]
    public void TwoPagesWithDifferentLabels_printBoth()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman);
        doc.Add(Index(new IndexEntry("gamma", "p", "q")));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        doc.Add(new Paragraph("one", Helv(9)) { Anchor = "p" });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) });
        doc.Add(new Paragraph("two", Helv(9)) { Anchor = "q" });

        Assert.Equal("gamma, 1, i", Printed(Save(doc)));
    }

    [Fact]
    public void TheEntries_areSortedOrdinally_unlessAComparerIsGiven()
    {
        IndexElement Build(IComparer<string>? comparer)
        {
            var index = new IndexElement { EntryStyle = Entry, TermComparer = comparer };
            foreach (var term in new[] { "beta", "Alpha", "alpha", "Gamma" }) index.Add(term, "a1");
            return index;
        }

        string Order(IComparer<string>? comparer)
        {
            using var doc = Body(Build(comparer));
            return Printed(Save(doc));
        }

        Assert.Equal("Alpha, 2 Gamma, 2 alpha, 2 beta, 2", Order(null));
        Assert.Equal("alpha, 2 Alpha, 2 beta, 2 Gamma, 2".Replace("alpha, 2 Alpha, 2", "Alpha, 2 alpha, 2"), Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal("beta, 2 alpha, 2 Gamma, 2 Alpha, 2", Order(Comparer<string>.Create((x, y) => string.CompareOrdinal(y, x))));
    }

    [Fact]
    public void ALineThatWraps_staysTogetherOnOnePage()
    {
        var term = string.Join(' ', Enumerable.Repeat("many", 30));
        using var doc = Body(Index(new IndexEntry(term, "a1", "b1", "c1")));

        var pdf = Save(doc);

        Assert.EndsWith("2, 3, 4", Printed(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndexOfManyLines_spansPages_andSettles()
    {
        var index = new IndexElement { EntryStyle = Entry };
        for (var i = 0; i < 60; i++) index.Add($"term {i:D2}", "a1", "c1");
        using var doc = Body(index);

        var pdf = Save(doc);
        var pages = PageTexts(pdf);

        // 60 lines of about 15 pt are more than two pages of 380 pt, so the index takes pages 1 to 3
        // and the body starts on page 4: a1 is then on page 4 and c1 on page 6.
        Assert.StartsWith("term 00, 4, 6", pages[0], StringComparison.Ordinal);
        Assert.Contains("term 59, 4, 6", pages[2], StringComparison.Ordinal);
        Assert.Equal(3, PageHolding(pages, "first on two"));
    }

    [Fact]
    public void ALabelThatPrintsNothing_isRefusedAfterTheLayout_namingTheTerm()
    {
        using var doc = Body(Index(new IndexEntry("alpha", "a1")), d => d.PageLabel = new PageLabelRange(PdfPageLabelStyle.None));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith("The index line for the term \"alpha\" would print an empty page label for the anchor 'a1'", ex.Message, StringComparison.Ordinal);
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    private static string Refused(Document doc)
    {
        var first = Assert.Throws<InvalidOperationException>(() => Save(doc));
        var second = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Equal(first.Message, second.Message);
        Assert.Contains("Nothing has been laid out", first.Message, StringComparison.Ordinal);
        return first.Message;
    }

    [Fact]
    public void AnIndexWithNoEntry_isRefused()
    {
        using var doc = Body(new IndexElement());

        Assert.StartsWith("Index 0 holds no entry", Refused(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void UnderPdfUA1_anIndexIsRefused_withItsOwnMessage()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Paragraph("target", Helv(9)) { Anchor = "a1" });
        doc.Add(Index(new IndexEntry("alpha", "a1")));

        var message = Refused(doc);

        Assert.StartsWith("Index 1 is a generated index, which a PDF/UA-1 claim refuses", message, StringComparison.Ordinal);
        Assert.Contains("ISO 14289-1, 7.18.5", message, StringComparison.Ordinal);
        Assert.Contains("v2.5", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnchorNoElementHolds_isRefused_asAnyLinkToItIs()
    {
        using var doc = Body(Index(new IndexEntry("alpha", "a1", "missing")));

        var message = Refused(doc);

        Assert.Equal(
            "Index 0 links to the anchor \"missing\", but no element holds an anchor of that name. " +
            "Nothing has been laid out, so the document can be saved once the name is fixed or an element " +
            "is given that Anchor.",
            message);
    }

    [Fact]
    public void AnEntryStyleThatLinks_isRefused()
    {
        var linked = new TextStyle { Font = Entry.Font, FontSize = 11, LinkAnchor = "a1" };
        using var doc = Body(new IndexElement { EntryStyle = linked }.Add("alpha", "a1"));

        Assert.StartsWith("The EntryStyle of Index 0 sets LinkAnchor", Refused(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnchorWithTheReservedPrefix_isRefused_inAnEntry()
    {
        using var doc = Body(Index(new IndexEntry("alpha", "_vellum-toc-0")));

        var message = Refused(doc);

        Assert.StartsWith("The anchor \"_vellum-toc-0\" on Index 0 starts with \"_vellum-\"", message, StringComparison.Ordinal);
    }

    // ── Construction ─────────────────────────────────────────────────────────

    [Fact]
    public void AnEntry_refusesWhatItCannotPrintOrLinkTo()
    {
        Assert.Throws<ArgumentNullException>(() => new IndexEntry(null!, "a1"));
        Assert.Throws<ArgumentNullException>(() => new IndexEntry("alpha", null!));
        Assert.Throws<ArgumentException>(() => new IndexEntry("", "a1"));
        Assert.Throws<ArgumentException>(() => new IndexEntry(" \t", "a1"));
        Assert.Throws<ArgumentException>(() => new IndexEntry("alpha"));
        Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", "a1", null!));
        Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", ""));
        Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", "has space"));
        Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", new string('a', 128)));
    }

    [Fact]
    public void AnEntry_keepsEachAnchorOnce_inTheOrderGiven_andCopiesTheArray()
    {
        var anchors = new[] { "b", "a", "b" };
        var entry = new IndexEntry("alpha", anchors);

        anchors[0] = "changed";

        Assert.Equal(new[] { "b", "a" }, entry.Anchors);
    }

    [Fact]
    public void ATermAddedTwice_isRefused_andANullEntryToo()
    {
        var index = new IndexElement();
        index.Add("alpha", "a1");

        Assert.Throws<ArgumentException>(() => index.Add(new IndexEntry("alpha", "a2")));
        Assert.Throws<ArgumentNullException>(() => index.Add((IndexEntry)null!));
        index.Add("Alpha", "a2");
        Assert.Equal(2, index.Entries.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("has/slash")]
    public void AnAnchorTheRuleRefuses_isNamedByItsPosition_andNeverByItsName(string bad)
    {
        var ex = Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", "a1", "a2", bad));

        Assert.StartsWith("Anchor 2 of the index entry is refused: ", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("(Parameter 'value')", ex.Message, StringComparison.Ordinal);
        if (bad.Length > 0) Assert.DoesNotContain(bad, ex.Message, StringComparison.Ordinal);
        Assert.Equal("anchors", ex.ParamName);
        Assert.IsType<ArgumentException>(ex.InnerException);
    }

    [Fact]
    public void AnAnchorThatIsTooLong_isNamedByItsPosition_withItsLength()
    {
        var ex = Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", "a1", new string('x', 128)));

        Assert.StartsWith("Anchor 1 of the index entry is refused: ", ex.Message, StringComparison.Ordinal);
        Assert.Contains("128 characters", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANullAnchor_isNamedByItsPosition()
    {
        var ex = Assert.Throws<ArgumentException>(() => new IndexEntry("alpha", "a1", null!));

        Assert.Equal("Anchor 1 of the index entry is null. (Parameter 'anchors')", ex.Message);
    }

    // ── A comparer that throws ───────────────────────────────────────────────

    private sealed class ThrowingComparer : IComparer<string>
    {
        public int Compare(string? x, string? y) => throw new NotSupportedException("boom");
    }

    [Fact]
    public void ATermComparerThatThrows_reachesTheCallerOfTheSave_insideTheSortsException()
    {
        var index = new IndexElement { EntryStyle = Entry, TermComparer = new ThrowingComparer() };
        index.Add("alpha", "a1").Add("beta", "b1");
        using var doc = Body(index);

        var first = Assert.Throws<InvalidOperationException>(() => Save(doc));
        var second = Assert.Throws<InvalidOperationException>(() => Save(doc));

        // The sort wraps what the comparer threw, and the exception is raised before any layout, so a
        // second save meets it again and not "cannot be saved again".
        Assert.IsType<NotSupportedException>(first.InnerException);
        Assert.Equal("boom", first.InnerException!.Message);
        Assert.IsType<NotSupportedException>(second.InnerException);
    }

    [Fact]
    public void ATermComparerThatThrows_isNeverCalled_forAnIndexOfOneEntry()
    {
        var index = new IndexElement { EntryStyle = Entry, TermComparer = new ThrowingComparer() };
        index.Add("alpha", "a1");
        using var doc = Body(index);

        Assert.Equal("alpha, 2", Printed(Save(doc)));
    }

    // ── Documented behaviours pinned (control spaces, first placement, order, gap) ──────────

    [Fact]
    public void ALabelWithControlWhiteSpaceInItsPrefix_printsSpaces()
    {
        using var doc = Body(
            Index(new IndexEntry("alpha", "a1")),
            d => d.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "p\n"));

        var shown = ContentStreamReadback.TextPlacements(LinkSupport.Content(Save(doc)))
            .Where(p => Math.Abs(p.FontSize - Entry.FontSize) < 1e-9 && p.Text.Length > 0)
            .Select(p => p.Text)
            .ToList();

        // The label is "p", a line feed and "2" in the range; it is shown with a space for the feed.
        Assert.Contains("p 2", shown);
        Assert.DoesNotContain(shown, t => t.Contains('\n'));
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("list")]
    [InlineData("table")]
    public void AnAnchorOfAnElementThatSplitsAcrossPages_isFoundOnThePageOfItsFirstPiece(string kind)
    {
        using var doc = Page();
        doc.Add(Index(new IndexEntry("alpha", "long")));
        doc.Add(new PageBreak());
        switch (kind)
        {
            case "paragraph":
                doc.Add(new Paragraph(string.Join(" ", Enumerable.Range(0, 900).Select(i => "w" + i)), Helv(9)) { Anchor = "long" });
                break;
            case "list":
                var list = new ListElement { Anchor = "long", DefaultStyle = Helv(9) };
                for (var i = 0; i < 70; i++) list.Add("w" + i);
                doc.Add(list);
                break;
            default:
                var table = new TableElement { Anchor = "long" }.SetColumnWidths(200);
                for (var i = 0; i < 70; i++) table.AddRow().AddCell("w" + i);
                doc.Add(table);
                break;
        }

        var pdf = Save(doc);
        var pages = PageTexts(pdf);

        // The element is on pages 2 and 3, and only the piece that holds its first line reports the
        // name, so the label is the page that line is on.
        Assert.True(pages.Length >= 3);
        Assert.Contains("w0 ", pages[1] + " ", StringComparison.Ordinal);
        Assert.DoesNotContain("w0 ", pages[2] + " ", StringComparison.Ordinal);
        Assert.Equal("alpha, 2", Printed(pdf));
    }

    [Fact]
    public void EntriesTheComparerCallsEqual_keepTheOrderTheyWereAdded_pastTheSortsInsertionLimit()
    {
        // 40 entries in 20 groups that differ only in case. A sort that is not stable moves entries
        // of a group past each other once the list is longer than the 16 an insertion sort takes.
        var index = new IndexElement { EntryStyle = Entry, TermComparer = StringComparer.OrdinalIgnoreCase, EntrySpacing = 0 };
        for (var g = 19; g >= 0; g--)
        {
            index.Add($"T{g:D2}", "a1");
            index.Add($"t{g:D2}", "a1");
        }

        using var doc = Body(index);
        var text = string.Join(" ", PageTexts(Save(doc)));

        var printed = System.Text.RegularExpressions.Regex.Matches(text, @"\b[Tt]\d\d\b").Select(m => m.Value);
        var expected = Enumerable.Range(0, 20).SelectMany(g => new[] { $"T{g:D2}", $"t{g:D2}" });
        Assert.Equal(expected, printed);
    }

    [Fact]
    public void AGapThatDoesNotFitBelowTheLastLineOfAPage_isDropped_andTheNextPageStartsAtItsTop()
    {
        // 30 pt of gap between lines of about 12.7 pt. A page of 380 pt holds some lines and then
        // has less than a gap left, so the next line starts the next page, whose first line is
        // where the first line of the first page is.
        var index = new IndexElement { EntryStyle = Entry, EntrySpacing = 30 };
        for (var i = 0; i < 20; i++) index.Add($"term {i:D2}", "a1");
        using var doc = Body(index);
        var pdf = Save(doc);

        var placements = ContentStreamReadback.TextPlacements(PreformattedSupport.PageContents(pdf)[1])
            .Where(p => Math.Abs(p.FontSize - Entry.FontSize) < 1e-9 && p.Text.StartsWith("term", StringComparison.Ordinal))
            .ToList();
        var first = ContentStreamReadback.TextPlacements(PreformattedSupport.PageContents(pdf)[0])
            .First(p => p.Text.StartsWith("term 00", StringComparison.Ordinal));

        Assert.NotEmpty(placements);
        Assert.Equal(first.Y, placements[0].Y, 3);
    }
}
