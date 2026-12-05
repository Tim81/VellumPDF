// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A document of a seeded generator whose pagination cycles with several index lines moving at
/// once (#294), pinned so the lines a cycle message names, and the history each is given, cannot
/// drift. The generator builds a table of contents, an index or both beside page references; the
/// seed fixes every choice, because <see cref="Random"/> with a seed yields the same sequence on
/// every runtime this library targets.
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
}
