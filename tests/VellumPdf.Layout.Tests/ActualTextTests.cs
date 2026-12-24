// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// <see cref="TextRun.ActualText"/> is written as a <c>Span</c> sequence round the strings of its
/// run (#602; ISO 32000-1, 14.9.4; ISO 19005-2, 6.2.11.7.3).
/// </summary>
public sealed partial class WordSpaceTests
{
    private const string Symbol = "\uF000";

    // The BDC line of every sequence that carries ActualText, in content order.
    private static List<string> Replacements(byte[] pdf) =>
        [.. PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Select(l => l.TrimEnd('\r'))
            .Where(l => l.Contains("/ActualText", StringComparison.Ordinal) && l.EndsWith(" BDC", StringComparison.Ordinal))];

    private static string Span(string text) => $"/Span <</ActualText ({text})>> BDC";

    private static TextRun Replaced(string text, TextStyle style, string actualText) =>
        new(text, style) { ActualText = actualText };

    [Theory]
    [InlineData(PdfConformance.None, false)]
    [InlineData(PdfConformance.None, true)]
    [InlineData(PdfConformance.PdfA2u, false)]
    [InlineData(PdfConformance.PdfA2u, true)]
    public void ARunWithActualText_isASpanThatEndsInTheSpaceItIsShownWith(PdfConformance claim, bool tagged)
    {
        var bytes = Render(claim, tagged, 400, (d, s) =>
            d.Add(new Paragraph([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", s)])));

        Assert.Equal([Span("Lilith ")], Replacements(bytes));
        Assert.Equal([Symbol + " ", tagged ? "rises " : "rises"], Strings(bytes));
    }

    [Theory]
    [InlineData(false, "Lilith")]
    [InlineData(true, "Lilith ")]
    public void TheLastRunOfAParagraph_takesTheWordEndSpaceOfATaggedFileOnly(bool tagged, string expected)
    {
        var bytes = Render(PdfConformance.None, tagged, 400, (d, s) =>
            d.Add(new Paragraph([new TextRun("see ", s), Replaced(Symbol, s, "Lilith")])));

        Assert.Equal([Span(expected)], Replacements(bytes));
    }

    [Fact]
    public void ARunWithActualText_joinsNeitherNeighbour()
    {
        var bytes = Render(PdfConformance.None, false, 400, (d, s) =>
            d.Add(new Paragraph([new TextRun("a", s), Replaced("b", s, "B"), new TextRun("c", s)])));

        Assert.Equal("[a]/Span{[b]}[c]", Marked(bytes));
    }

    // Two words of one run, and so two strings on a justified line, share one sequence.
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Justify)]
    public void TheWordsOfOneRun_shareOneSequence(HorizontalAlignment alignment)
    {
        var bytes = Render(PdfConformance.None, false, 130, (d, s) =>
            d.Add(new Paragraph([Replaced("one two", s, "12"), new TextRun(" three four five six seven", s)])
            {
                Alignment = alignment,
            }));

        Assert.Equal([Span("12 ")], Replacements(bytes));
    }

    // Four lines, two to a page: the replacement is written once, on the first page.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARunSplitOverPages_writesItsReplacementOnce(bool tagged)
    {
        using var doc = NewDocument(PdfConformance.None);
        doc.Tagged = tagged;
        doc.PageSize = new PdfRectangle(0, 0, 70, 66);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph([Replaced("aaaa bbbb cccc dddd", style, "X")]));

        var bytes = Save(doc);

        Assert.Equal([Span(tagged ? "X " : "X"), Span(string.Empty)], Replacements(bytes));
        // Both pages are marked content of the one P (#285).
        if (tagged) Assert.Single(Regex.Matches(Encoding.Latin1.GetString(bytes), @"/S /P\b"));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ACellOfRuns_writesTheSequence(PdfConformance claim)
    {
        var bytes = Render(claim, true, 400, (d, s) =>
        {
            var table = new TableElement();
            table.AddRow().AddCell(new Cell([new TextRun("see ", s), Replaced(Symbol, s, "Lilith")]));
            d.Add(table);
        });

        // The cell's last word ends in its space, which the value then holds too.
        Assert.Equal([Span("Lilith ")], Replacements(bytes));
    }

    // A space that opens a replaced run is part of what its value stands for, so it does not move
    // into the word before (ISO 19005-2, 6.7.3.2 stays open there).
    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void TheSpaceThatOpensAReplacedRunOfACell_staysInItsSequence(PdfConformance claim)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 200,
            new Cell([new TextRun("see", s), Replaced(" " + Symbol, Bigger(s), " Lilith")]))));

        Assert.Equal(["see", " " + Symbol + " "], Strings(bytes));
        Assert.Equal([Span(" Lilith ")], Replacements(bytes));
    }

    // Under PDF/A-2a the space a replaced run takes from the run after it is inside its sequence,
    // and its value ends in it. Without the claim the space stays with the next run.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, " ", "rises ", "Lilith ")]
    [InlineData(PdfConformance.PdfUA1, "", " rises ", "Lilith")]
    public void AReplacedRunOfACell_endsItsValueInTheSpaceItTakes(
        PdfConformance claim, string taken, string next, string value)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 200,
            new Cell([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", Bigger(s))]))));

        Assert.Equal([Symbol + taken, next], Strings(bytes));
        Assert.Equal([Span(value)], Replacements(bytes));
    }

    // The value of a run at the end of a cell line needs no glyph for its space, as in a
    // paragraph; the shown string gets none.
    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    public void AReplacedRunOfACell_inAFontWithoutASpaceGlyph_endsItsValueInASpace(PdfConformance claim)
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 200,
            new Cell([Replaced(Symbol, new TextStyle { FontRef = d.UseTrueTypeFont(nospace), FontSize = 10 }, "Lilith")]))));

        Assert.Equal([Span("Lilith ")], Replacements(bytes));
        Assert.Equal([Symbol], Strings(bytes));
    }

    // Seven "a" fill a line, so 21 of them end at a cut and "b" opens the next one: the value
    // gets no space.
    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AReplacedRunOfACell_thatTextFollowsWithoutASpace_endsItsValueInNone(PdfConformance claim)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 60,
            new Cell([Replaced(new string('a', 21), s, "Lilith"), new TextRun("bbbbbbbbbbbbbbbbbbbb", s)]))));

        Assert.Equal(Span("Lilith"), Replacements(bytes)[0]);
        Assert.All(Replacements(bytes).Skip(1), r => Assert.Equal(Span(string.Empty), r));
    }

    [Fact]
    public void AHeading_givesTheReplacementToItsBookmarkAndItsContentsLine()
    {
        var bytes = Render(PdfConformance.None, false, 400, (d, s) =>
        {
            d.Add(new TableOfContents { EntryStyle = s });
            d.Add(new Heading([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", s)]) { Level = 0 });
        });

        // The contents line and the heading each draw the glyph inside its own sequence.
        Assert.Equal([Span("Lilith "), Span("Lilith ")], Replacements(bytes));
        Assert.Contains("Lilith rises", OutlineTitles(bytes));
    }

    [Fact]
    public void ALinkDescription_readsTheReplacement()
    {
        var bytes = Render(PdfConformance.PdfUA1, false, 400, (d, s) =>
        {
            var link = new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/" };
            d.Add(new Paragraph([new TextRun("see ", s), Replaced(Symbol, link, "Lilith"), new TextRun(" today", link)]));
        });

        Assert.Contains("(Lilith today)",
            PdfTestUtil.DecompressAllFlatStreams(bytes) + Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }

    // A zone is cut as a whole run: without ActualText the second run would be cut after "def".
    [Fact]
    public void AZone_dropsARunWithActualTextThatDoesNotFit_andKeepsNoPieceOfIt()
    {
        var courier = NoteBlockSupport.Courier10;
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        doc.Header = new RunningBand(
            new BandZone([new TextRun("abc", courier), Replaced("defg", courier, "Q")]),
            BandZone.Empty,
            new BandZone(new string('R', 36), courier));
        doc.Add(new Paragraph("body", courier));

        var bytes = Save(doc);

        var shown = ShowLines(bytes);
        Assert.Contains("(abc) Tj", shown);
        Assert.DoesNotContain(shown, l => l.Contains("de", StringComparison.Ordinal));
        Assert.Empty(Replacements(bytes));
    }

    [Fact]
    public void AZoneRunThatFits_isWrittenWithItsReplacement()
    {
        var courier = NoteBlockSupport.Courier10;
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        doc.Header = new RunningBand(new BandZone([Replaced("defg", courier, "Q")]), BandZone.Empty, BandZone.Empty);
        doc.Add(new Paragraph("body", courier));

        Assert.Equal([Span("Q")], Replacements(Save(doc)));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void AFallbackChain_acceptsAPrivateUseCharacterThatHasActualText(PdfConformance claim, string flavour)
    {
        var bytes = Render(claim, false, 400, (d, s) =>
        {
            var chain = new TextStyle
            {
                FontRef = d.UseTrueTypeFont(LiberationMonoBytes),
                FontSize = 10,
                FallbackFonts = [d.UseTrueTypeFont(DejaVuBytes)],
            };
            d.Add(new Paragraph([Replaced(Symbol, chain, "Lilith"), new TextRun(" rises", s)]));
        });

        Assert.Equal([Span("Lilith ")], Replacements(bytes));
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf(flavour, bytes)));
    }

    [Fact]
    public void Pdftotext_readsTheReplacementInPlaceOfTheSymbol()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
            d.Add(new Paragraph([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", s)])));

        // Asserted before the tool is asked: the file holds the symbol and the replacement.
        Assert.Equal([Symbol + " ", "rises "], Strings(bytes));
        Assert.Equal([Span("Lilith ")], Replacements(bytes));

        using var dir = new TempDir();
        var path = dir.Path("actual.pdf");
        File.WriteAllBytes(path, bytes);
        if (!ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        Assert.Contains("Lilith rises", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Symbol, text, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string> RefusedActualTexts => new()
    {
        {
            "x", "",
            "TextRun.ActualText is empty, which would take the run out of the text a reader extracts. " +
            "Pass the replacement, or leave ActualText null."
        },
        {
            "x", new string('a', 16_382),
            "TextRun.ActualText has 16382 UTF-16 code units; at most 16381 are accepted. PDF/A-2 limits a " +
            "string to 32767 bytes (ISO 19005-2, 6.1.13). Shorten it, or split the run."
        },
        {
            "x", "a\uF000",
            "TextRun.ActualText holds U+F000 at index 1, a private-use character, which has no meaning a " +
            "reader knows and so replaces nothing (ISO 19005-2, 6.2.11.7.3 asks ActualText for such a " +
            "character). Remove it."
        },
        {
            "x", "\U000F0000",
            "TextRun.ActualText holds U+F0000 at index 0, a private-use character, which has no meaning a " +
            "reader knows and so replaces nothing (ISO 19005-2, 6.2.11.7.3 asks ActualText for such a " +
            "character). Remove it."
        },
        {
            "x", "a\uFEFF",
            "TextRun.ActualText holds U+FEFF at index 1, a byte order mark or its reverse, which is not text. " +
            "Remove it."
        },
        {
            "x", "a\u001B",
            "TextRun.ActualText holds U+001B at index 1, a control character other than tab, line feed and " +
            "carriage return. Remove it."
        },
        {
            "x", "\uD800",
            "TextRun.ActualText holds U+D800 at index 0, an unpaired surrogate, which is not a character. " +
            "Remove it."
        },
        {
            " \n", "a",
            "TextRun.ActualText is set on a run whose Text draws no character, so no text on the page can " +
            "carry it. Give the run its text, or leave ActualText null."
        },
    };

    [Theory]
    [MemberData(nameof(RefusedActualTexts), DisableDiscoveryEnumeration = true)]
    public void ActualText_refusesWhatItCannotStandFor(string text, string actualText, string message)
    {
        var refused = Assert.Throws<ArgumentException>(
            () => new TextRun(text, new TextStyle()) { ActualText = actualText });

        Assert.Equal(message + " (Parameter 'ActualText')", refused.Message);
    }

    [Theory]
    [InlineData("tab\tline\nfeed\r")]
    [InlineData("\U0001F600")]
    [InlineData(null)]
    public void ActualText_acceptsTextAndNull(string? actualText) =>
        Assert.Equal(actualText, new TextRun("x", new TextStyle()) { ActualText = actualText }.ActualText);

    // The style a run with ActualText is drawn in carries what the caller's style carries. A
    // property added to TextStyle is found by reflection and must be copied by WithReplacement.
    [Fact]
    public void TheStyleOfAReplacedRun_copiesEverySettableProperty()
    {
        using var doc = NewDocument(PdfConformance.None);
        var source = new TextStyle
        {
            FontRef = doc.UseTrueTypeFont(DejaVuBytes),
            FallbackFonts = [doc.UseTrueTypeFont(DejaVuBytes)],
            FontSize = 17.5,
            Leading = 21,
            Color = new ColorRgb(0.1, 0.2, 0.3),
            LinkUri = "https://example.com/",
        };

        var copy = source.WithReplacement("x");

        foreach (var property in typeof(TextStyle).GetProperties().Where(p => p.SetMethod is { IsPublic: true }))
            Assert.True(Equals(property.GetValue(source), property.GetValue(copy)), $"{property.Name} was not copied");
        Assert.NotSame(source, copy);
    }

    // The reference draws the heading's title, so it carries the ActualText the heading's runs have.
    [Theory]
    [InlineData(400, "Lilith ")]
    [InlineData(90, "Lilith")] // the reference's line ends after the symbol
    public void AHeadingReferenceWithATitle_carriesTheHeadingsActualText(double width, string second)
    {
        var bytes = Render(PdfConformance.None, false, width, (d, s) =>
        {
            d.HeadingNumbering = new HeadingNumbering();
            d.Add(new Heading([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", s)]) { Level = 0, Anchor = "a" });
            d.Add(new Paragraph([new TextRun("see ", s), TextRun.HeadingReference("a", s, includeTitle: true)]));
        });

        // The heading and the reference each draw the glyph inside its own sequence.
        Assert.Equal([Span("Lilith "), Span(second)], Replacements(bytes));
    }

    // Under level A the label's private-use character has its entry, so a chain accepts it.
    [Fact]
    public void AHeadingReference_toAReplacedCharacter_passesAFallbackChainUnderLevelA()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
        {
            var chain = new TextStyle { FontRef = s.FontRef, FontSize = 10, FallbackFonts = [d.UseTrueTypeFont(DejaVuBytes)] };
            d.HeadingNumbering = new HeadingNumbering();
            d.Add(new Heading([Replaced(Symbol, s, "Lilith")]) { Level = 0, Anchor = "a" });
            d.Add(new Paragraph([TextRun.HeadingReference("a", chain, includeTitle: true)]));
        });

        Assert.Equal(2, Replacements(bytes).Count);
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf("2a", bytes)));
    }

    [Theory]
    [InlineData("{page}")]
    [InlineData("{pages}")]
    [InlineData("{chapter}")]
    [InlineData("{rangepages}")]
    public void ABandZone_refusesAReplacedRunThatHoldsAToken(string token)
    {
        var courier = NoteBlockSupport.Courier10;

        var refused = Assert.Throws<ArgumentException>(
            () => new BandZone([new TextRun("x", courier), Replaced("p. " + token, courier, "Q")]));

        Assert.Equal(
            $"The run at index 1 has ActualText and its text holds the token {token}. The band replaces the token " +
            "on each page, and the replacement text would not follow it. Put the token in a run of its own without " +
            "ActualText. (Parameter 'runs')",
            refused.Message);
    }

    [Fact]
    public void ABandZone_acceptsATokenInARunWithoutActualText()
    {
        var courier = NoteBlockSupport.Courier10;

        _ = new BandZone([Replaced("p.", courier, "page"), new TextRun(" {page}", courier)]);
    }

    // The outline's titles, read as HeadingNumberingTests reads them.
    private static List<string> OutlineTitles(byte[] pdf) =>
        [.. Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Title \(([^)]*)\)")
            .Select(m => m.Groups[1].Value.Replace("\0", "", StringComparison.Ordinal).Replace("\u00fe\u00ff", "", StringComparison.Ordinal))];

    [Theory]
    [InlineData(null, "Lilith rises")]
    [InlineData("Chosen", "Chosen")]
    public void TheChapterOfABand_isReadAsTheOutlineEntryIs(string? bookmarkTitle, string expected)
    {
        var bytes = Render(PdfConformance.None, false, 400, (d, s) =>
        {
            d.Header = new RunningBand("{chapter}", s) { ChapterToken = true };
            d.Add(new Heading([Replaced(Symbol, s, "Lilith"), new TextRun(" rises", s)])
            {
                Level = 0,
                BookmarkTitle = bookmarkTitle,
            });
        });

        Assert.Contains(expected, Strings(bytes));
    }

    // An entry that counts as undrawable sends the list to the layout without a third level.
    [Fact]
    public void AListItemWithAValueInAChain_keepsTheThirdLevelUnderLevelA()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
        {
            d.DrawNestedListLevels = true;
            var chain = new TextStyle { FontRef = s.FontRef, FontSize = 10, FallbackFonts = [d.UseTrueTypeFont(DejaVuBytes)] };
            var first = new ListItem("one", s);
            var second = new ListItem([Replaced(Symbol, chain, "Lilith")]);
            second.AddChild(new ListItem("deep", s));
            first.AddChild(second);
            d.Add(new ListElement { DefaultStyle = s }.Add(first));
        });

        Assert.Contains(Span("Lilith "), Replacements(bytes));
        Assert.Contains(Strings(bytes), t => t.StartsWith("deep", StringComparison.Ordinal));
    }

    [Fact]
    public void ACellCutOverPages_writesItsReplacementOnce()
    {
        using var doc = NewDocument(PdfConformance.None);
        doc.PageSize = new PdfRectangle(0, 0, 120, 120);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        var table = new TableElement();
        table.AddRow().AddCell(new Cell([Replaced(string.Join(' ', Enumerable.Repeat("word", 60)), style, "X")]));
        doc.Add(table);

        var written = Replacements(Save(doc));

        Assert.True(written.Count >= 3, "the row is not cut over three pages");
        Assert.Equal(Span("X"), written[0]);
        Assert.All(written.Skip(1), w => Assert.Equal(Span(string.Empty), w));
    }

    // Six characters fit: "abc", "d", the space and "e". The space inside the replaced run is no cut.
    [Fact]
    public void AZone_isNotCutAtASpaceInsideARunWithActualText()
    {
        var courier = NoteBlockSupport.Courier10;
        using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
        doc.Header = new RunningBand(
            new BandZone([new TextRun("abc", courier), Replaced("d efg", courier, "Q")]),
            BandZone.Empty,
            new BandZone(new string('R', 36), courier));
        doc.Add(new Paragraph("body", courier));

        var bytes = Save(doc);

        Assert.Contains("(abc) Tj", ShowLines(bytes));
        Assert.DoesNotContain("(d) Tj", ShowLines(bytes));
        Assert.Empty(Replacements(bytes));
    }

    [Fact]
    public void AZoneRunWithActualText_passesAFallbackChainUnderLevelA()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
        {
            var chain = new TextStyle
            {
                FontRef = d.UseTrueTypeFont(LiberationMonoBytes),
                FontSize = 10,
                FallbackFonts = [d.UseTrueTypeFont(DejaVuBytes)],
            };
            d.Header = new RunningBand(new BandZone([Replaced(Symbol, chain, "Q")]), BandZone.Empty, BandZone.Empty);
            d.Add(new Paragraph("body", s));
        });

        Assert.Equal([Span("Q")], Replacements(bytes));
    }

    // LinkUri and LinkAnchor cannot both be set for a save, so the anchor needs a source of its own.
    [Fact]
    public void TheStyleOfAReplacedRun_keepsItsAnchorLink() =>
        Assert.Equal("target", new TextStyle { LinkAnchor = "target" }.WithReplacement("x").LinkAnchor);

    // A marker takes the style of its item or list, not of the item's runs.
    [Fact]
    public void TheLinkOfAListMarker_isDescribedByTheReplacement()
    {
        var bytes = Render(PdfConformance.PdfUA1, false, 400, (d, s) =>
        {
            var link = new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/" };
            d.Add(new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = link }
                .Add(new ListItem([Replaced(Symbol, link, "Lilith")])));
        });

        // The marker's link and the text's.
        Assert.Equal(["Lilith", "Lilith"], Regex.Matches(Encoding.Latin1.GetString(bytes), @"/Contents \((?<t>[^)]*)\)")
            .Select(m => m.Groups["t"].Value));
    }

    // The space at an end of a replaced run stays in the description, in a cell as in a paragraph.
    [Theory]
    [InlineData("Q ", "Lilith", "b", null, "Lilith b")]
    [InlineData("see", null, " Q", "Lilith", "see Lilith")]
    public void ASpaceOfAReplacedRun_staysInTheLinkDescriptionOfACellAsOfAParagraph(
        string first, string? firstReads, string second, string? secondReads, string description)
    {
        foreach (var inCell in new[] { false, true })
        {
            var bytes = Render(PdfConformance.PdfUA1, true, 400, (d, s) =>
            {
                var link = new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/" };
                TextRun[] runs =
                [
                    firstReads is null ? new TextRun(first, link) : Replaced(first, link, firstReads),
                    secondReads is null ? new TextRun(second, link) : Replaced(second, link, secondReads),
                ];
                if (!inCell)
                {
                    d.Add(new Paragraph(runs));
                    return;
                }

                var table = new TableElement();
                table.AddRow().AddCell(new Cell(runs));
                d.Add(table);
            });

            Assert.Equal([description], Regex.Matches(Encoding.Latin1.GetString(bytes), @"/Contents \((?<t>[^)]*)\)")
                .Select(m => m.Groups["t"].Value));
        }
    }

    // Each word is a private-use character, so the second page shows some under an empty value.
    [Fact]
    public void APrivateUseRunOverTwoPages_passesVeraPdfUnderLevelA()
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.PageSize = new PdfRectangle(0, 0, 70, 66);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph([Replaced(string.Join(' ', Enumerable.Repeat(Symbol, 8)), style, "X")]));

        var bytes = Save(doc);

        var written = Replacements(bytes);
        Assert.True(written.Count > 1, "the run is not split over pages");
        Assert.Equal(Span("X "), written[0]);
        Assert.All(written.Skip(1), w => Assert.Equal(Span(string.Empty), w));
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf("2a", bytes)));
    }

    // The value needs no glyph for its space; the shown string gets none (glyph 0 otherwise).
    [Fact]
    public void AFontWithoutASpaceGlyph_stillEndsTheValueInASpace()
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.None, true, 400, (d, _) => d.Add(new Paragraph(
            [Replaced(Symbol, new TextStyle { FontRef = d.UseTrueTypeFont(nospace), FontSize = 10 }, "Lilith")])));

        Assert.Equal([Span("Lilith ")], Replacements(bytes));
        Assert.Equal([Symbol], Strings(bytes));
    }

    // Not ASCII, so two bytes a unit: 16,381 units, the space and the mark are 32,766 bytes.
    [Fact]
    public void TheLongestValue_savesUnderPdfAWithItsSpace()
    {
        var bytes = Render(PdfConformance.PdfA2b, true, 400, (d, s) =>
            d.Add(new Paragraph([Replaced("x", s, new string('\u03b1', 16_381))])));

        Assert.Single(Replacements(bytes));
    }

    private static Document ReplacedDocument(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        doc.Info.Title = "Replacement";
        doc.Language = "en-US";
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph([Replaced(Symbol, style, "Lilith"), new TextRun(" rises", style)]));
        return doc;
    }

    // The content of an encrypted file is not read here, only the outcome of the save.
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task EverySaveCall_writesTheReplacement(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(ReplacedDocument, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is null
                && (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) == 0)
                Assert.Equal([Span("Lilith ")], Replacements(outcome.Bytes));
        });
}
