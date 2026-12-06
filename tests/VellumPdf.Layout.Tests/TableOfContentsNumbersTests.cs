// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A table of contents line prints the number its heading draws, inside the link, when the document
/// sets <see cref="Document.HeadingNumbering"/>. Expected texts are worked out by hand from the
/// levels; the heading's own drawn text is read back beside each line, so a line is compared with
/// what the heading shows and not with the code that builds either.
/// </summary>
public sealed class TableOfContentsNumbersTests
{
    private const double ContentLeft = 10;
    private const double ContentRight = 290;
    private const double HeadingSize = 16;

    private static Heading H(
        string title, int level = 0, string? anchor = null, string? bookmark = null, bool numbered = true,
        bool inContents = true) =>
        new(title, Helv(HeadingSize))
        {
            Level = level,
            Anchor = anchor,
            BookmarkTitle = bookmark,
            Numbered = numbered,
            InContents = inContents,
        };

    // The table, then Alpha (a), Alpha one (a1), Beta (b), Beta one (b1) each on its own page: the
    // headings are on pages 2 to 5.
    private static Document Outline(HeadingNumbering? numbering, TableOfContents? toc = null, bool tableFirst = true)
    {
        var doc = Page();
        doc.HeadingNumbering = numbering;
        if (tableFirst) doc.Add(toc ?? new TableOfContents { EntryStyle = Entry });
        foreach (var (title, level, anchor) in new[] { ("Alpha", 0, "a"), ("Alpha one", 1, "a1"), ("Beta", 0, "b"), ("Beta one", 1, "b1") })
        {
            doc.Add(new PageBreak());
            doc.Add(H(title, level, anchor));
        }

        if (!tableFirst)
        {
            doc.Add(new PageBreak());
            doc.Add(toc ?? new TableOfContents { EntryStyle = Entry });
        }

        return doc;
    }

    // What each line shows, as the placements of the entry size: the title text exactly as drawn
    // (a trailing space is the one before the leader), then the label.
    private static List<(string Title, string Label, double TitleX, double LabelX)> Lines(byte[] pdf)
    {
        var shown = ContentStreamReadback.TextPlacements(LinkSupport.Content(pdf))
            .Where(p => Math.Abs(p.FontSize - Entry.FontSize) < 1e-9 && p.Text.Length > 0)
            .ToList();
        var lines = new List<(string, string, double, double)>();
        var i = 0;
        while (i < shown.Count)
        {
            // A wrapped title is several placements; the label is the placement at the right edge.
            var title = shown[i].Text;
            var x = shown[i].X;
            i++;
            while (i < shown.Count && shown[i].X < 100) title += "\n" + shown[i++].Text;
            lines.Add((title, shown[i].Text, x, shown[i].X));
            i++;
        }

        return lines;
    }

    // The text each heading draws, in order (the placements at the heading size).
    private static List<string> Drawn(byte[] pdf) =>
        [.. ContentStreamReadback.TextPlacements(LinkSupport.Content(pdf))
            .Where(p => Math.Abs(p.FontSize - HeadingSize) < 1e-9 && p.Text.Length > 0)
            .Select(p => p.Text)];

    // The link of each line's title, top to bottom: the annotation that starts in the left half.
    private static List<LinkSupport.Link> TitleLinks(byte[] pdf) =>
        [.. LinkSupport.Links(pdf).Where(l => l.Dest is not null && l.X0 < 150).OrderByDescending(l => l.Y1).ThenBy(l => l.X0)];

