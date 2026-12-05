// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Documents of two seeded generators whose pagination cycles with several lines moving at once
/// (#294), pinned so the lines a cycle message names, and the history each is given, cannot
/// drift. Each builds a table of contents, an index or both beside page references. The seeds are
/// pinned to the sequence <see cref="Random"/> gave on net10.0 and net11.0, which the tests run
/// on. Another runtime version may give another sequence, and the seeds are then replaced.
/// </summary>
public sealed class GeneratedContentsSeedTests
{
    private static string Words(Random r, int n)
    {
        var w = new StringBuilder();
        for (var k = 0; k < n; k++)
        {
            if (k > 0) w.Append(' ');
            w.Append(new string((char)('a' + r.Next(26)), 1 + r.Next(9)));
        }

        return w.ToString();
    }

    private static Document Build(int seed)
    {
        var r = new Random(seed);
        var d = Page();
        switch (r.Next(4))
        {
            case 1:
                d.PageLabel = new PageLabelRange(
                    PdfPageLabelStyle.LowerRoman, null, 1 + r.Next(10));
                break;
            case 2:
                d.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "p", 1 + r.Next(12));
                break;
            case 3:
                d.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, null, 7 + r.Next(5));
                break;
        }

        var anchors = new List<string>();
        var kind = r.Next(3);
        var tocAt = kind != 1 ? r.Next(3) : -1;
        var indexAt = kind != 0 ? r.Next(3) : -1;
        var refs = r.Next(3);
        var n = 4 + r.Next(14);
        var pendingIndex = new List<IndexElement>();

        void AddToc()
        {
            d.Add(new TableOfContents
            {
                EntryStyle = Helv(9 + r.Next(4)),
                EntrySpacing = r.Next(3) * 2,
                Leader = r.Next(2) == 0 ? TabLeader.Dots : TabLeader.None,
                Depth = 1 + r.Next(4),
            });
        }

        IndexElement NewIndex()
        {
            var ix = new IndexElement
            {
                EntryStyle = Helv(9 + r.Next(4)),
                EntrySpacing = r.Next(3) * 2,
            };
            pendingIndex.Add(ix);
            return ix;
        }

        if (tocAt == 0) AddToc();
        if (indexAt == 0) d.Add(NewIndex());
        var headings = 0;
        for (var k = 0; k < n; k++)
        {
            if (k == n / 2 && tocAt == 1) AddToc();
            if (k == n / 2 && indexAt == 1) d.Add(NewIndex());
            switch (r.Next(7))
            {
                case 0:
                case 1:
                    {
                        var title = new string('x', 2 + r.Next(55));
                        var own = r.Next(2) == 0 ? "h" + k : null;
                        var h = new Heading("H" + k, Helv(10 + r.Next(8)))
                        {
                            BookmarkTitle = title,
                            Level = r.Next(3),
                            Anchor = own,
                        };
                        if (own is not null) anchors.Add(own);
                        d.Add(h);
                        headings++;
                        break;
                    }

                case 2:
                    d.Add(new Paragraph("f", Helv(9))
                    {
                        Margins = new EdgeInsets(r.Next(330), 0, 0, 0),
                    });
                    break;
                case 3:
                    if (r.Next(3) == 0) d.Add(new PageBreak());
                    else goto default;
                    break;
                case 4:
                    if (refs > 0 && anchors.Count > 0)
                    {
                        var a = anchors[r.Next(anchors.Count)];
                        d.Add(new Paragraph(
                        [
                            new TextRun(Words(r, 1 + r.Next(8)) + " ", Helv(10)),
                            TextRun.PageReference(a, Helv(10)),
                        ]));
                    }
                    else goto default;
                    break;
                default:
                    {
                        var text = Words(r, 1 + r.Next(40));
                        var style = Helv(9 + r.Next(3));
                        var own = r.Next(2) == 0 ? "p" + k : null;
                        d.Add(new Paragraph(text, style) { Anchor = own });
                        if (own is not null) anchors.Add(own);
                        break;
                    }
            }
        }

        if (tocAt >= 0 && headings == 0) d.Add(new Heading("Last", Helv(12)) { Level = 0 });
        if (tocAt == 2) AddToc();
        if (indexAt == 2) d.Add(NewIndex());
        if (anchors.Count == 0)
        {
            d.Add(new Paragraph("anchor", Helv(10)) { Anchor = "z" });
            anchors.Add("z");
        }

        foreach (var ix in pendingIndex)
        {
            var terms = 1 + r.Next(6);
            for (var t = 0; t < terms; t++)
            {
                var count = 1 + r.Next(Math.Min(5, anchors.Count));
                var picked = Enumerable.Range(0, count)
                    .Select(_ => anchors[r.Next(anchors.Count)])
                    .ToArray();
                ix.Add("t" + t + new string('x', r.Next(50)), picked);
            }
        }

        return d;
    }

    [Fact]
    public void ADocumentWhoseIndexLinesCycleTogether_namesThreeLinesEachWithItsOwnHistory()
    {
        using var doc = Build(4502);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the text for 't2{new string('x', 6)}' read '1', 'p10', 'p10, p11', 'p10'; " +
            $"the text for 't3{new string('x', 39)}' read '1', 'p10, p11', 'p11', 'p10, p11'; " +
            $"the text for 't4{new string('x', 30)}' read '1', 'p10, p11', 'p11', 'p10, p11', " +
            "and 1 more.",
            ex.Message);
    }

    // The second generator: label widths that change (roman numerals, 9 to 10, 99 to 100), headings
    // and index targets near a page foot, and a table, index and page references whose lines wrap
    // when a label is wider. The order of the calls on the generator is part of what a seed means.
    private static Document BuildNearTheFoot(int seed)
    {
        var r = new Random(seed);
        var d = Page();
        switch (r.Next(5))
        {
            case 0:
                d.PageLabel = new PageLabelRange(
                    PdfPageLabelStyle.LowerRoman, null, 1 + r.Next(40));
                break;
            case 1:
                d.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
                break;
            case 2:
                d.PageLabel = new PageLabelRange(
                    PdfPageLabelStyle.Decimal, null, r.Next(2) == 0 ? 9 : 99);
                break;
            case 3:
                d.PageLabel = new PageLabelRange(PdfPageLabelStyle.UpperRoman, "p", 1 + r.Next(20));
                break;
            default:
                d.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 3 + r.Next(6));
                break;
        }

        var entry = Helv(10 + r.Next(3));
        var heads = new List<string>();
        var count = 1 + r.Next(4);
        for (var k = 0; k < count; k++) heads.Add("h" + k);
        var useToc = r.Next(3) != 0;
        var useIndex = r.Next(3) != 0 || !useToc;
        var refs = r.Next(3);
        if (useToc)
        {
            d.Add(new TableOfContents
            {
                EntryStyle = entry,
                EntrySpacing = 0,
                Leader = r.Next(2) == 0 ? TabLeader.None : TabLeader.Dots,
            });
        }

        IndexElement? index = null;
        if (useIndex && r.Next(2) == 0)
        {
            index = new IndexElement { EntryStyle = entry, EntrySpacing = 0 };
            d.Add(index);
        }

        for (var k = 0; k < refs; k++)
        {
            d.Add(new Paragraph(
            [
                new TextRun(new string('x', 30 + r.Next(25)) + " ", entry),
                TextRun.PageReference(heads[r.Next(count)], entry),
            ]));
        }

        var h = 0;
        var blocks = 1 + r.Next(3);
        for (var b = 0; b < blocks && h < count; b++)
        {
            d.Add(new Paragraph("filler", Helv(9))
            {
                Margins = new EdgeInsets(200 + r.NextDouble() * 170, 0, 0, 0),
            });
            var take = b == blocks - 1 ? count - h : 1 + r.Next(count - h);
            for (var t = 0; t < take; t++, h++)
            {
                var style = Helv(10 + r.Next(8));
                var title = new string('x', 38 + r.Next(18)) + (char)('a' + h);
                _ = r.Next(2);
                var above = r.Next(3) * 4;
                d.Add(new Heading("H" + h, style)
                {
                    BookmarkTitle = title,
                    Anchor = heads[h],
                    Margins = new EdgeInsets(above, 0, 0, 0),
                });
            }
        }

        if (useIndex && index is null)
        {
            index = new IndexElement { EntryStyle = entry, EntrySpacing = 0 };
            d.Add(index);
        }

        if (index is not null)
        {
            var terms = 1 + r.Next(4);
            for (var t = 0; t < terms; t++)
            {
                var anchors = 1 + r.Next(Math.Min(3, count));
                index.Add(
                    "t" + t + new string('x', 38 + r.Next(16)),
                    Enumerable.Range(0, anchors).Select(_ => heads[r.Next(count)]).ToArray());
            }
        }

        return d;
    }

    [Fact]
    public void ACycleOfThreePasses_namesTheReferenceThatMovesInTheMiddleOfIt()
    {
        using var doc = BuildNearTheFoot(10325);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        // 'h1' read pIX, pX, pIX: it moves in the middle of the three passes that repeat, and
        // only a message that spans them names it.
        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: the page reference to 'h0' on TableOfContents 0 read " +
            "'1', 'pVIII', 'pIX', 'pIX', 'pVIII'; " +
            "the page reference to 'h1' on TableOfContents 0 read " +
            "'1', 'pIX', 'pX', 'pIX', 'pIX'; " +
            $"the text for 't0{new string('x', 38)}' read " +
            "'1', 'pVIII, pIX', 'pIX, pX', 'pIX', 'pVIII, pIX', and 3 more.",
            ex.Message);
    }

    [Fact]
    public void AnIndexLineWhoseLabelsStandStillWhileItsLinksMove_isNamedForItsLinks()
    {
        using var doc = BuildNearTheFoot(13420);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            $"passes back: the text for 't0{new string('x', 50)}' read " +
            "'1', 'pX, pXI', 'pXI', 'pX, pXI'; " +
            $"the links of the labels for 't2{new string('x', 53)}' read " +
            "'h0', 'h0, h3', 'h0, h1', 'h0, h3'.",
            ex.Message);
    }
}
