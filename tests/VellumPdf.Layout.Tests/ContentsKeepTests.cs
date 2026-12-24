// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #1041: a contents line stays on the page of a deeper line after it. A page is 300 x 400 pt with
/// 10 pt margins, so the content area is 380 pt high.
/// </summary>
public sealed class ContentsKeepTests
{
    // Levels 0 to 2 in every order a Depth of 3 can group: a chain of three, a skipped level, lines
    // of one level and a fall by two.
    private static readonly int[] Pattern = [0, 1, 2, 0, 2, 0, 0, 1, 1, 0, 1, 2];

    private static readonly int[] Levels = [.. Enumerable.Range(0, 6).SelectMany(_ => Pattern)];

    private static string Title(int n) =>
        n % 7 == 3
            ? $"H{n} a title that is long enough to take a second line in the contents of this page"
            : $"H{n} title";

    private static Document Contents(
        double filler, int[] levels, bool tagged, double entrySpacing = 2, int depth = 3,
        Func<int, string>? title = null, TextStyle? entry = null, bool heading = false)
    {
        var doc = Page();
        doc.Tagged = tagged;
        doc.Add(new Paragraph("filler", Entry) { Margins = new EdgeInsets(filler, 0, 0, 0) });
        if (heading) doc.Add(new Paragraph("Contents", Entry) { KeepWithNext = true });
        doc.Add(new TableOfContents
        {
            Depth = depth,
            EntryStyle = entry ?? Entry,
            EntrySpacing = entrySpacing,
            SpaceAfter = 6,
            Leader = TabLeader.None,
        });
        for (var n = 0; n < levels.Length; n++)
            doc.Add(new Heading((title ?? Title)(n), Entry) { Level = levels[n], Anchor = $"h{n}" });
        return doc;
    }

    // The page of each contents line, in line order. The headings hold no link.
    private static int[] LinePages(byte[] pdf, int lines)
    {
        var pages = new int[lines];
        Array.Fill(pages, -1);
        foreach (var link in PageLinks(pdf))
        {
            var n = int.Parse(link.Dest.AsSpan(1), CultureInfo.InvariantCulture);
            if (pages[n] < 0) pages[n] = link.Page;
        }

        Assert.DoesNotContain(-1, pages);
        return pages;
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 25)]
    public void NoPageEndsBetweenALineAndADeeperOne(bool tagged, double entrySpacing)
    {
        for (var filler = 0; filler <= 360; filler += 4)
        {
            var pages = LinePages(Save(Contents(filler, Levels, tagged, entrySpacing)), Levels.Length);

            for (var n = 0; n + 1 < Levels.Length; n++)
            {
                if (Levels[n + 1] > Levels[n])
                    Assert.True(pages[n] == pages[n + 1], $"filler {filler}: the page ends after line {n}");
                Assert.True(pages[n + 1] >= pages[n]);
            }
        }
    }

    // The lines a move pushes on change the pages of the headings; each line still prints the page
    // its heading is on.
    [Fact]
    public void EveryLinePrintsThePageOfItsHeadingAfterTheMove()
    {
        for (var filler = 0; filler <= 360; filler += 12)
        {
            var pdf = Save(Contents(filler, Levels, tagged: false));
            var texts = PageTexts(pdf);
            var pages = LinePages(pdf, Levels.Length);
            for (var n = 0; n < Levels.Length; n++)
            {
                if (n % 7 == 3) continue;
                // The heading stands after the contents, so its own page is the last that holds its title.
                var label = (Array.FindLastIndex(texts, text => text.Contains($"H{n} title", StringComparison.Ordinal)) + 1)
                    .ToString(CultureInfo.InvariantCulture);
                Assert.Contains($"H{n} title {label}", texts[pages[n]], StringComparison.Ordinal);
            }
        }
    }

    // No line is followed by a deeper one, so there is no group: the pages end where they end for
    // lines that are all of one level.
    [Fact]
    public void LinesWithNoDeeperLineAfterThemFillEachPage()
    {
        int[] falling = [.. Enumerable.Range(0, 60).Select(n => 2 - n / 20)];
        for (var filler = 0; filler <= 360; filler += 12)
        {
            var one = LinePages(Save(Contents(filler, new int[60], tagged: false, title: n => $"H{n} title")), 60);
            var fall = LinePages(Save(Contents(filler, falling, tagged: false, title: n => $"H{n} title")), 60);

            Assert.Equal(one, fall);
        }
    }

    // A heading of the caller's that keeps with the contents moves with the first group.
    [Fact]
    public void AKeptParagraphBeforeTheContentsMovesWithTheFirstGroup()
    {
        for (var filler = 300; filler <= 350; filler += 2)
        {
            var pdf = Save(Contents(filler, [0, 1, 2], tagged: false, title: n => $"H{n} title", heading: true));
            var pages = LinePages(pdf, 3);

            Assert.Equal(pages[0], pages[2]);
            Assert.Equal(pages[0], PageHolding(PageTexts(pdf), "Contents"));
        }
    }

    // Three lines of 130 pt type do not fit one page together: the request is dropped, the lines
    // fall where the room ends, and nothing is reported.
    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    public void AGroupThatNoPageHoldsIsPlacedWhereItFalls(double filler)
    {
        var doc = Contents(filler, [0, 1, 2], tagged: false, title: n => $"H{n}", entry: Helv(130));

        var pages = LinePages(Save(doc), 3);

        Assert.Equal(0, pages[0]);
        Assert.True(pages[2] > pages[0]);
        Assert.DoesNotContain(doc.Diagnostics, r => r.Code == LayoutDiagnosticCode.KeepWithNextRelaxed);
    }
}