    private static HeadingNumberFormat[] Formats(string name) => name switch
    {
        "decimal" => [HeadingNumberFormat.Decimal],
        "roman-alpha" => [HeadingNumberFormat.UpperRoman, HeadingNumberFormat.LowerAlpha],
        "lower-roman-upper-alpha" => [HeadingNumberFormat.LowerRoman, HeadingNumberFormat.UpperAlpha],
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Theory]
    [InlineData("decimal", "", "1 Alpha|1.1 Alpha one|2 Beta|2.1 Beta one")]
    [InlineData("decimal", ".", "1. Alpha|1.1. Alpha one|2. Beta|2.1. Beta one")]
    [InlineData("roman-alpha", "", "I Alpha|I.a Alpha one|II Beta|II.a Beta one")]
    [InlineData("lower-roman-upper-alpha", ")", "i) Alpha|i.A) Alpha one|ii) Beta|ii.A) Beta one")]
    public void ALine_printsTheNumberTheHeadingDraws_andLinksFromItsFirstCharacter(string formats, string suffix, string expected)
    {
        using var doc = Outline(new HeadingNumbering { Formats = Formats(formats), Suffix = suffix });

        var pdf = Save(doc);

        var lines = Lines(pdf);
        var want = expected.Split('|');
        Assert.Equal(want, lines.Select(l => l.Title.TrimEnd()));
        Assert.Equal(new[] { "2", "3", "4", "5" }, lines.Select(l => l.Label));

        // The heading draws the same text above the line's title, so the line is not the code's own idea of it.
        Assert.Equal(want, Drawn(pdf));

        // Each title link starts at the line's left edge and ends where the printed number and
        // title end, so the number is inside the link, and goes to the heading it lists.
        var links = TitleLinks(pdf);
        Assert.Equal(new[] { "a", "a1", "b", "b1" }, links.Select(l => l.Dest));
        var levels = new[] { 0, 1, 0, 1 };
        for (var i = 0; i < lines.Count; i++)
        {
            Assert.Equal(ContentLeft + (levels[i] * 14), links[i].X0, 3);
            Assert.Equal(links[i].X0 + Entry.MeasureString(lines[i].Title), links[i].X1, 3);
            Assert.Equal(ContentRight, lines[i].LabelX + Entry.MeasureString(lines[i].Label), 3);
        }
    }

    [Fact]
    public void ATableAfterItsHeadings_printsTheSameNumbers()
    {
        using var doc = Outline(new HeadingNumbering { Suffix = "." }, tableFirst: false);

        var pdf = Save(doc);

        Assert.Equal(
            new[] { "1. Alpha", "1.1. Alpha one", "2. Beta", "2.1. Beta one" },
            Lines(pdf).Select(l => l.Title.TrimEnd()));
        Assert.Equal(new[] { "a", "a1", "b", "b1" }, TitleLinks(pdf).Select(l => l.Dest));
    }

    [Fact]
    public void ABookmarkTitle_isPrintedAfterTheNumber_andTheOutlineKeepsItAlone()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering { Suffix = "." };
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha", 0, bookmark: "Alpha, short"));
        doc.Add(H("Beta", 0));

        var pdf = Save(doc);

        Assert.Equal(new[] { "1. Alpha, short", "2. Beta" }, Lines(pdf).Select(l => l.Title.TrimEnd()));

