// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #1041: a contents line stays on the page of a deeper line after it, except in the table's first
/// group. A page is 300 x 400 pt with 10 pt margins, so the content area is 380 pt high.
/// </summary>
public sealed class ContentsKeepTests
{
    // A chain of three, a skipped level, lines of one level, a fall by two and a group of the
    // levels 1 and 2.
    private static readonly int[] Pattern = [0, 1, 2, 0, 2, 0, 0, 1, 1, 2, 0, 1, 2];

    private static readonly int[] Levels = [.. Enumerable.Range(0, 6).SelectMany(_ => Pattern)];

    private static string Title(int n) =>
        n % 7 == 3
            ? $"H{n} a title that is long enough to take a second line in the contents of this page"
            : $"H{n} title";

    private static Document Contents(
        double filler, int[] levels, bool tagged = false, double entrySpacing = 2, int depth = 3,
        Func<int, string>? title = null, TextStyle? entry = null, IReadOnlyList<TextStyle>? styles = null,
        Heading? above = null, Func<int, bool>? listed = null)
    {
        var doc = Page();
        doc.Tagged = tagged;
        doc.Add(new Paragraph("filler", Entry) { Margins = new EdgeInsets(filler, 0, 0, 0) });
        if (above is not null) doc.Add(above);
        doc.Add(new TableOfContents
        {
            Depth = depth,
            EntryStyle = entry ?? Entry,
            LevelStyles = styles,
            EntrySpacing = entrySpacing,
            SpaceAfter = 6,
            Leader = TabLeader.None,
        });
        for (var n = 0; n < levels.Length; n++)
        {
            doc.Add(new Heading((title ?? Title)(n), Entry)
            {
                Level = levels[n],
                Anchor = $"h{n}",
                InContents = listed?.Invoke(n) ?? true,
            });
        }

        return doc;
    }

    // The page of each line of the table, by heading number. The headings hold no link.
    private static SortedDictionary<int, int> LinePages(byte[] pdf)
    {
        var pages = new SortedDictionary<int, int>();
        foreach (var link in PageLinks(pdf))
            pages.TryAdd(int.Parse(link.Dest.AsSpan(1), CultureInfo.InvariantCulture), link.Page);
        return pages;
    }

    private static string PerPage(IEnumerable<int> pages) =>
        string.Join(",", pages.GroupBy(p => p).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"));

    [Theory]
    [InlineData(false, 2, 3, false, false)]
    [InlineData(true, 2, 3, false, false)]
    [InlineData(false, 0, 3, false, false)]
    [InlineData(false, 25, 3, false, false)]
    [InlineData(false, 2, 2, false, false)]
    [InlineData(false, 2, 3, true, false)]
    [InlineData(false, 2, 3, false, true)]
    public void NoPageEndsInsideAGroupAfterTheFirst(
        bool tagged, double entrySpacing, int depth, bool levelStyles, bool fitExact)
    {
        // With depth 2 every eleventh heading is also left out, so the lines are not the headings.
        Func<int, bool> listed = n => depth == 3 || n % 11 != 5;
        TextStyle[]? styles = levelStyles ? [Helv(18), Helv(11), Helv(8)] : null;
        var lines = Enumerable.Range(0, Levels.Length).Where(n => Levels[n] < depth && listed(n)).ToArray();
        var firstGroup = 0;
        while (Levels[lines[firstGroup + 1]] > Levels[lines[firstGroup]]) firstGroup++;

        for (var filler = 0; filler <= 360; filler += 4)
        {
            using var doc = Contents(
                filler, Levels, tagged, entrySpacing, depth, styles: styles, listed: listed);
            doc.FitExactHeights = fitExact;
            var pages = LinePages(Save(doc));

            Assert.Equal(lines, pages.Keys);
            for (var k = firstGroup; k + 1 < lines.Length; k++)
            {
                var (line, next) = (lines[k], lines[k + 1]);
                if (Levels[next] > Levels[line])
                    Assert.True(pages[line] == pages[next], $"filler {filler}: the page ends after line {line}");
                Assert.True(pages[next] >= pages[line]);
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
            var pdf = Save(Contents(filler, Levels));
            var texts = PageTexts(pdf);
            var pages = LinePages(pdf);
            for (var n = 0; n < Levels.Length; n++)
            {
                if (n % 7 == 3) continue;
                // The heading stands after the contents, so its own page is the last that holds its title.
                var label = (Array.FindLastIndex(texts, text => text.Contains($"H{n} title", StringComparison.Ordinal)) + 1)
                    .ToString(CultureInfo.InvariantCulture);
                Assert.Matches(new Regex($"H{n} title {label}(?![0-9])"), texts[pages[n]]);
            }
        }
    }

    // Page ends that are not inside a group, or that no rule moves: the lines of each page are
    // those of 2.4.0-preview.1, read from the build before this change.
    [Theory]
    [InlineData("one level", "0:24,1:25,2:11")]
    [InlineData("falling levels", "0:24,1:25,2:11")]
    [InlineData("a page end between two groups", "0:24,1:16")]
    [InlineData("depth 1", "0:24,1:6")]
    public void ThePagesOfAListWithNoDividedGroupAreAsBefore(string list, string expected)
    {
        int[] levels = list switch
        {
            "one level" => new int[60],
            "falling levels" => [.. Enumerable.Range(0, 60).Select(n => 2 - n / 20)],
            "a page end between two groups" => [.. Enumerable.Range(0, 40).Select(n => n % 2)],
            _ => Levels,
        };
        var pages = LinePages(Save(Contents(
            0, levels, depth: list == "depth 1" ? 1 : 3, title: n => $"H{n} title")));

        Assert.Equal(expected, PerPage(pages.Values));
    }

    [Fact]
    public void ThePagesOfAnIndexAreAsBefore()
    {
        var index = new IndexElement { EntryStyle = Entry };
        for (var n = 0; n < 60; n++) index.Add($"term {n:D2}", "a1");
        using var doc = Page();
        doc.Add(index);
        doc.Add(new Paragraph("body", Entry) { Anchor = "a1" });

        var links = PageLinks(Save(doc));

        Assert.Equal("0:25,1:25,2:10", PerPage(links.Select(l => l.Page)));
    }

    // The first group is placed where it falls, so the heading above the table keeps the lines it
    // had under it, whether or not it asks for KeepWithNext.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheHeadingAboveTheTableKeepsTheLinesUnderIt(bool keepWithNext)
    {
        var above = new Heading("Contents", Entry) { KeepWithNext = keepWithNext, InContents = false };
        using var doc = Contents(316, [0, 1, 2], title: n => $"H{n} title", above: above);

        var pdf = Save(doc);

        Assert.Equal(0, PageHolding(PageTexts(pdf), "Contents"));
        Assert.Equal([0, 0, 1], LinePages(pdf).Values);
        Assert.DoesNotContain(doc.Diagnostics, r => r.Code == LayoutDiagnosticCode.KeepWithNextRelaxed);
    }

    // The second to fourth lines are one group of 130 pt type, which no page holds: the lines fall
    // where the room ends.
    [Theory]
    [InlineData(0, "0:2,1:1,2:1")]
    [InlineData(200, "0:1,1:1,2:1,3:1")]
    public void AGroupThatNoPageHoldsIsPlacedWhereItFalls(double filler, string expected)
    {
        using var doc = Contents(filler, [0, 0, 1, 2], title: n => $"H{n}", entry: Helv(130));

        var pages = LinePages(Save(doc));

        Assert.Equal(expected, PerPage(pages.Values));
        Assert.DoesNotContain(doc.Diagnostics, r => r.Code == LayoutDiagnosticCode.KeepWithNextRelaxed);
    }
}