        // The outline is what it was: the bookmark title as given, and the number plus text without one.
        var outline = Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Title \(([^)]*)\)")
            .Select(m => m.Groups[1].Value.Replace("\0", "", StringComparison.Ordinal).Replace("\u00fe\u00ff", "", StringComparison.Ordinal)).ToList();
        Assert.Contains("Alpha, short", outline);
        Assert.DoesNotContain("1. Alpha, short", outline);
        Assert.Contains("2. Beta", outline);
    }

    [Fact]
    public void AHeadingAddedTwice_printsTheNumberOfEachPlacement_andLinksToIt()
    {
        var twice = H("Twice");
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(twice);
        doc.Add(new PageBreak());
        doc.Add(H("Other"));
        doc.Add(new PageBreak());
        doc.Add(twice);

        var pdf = Save(doc);

        var lines = Lines(pdf);
        Assert.Equal(new[] { "1 Twice", "2 Other", "3 Twice" }, lines.Select(l => l.Title.TrimEnd()));
        Assert.Equal(new[] { "2", "3", "4" }, lines.Select(l => l.Label));

        // Each line links to the placement its number belongs to: its destination is on the page its label names.
        var dests = GeneratedContentsSupport.Dests(pdf);
        var links = TitleLinks(pdf);
        Assert.Equal(3, links.Count);
        Assert.Equal(3, links.Select(l => l.Dest).Distinct().Count());
        for (var i = 0; i < 3; i++)
            Assert.Equal(int.Parse(lines[i].Label, CultureInfo.InvariantCulture) - 1, dests[links[i].Dest!]);
    }

    [Fact]
    public void AHeadingWithNumberedFalse_isListedWithoutANumber_andTakesNoPartInTheCount()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Aside", numbered: false));
        doc.Add(H("Beta"));

        var pdf = Save(doc);

        Assert.Equal(new[] { "1 Alpha", "Aside", "2 Beta" }, Lines(pdf).Select(l => l.Title.TrimEnd()));
    }

    [Fact]
    public void AHeadingNotListed_andOneBelowTheDepth_stillCountInTheNumbers()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { Depth = 1, EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Deeper", 1));
        doc.Add(H("Hidden", inContents: false));
        doc.Add(H("Beta"));

        var pdf = Save(doc);

        Assert.Equal(new[] { "1 Alpha", "3 Beta" }, Lines(pdf).Select(l => l.Title.TrimEnd()));

        // The headings that are not listed draw their numbers, and are counted.
        Assert.Equal(new[] { "1 Alpha", "1.1 Deeper", "2 Hidden", "3 Beta" }, Drawn(pdf));
    }

    [Fact]
    public void ALevelFiveHeading_isListedByADepthSixTable_withItsSixPartNumber()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { Depth = 6, IndentPerLevel = 4, EntryStyle = Entry });
        doc.Add(new PageBreak());
        for (var level = 0; level <= 5; level++) doc.Add(H("L" + level, level));

        var pdf = Save(doc);

        var want = new[] { "1 L0", "1.1 L1", "1.1.1 L2", "1.1.1.1 L3", "1.1.1.1.1 L4", "1.1.1.1.1.1 L5" };
        Assert.Equal(want, Lines(pdf).Select(l => l.Title.TrimEnd()));
        Assert.Equal(want, Drawn(pdf));
    }

    [Fact]
    public void ASaveRefusedAfterTheLinesAreBuilt_leavesTheNextSaveToCountFromTheElements()
    {
        // The trailing labelled break is refused by the navigation walk, which runs after the lines
        // are built, so the first save fails with the lines of a numbering that is then replaced.
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering { Suffix = "." };
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Alpha one", 1));
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("no element follows it", ex.Message, StringComparison.Ordinal);

        doc.HeadingNumbering = new HeadingNumbering { Suffix = "-", Formats = [HeadingNumberFormat.UpperRoman] };
        doc.Add(H("Beta"));

        Assert.Equal(
            new[] { "I- Alpha", "I.I- Alpha one", "II- Beta" },
            Lines(Save(doc)).Select(l => l.Title.TrimEnd()));
    }

    [Fact]
    public void TheHeadingThatTitlesTheTable_isNumberedByDefault_andTakesOne()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new Heading("Contents", Helv(18)));
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Beta"));

        var pdf = Save(doc);

        // The table lists the contents heading too, and the next heading takes 2.
        Assert.Equal(new[] { "1 Contents", "2 Alpha", "3 Beta" }, Lines(pdf).Select(l => l.Title.TrimEnd()));
        Assert.Equal(new[] { "2 Alpha", "3 Beta" }, Drawn(pdf));
        Assert.Equal(
            new[] { "1 Contents" },
            ContentStreamReadback.TextPlacements(LinkSupport.Content(pdf))
                .Where(p => Math.Abs(p.FontSize - 18) < 1e-9).Select(p => p.Text));
    }

    [Fact]
    public void TheHeadingThatTitlesTheTable_withNumberedFalse_leavesTheNextHeadingOne()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new Heading("Contents", Helv(18)) { Numbered = false, InContents = false });
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Beta"));

        var pdf = Save(doc);

        Assert.Equal(new[] { "1 Alpha", "2 Beta" }, Lines(pdf).Select(l => l.Title.TrimEnd()));
    }

    [Fact]
    public void AControlCharacterInTheNumber_isReadAsASpace_andTheTabStopStaysAtTheRightEdge()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering { Separator = "\t", TitleSeparator = "\t" };
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("Alpha one", 1));

        var pdf = Save(doc);

        var lines = Lines(pdf);
        Assert.Equal(new[] { "1 Alpha", "1 1 Alpha one" }, lines.Select(l => l.Title.TrimEnd()));
        Assert.Equal(new[] { "1 Alpha", "1 1 Alpha one" }, Drawn(pdf));
        foreach (var line in lines)
            Assert.Equal(ContentRight, line.LabelX + Entry.MeasureString(line.Label), 3);
    }

    [Fact]
    public void AWrappedLine_hangsUnderTheNumber_asItDidUnderTheTitle()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering { Suffix = "." };
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(H("Alpha"));
        doc.Add(H("A very long title of a second level heading that wraps around the line at least twice over", 1));

        var pdf = Save(doc);

        var shown = ContentStreamReadback.TextPlacements(LinkSupport.Content(pdf))
            .Where(p => Math.Abs(p.FontSize - 11) < 1e-9 && p.X < 100).ToList();
        Assert.Equal("1.1. A very long title of a second level heading that", shown[1].Text);
        Assert.Equal("wraps around the line at least twice over ", shown[2].Text);
        Assert.Equal(shown[1].X, shown[2].X, 6);
        Assert.Equal(ContentLeft + 14, shown[2].X, 6);

        // The long title is two links, one for each line it wraps to, both at the level's left edge.
        var links = TitleLinks(pdf);
        Assert.Equal(new[] { ContentLeft, ContentLeft + 14, ContentLeft + 14 }, links.Select(l => l.X0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void ANumberedHeadingWithAnEmptyTitle_isStillRefused_asIsAnUnnumberedOne(string title)
    {
        foreach (var numbered in new[] { true, false })
        {
            using var doc = Page();
            doc.HeadingNumbering = new HeadingNumbering();
            doc.Add(new TableOfContents { EntryStyle = Entry });
            doc.Add(H("Alpha"));
            doc.Add(H(title, numbered: numbered));

            var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

            Assert.Contains("Heading 2 with an empty title", ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("nothing to click", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ABookmarkTitleOfWhiteSpace_isRefusedForANumberedHeading()
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(H("Alpha", bookmark: " "));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("Heading 1 with an empty title", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(-1)]
    public void ANumberedHeadingAtALevelTheNumberingRefuses_isRefusedByTheNumberingNotByTheTable(int level)
    {
        using var doc = Page();
        doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(H("Alpha"));
        doc.Add(H("Odd", level));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("is numbered, but a level below 0 or above 5", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARomanPartPast3999_isRefusedWithOrWithoutATable_andTheNextSaveCountsAgain()
    {
        string Refusal(bool withTable)
        {
            using var doc = Page();
            doc.HeadingNumbering = new HeadingNumbering { Formats = [HeadingNumberFormat.UpperRoman], Start = 3999 };
            if (withTable) doc.Add(new TableOfContents { EntryStyle = Entry });
            doc.Add(H("Alpha"));
            doc.Add(H("Beta"));
            return Assert.Throws<InvalidOperationException>(() => Save(doc)).Message;
        }

        foreach (var withTable in new[] { false, true })
            Assert.Contains("a Roman numeral is written only up to 3999", Refusal(withTable), StringComparison.Ordinal);

        // The refused save leaves the document as the elements are: with a usable numbering the same
        // document saves, and the first number it prints is 1 and not a continuation.
        using var again = Page();
        again.HeadingNumbering = new HeadingNumbering { Formats = [HeadingNumberFormat.UpperRoman], Start = 3999 };
        again.Add(new TableOfContents { EntryStyle = Entry });
        again.Add(new PageBreak());
        again.Add(H("Alpha"));
        again.Add(H("Beta"));
        Assert.Throws<InvalidOperationException>(() => Save(again));
        again.HeadingNumbering = new HeadingNumbering { Formats = [HeadingNumberFormat.UpperRoman] };
        Assert.Equal(new[] { "I Alpha", "II Beta" }, Lines(Save(again)).Select(l => l.Title.TrimEnd()));
    }

    [Fact]
    public void ATaggedDocument_hasTheStructureItHadWithoutNumbering()
    {
        Document Build(HeadingNumbering? numbering)
        {
            var doc = Page();
            doc.Tagged = true;
            doc.HeadingNumbering = numbering;
            doc.Add(new Heading("Contents", Helv(18)) { InContents = false, Numbered = false });
            doc.Add(new TableOfContents { EntryStyle = Entry });
            doc.Add(new PageBreak());
            doc.Add(H("Alpha"));
            doc.Add(H("Beta", 1));
            return doc;
        }

        using var plain = Build(null);
        using var numbered = Build(new HeadingNumbering());

        var treePlain = StructTree(Save(plain));
        var treeNumbered = StructTree(Save(numbered));

        Assert.Equal("Document(H1,P,P,H1,H2)", treePlain);
        Assert.Equal(treePlain, treeNumbered);
    }

    [Fact]
    public void ANumberedLine_isReadByPdftotextAsTheNumberAndTheTitle()
    {
        using var doc = Outline(new HeadingNumbering { Suffix = "." });
        var pdf = Save(doc);

        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("numbered.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun(
                "pdftotext", ["-enc", "UTF-8", "-f", "1", "-l", "1", "-layout", path, "-"],
                out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, $"pdftotext exit {exit}, stderr: {stderr}");

        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => Regex.Replace(Regex.Replace(r, @"\s*\.{4,}\s*", " "), @"\s+", " ").Trim())
            .Where(r => r.Length > 0)
            .ToList();
        Assert.Equal(new[] { "1. Alpha 2", "1.1. Alpha one 3", "2. Beta 4", "2.1. Beta one 5" }, rows);
    }
}
