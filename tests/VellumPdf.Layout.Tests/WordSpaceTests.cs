// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The show string that ends a word ends in a space in a tagged document (#588), and a cut inside a
/// word gets none (ISO 32000-1, 14.8.2.5; ISO 19005-2, 6.7.3.2).
/// </summary>
public sealed partial class WordSpaceTests
{
    // The text of every show operator, in content order, read back through ToUnicode.
    private static List<string> Strings(byte[] pdf)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in BfcharLines(pdf))
        {
            var pair = Entry().Match(line);
            if (pair.Success) map[pair.Groups[1].Value] = char.ConvertFromUtf32(int.Parse(pair.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return [.. ShowLines(pdf).Select(l => l[0] == '('
            ? l[1..^4]
            : string.Concat(Enumerable.Range(0, (l.Length - 5) / 4).Select(i => map[l.Substring(1 + i * 4, 4)])))];
    }

    [GeneratedRegex("^<([0-9A-F]{4})> <([0-9A-F]{4,8})>$")]
    private static partial Regex Entry();

    private static byte[] Render(PdfConformance claim, bool tagged, double width, Action<Document, TextStyle> add)
    {
        using var doc = NewDocument(claim);
        if (tagged) doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, width, 400);
        doc.Margins = new EdgeInsets(20);
        add(doc, new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 });
        return Save(doc);
    }

    private const string MatrixText = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu";

    private static Document Wrapped(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        doc.Info.Title = "Word spaces";
        doc.Language = "en-US";
        doc.PageSize = new PdfRectangle(0, 0, 110, 400);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph(MatrixText, style) { Alignment = HorizontalAlignment.Justify });
        doc.Add(Table(style, 70, new Cell("one two")));
        doc.Add(new Preformatted("x y", style));
        return doc;
    }

    // Every save call writes the space when the claim tags the file, and only then.
    // The content of an encrypted file is not read here: it is built before it is encrypted.
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task AParagraphACellAndABlock_endTheirWordsWithSpacesInATaggedFileOnly(
        PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(Wrapped, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            var text = string.Concat(Strings(outcome.Bytes));
            if (claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1)
            {
                Assert.Equal(MatrixText + " one two x y ", text);
            }
            else
            {
                Assert.Equal((MatrixText + "onetwoxy").Replace(" ", ""), text.Replace(" ", ""));
                Assert.EndsWith("lambda muone twox y", text, StringComparison.Ordinal);
            }
        });

    // #687: a text placed with 2.3.3's split keeps that split's words and lines. In a tagged file
    // each line ends in a space, and no space moves, because the style has no fallback chain.
    [Fact]
    public void ATextPlacedWithThe233Split_showsThatSplitsLinesEachWithItsSpace()
    {
        var document = PlacementLoopSupport.NewPdf();
        document.Conformance = PdfConformance.PdfA2a;
        document.Tagged = true;
        document.Language = "en-US";
        document.Info.Title = "Word spaces";
        var style = new TextStyle { FontRef = document.UseTrueTypeFont(DejaVuBytes), FontSize = 10, Leading = 12 };
        var renderer = new DocumentRenderer(document, new PdfRectangle(0, 0, 47, 33), new EdgeInsets(10))
        {
            ContinuationLimit = 25,
        };
        // A figure space holds "a a" together in this version's split, which then draws 30 lines.
        var text = string.Join(" ", Enumerable.Repeat("a\u2007a", 30));
        renderer.Add(new ParagraphRenderer(new Paragraph(text, style) { Margins = EdgeInsets.Zero }));

        var pdf = PlacementLoopSupport.Render(renderer);

        Assert.True(renderer.SplitProbes > 0, "the paragraph is split as 2.3.3 split it");
        Assert.Equal(Enumerable.Repeat("a a a ", 20), Strings(pdf));
    }

    private static TextStyle Bigger(TextStyle s) => new() { FontRef = s.FontRef, FontSize = 14 };

    private static readonly Dictionary<string, (double Width, Action<Document, TextStyle> Add, string[] Plain, string[] Tagged)> Rows = new(StringComparer.Ordinal)
    {
        ["soft wrap"] = (110,
            (d, s) => d.Add(new Paragraph("alpha beta gamma delta epsilon", s)),
            ["alpha beta", "gamma delta", "epsilon"],
            ["alpha beta ", "gamma delta ", "epsilon "]),
        ["line breaks"] = (400,
            (d, s) => d.Add(new Paragraph("alpha beta\ngamma delta\n\nlast", s)),
            ["alpha beta", "gamma delta", "last"],
            ["alpha beta ", "gamma delta ", "last "]),
        ["break after a space"] = (400,
            (d, s) => d.Add(new Paragraph("alpha \ngamma", s)),
            ["alpha", "gamma"],
            ["alpha ", "gamma "]),
        ["one word"] = (400,
            (d, s) => d.Add(new Paragraph("alpha", s)),
            ["alpha"],
            ["alpha "]),
        ["justified"] = (110,
            (d, s) => d.Add(new Paragraph("alpha beta gamma delta epsilon", s) { Alignment = HorizontalAlignment.Justify }),
            ["alpha", " ", "beta", "gamma", " ", "delta", "epsilon"],
            ["alpha ", "beta ", "gamma ", "delta ", "epsilon "]),
        ["justified, two sizes"] = (130,
            (d, s) => d.Add(new Paragraph([new TextRun("one two ", s), new TextRun("three", Bigger(s)), new TextRun(" four five six seven", s)]) { Alignment = HorizontalAlignment.Justify }),
            ["one", " ", "two", " ", "three", "four", " ", "five", " ", "six", "seven"],
            ["one ", "two ", "three ", "four ", "five ", "six ", "seven "]),
        ["style change after a word"] = (400,
            (d, s) => d.Add(new Paragraph([new TextRun("one two ", s), new TextRun("three", Bigger(s))])),
            ["one two ", "three"],
            ["one two ", "three "]),
        ["style change inside a word"] = (400,
            (d, s) => d.Add(new Paragraph([new TextRun("fo", s), new TextRun("ur", Bigger(s)), new TextRun(".", s)])),
            ["fo", "ur", "."],
            ["fo", "ur", ". "]),
        ["tab"] = (400,
            (d, s) => d.Add(new Paragraph("alpha\tbeta gamma\nnext", s) { TabStops = [new TabStop(150)] }),
            ["alpha ", "beta gamma", "next"],
            ["alpha ", "beta gamma ", "next "]),
        ["tab at a line end"] = (400,
            (d, s) => d.Add(new Paragraph("alpha\t\nnext", s) { TabStops = [new TabStop(150)] }),
            ["alpha ", "next"],
            ["alpha ", "next "]),
        ["leader"] = (200,
            (d, s) => d.Add(new Paragraph("title\t12", s) { TabStops = [new TabStop(150, TabAlignment.Right, TabLeader.Dots)] }),
            ["title ", "12"],
            ["title ", "12 "]),
        ["cut word"] = (90,
            (d, s) => d.Add(new Paragraph("supercalifragilisticexpialidocious next", s)),
            ["supercalif", "ragilistice", "xpialidoci", "ous", "next"],
            ["supercalif", "ragilistice", "xpialidoci", "ous ", "next "]),
        ["cut at places"] = (90,
            (d, s) => { d.BreakLongWordsAtPlaces = true; d.Add(new Paragraph("aaaaaaaa/bbbbbbbb/cccccccc next", s)); },
            ["aaaaaaaa", "/", "bbbbbbb", "b/", "cccccccc", "next"],
            ["aaaaaaaa", "/", "bbbbbbb", "b/", "cccccccc ", "next "]),
        ["heading"] = (110,
            (d, s) => d.Add(new Heading("alpha beta gamma delta", s) { Level = 0 }),
            ["alpha beta", "gamma delta"],
            ["alpha beta ", "gamma delta "]),
        ["note"] = (110,
            (d, s) => d.Add(new NoteBlock().Add(new Paragraph("alpha beta gamma delta", s))),
            ["alpha beta", "gamma delta"],
            ["alpha beta ", "gamma delta "]),
        ["list marker"] = (130,
            (d, s) => { var l = new ListElement(ListStyle.OrderedDecimal); l.Add(new ListItem("alpha beta gamma delta", s)); d.Add(l); },
            ["1.", "alpha beta", "gamma delta"],
            ["1. ", "alpha beta ", "gamma delta "]),
        ["list caption"] = (400,
            (d, s) => { var l = new ListElement { Caption = new Caption([new TextRun("fruit of the day", s)]) }; l.Add(new ListItem("apple", s)); d.Add(l); },
            ["fruit of the day", "•", "apple"],
            ["fruit of the day ", "• ", "apple "]),
        ["cell, string"] = (400,
            (d, s) => d.Add(Table(s, 150, new Cell("alpha beta\ngamma"), new Cell("delta"))),
            ["alpha beta", "gamma", "delta"],
            ["alpha beta ", "gamma ", "delta "]),
        ["cell, runs"] = (400,
            (d, s) => d.Add(Table(s, 300, new Cell([new TextRun("alpha be", s), new TextRun("ta gamma", Bigger(s))]))),
            ["alpha be", "ta gamma"],
            ["alpha be", "ta gamma "]),
        ["cell ending in a space"] = (400,
            (d, s) => d.Add(Table(s, 150, new Cell("alpha "))),
            ["alpha "],
            ["alpha "]),
        ["preformatted"] = (400,
            (d, s) => d.Add(new Preformatted("alpha beta\n  return x;  \n\nend", s)),
            ["alpha beta", "  return x;  ", "end"],
            ["alpha beta ", "  return x;  ", "end "]),
    };

    // One row of the given cells, each column as wide as given.
    private static TableElement Table(TextStyle style, double width, params Cell[] cells)
    {
        var table = new TableElement { DefaultCellStyle = style }
            .SetColumnWidths([.. Enumerable.Repeat(width, cells.Length)]);
        var row = table.AddRow();
        foreach (var cell in cells) row.AddCell(cell);
        return table;
    }

    public static TheoryData<string> Grid => [.. Rows.Keys];

    [Theory]
    [MemberData(nameof(Grid))]
    public void AShowStringThatEndsAWordEndsInASpaceWhenTagged(string row)
    {
        var (width, add, plain, tagged) = Rows[row];
        foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u })
            Assert.Equal(plain, Strings(Render(claim, false, width, add)));

        foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u })
            Assert.Equal(tagged, Strings(Render(claim, true, width, add)));
        foreach (var claim in new[] { PdfConformance.PdfA2a, PdfConformance.PdfUA1 })
            Assert.Equal(tagged, Strings(Render(claim, false, width, add)));
    }

    [Fact]
    public void EveryLineOfAParagraphThatSplitsOverPagesEndsInASpace()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 110, (d, s) => d.Add(new Paragraph(string.Join(' ', Enumerable.Repeat("alpha beta", 40)), s)));

        Assert.Equal(Enumerable.Repeat("alpha beta ", 40), Strings(bytes));
    }

    // A word cut over several lines of a narrow cell gets no space at a cut, and one after its
    // last piece.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutInACellGetsItsSpaceAfterTheLastPieceOnly(bool runs)
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) => d.Add(Table(s, 60, runs
            ? new Cell([new TextRun("supercalifragil", s), new TextRun("isticexpialidocious next", Bigger(s))])
            : new Cell("supercalifragilisticexpialidocious next"))));

        var strings = Strings(bytes);
        Assert.True(strings.Count > 3, string.Join('|', strings));
        Assert.Equal("supercalifragilisticexpialidocious next ", string.Concat(strings));
    }

    // The wrap marks each piece but the last as continued, and only the last gets the space. The
    // continuation mark is a path, so it shows no string.
    [Fact]
    public void AWrappedPreformattedLineGetsItsSpaceAfterTheLastPieceOnly()
    {
        var line = string.Concat(Enumerable.Repeat("abcdefghij", 6));
        var bytes = Render(PdfConformance.PdfA2a, false, 110, (d, s) => d.Add(new Preformatted(line, s)));

        var strings = Strings(bytes);
        Assert.True(strings.Count > 3, string.Join('|', strings));
        Assert.Equal(line + " ", string.Concat(strings));
    }

    // A cut after a forced line break: the marks of a later part count from its first line.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutAfterALineBreakInACellGetsNoSpaceAtACut(bool runs)
    {
        const string Text = "alpha\nsupercalifragilisticexpialidocious next";
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
            d.Add(Table(s, 60, runs ? new Cell([new TextRun(Text, s)]) : new Cell(Text))));

        Assert.Equal("alpha supercalifragilisticexpialidocious next ", string.Concat(Strings(bytes)));
    }

    // The word is cut on the second page too, where the first line drawn is not the cell's first.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutInARowThatSplitsOverPagesGetsNoSpaceAtACut(bool runs)
    {
        var text = string.Concat(Enumerable.Repeat("alpha ", 20)) + string.Concat(Enumerable.Repeat("abcdefghij", 20));
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
            d.Add(Table(s, 60, runs ? new Cell([new TextRun(text, s)]) : new Cell(text))));

        Assert.Equal(text + " ", string.Concat(Strings(bytes)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutAtAHyphenInACellGetsNoSpaceAtACut(bool runs)
    {
        const string Text = "well-known-and-long-compound next";
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
        {
            d.BreakLongWordsAtPlaces = true;
            d.Add(Table(s, 60, runs ? new Cell([new TextRun(Text, s)]) : new Cell(Text)));
        });

        Assert.Equal(Text + " ", string.Concat(Strings(bytes)));
    }

    // The link box ends where the word ends, tagged or not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLinkBoxOfACellDoesNotHoldTheAddedSpace(bool runs)
    {
        string[] Boxes(bool tagged)
        {
            var bytes = Render(PdfConformance.None, tagged, 400, (d, s) =>
            {
                var link = new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/a" };
                d.Add(Table(s, 150, runs ? new Cell([new TextRun("see ", s), new TextRun("page", link)]) : new Cell("page") { Style = link }));
            });
            Assert.Equal(tagged, Strings(bytes)[^1] == "page ");
            var objects = System.Text.Encoding.Latin1.GetString(bytes) + PdfTestUtil.DecompressAllFlatStreams(bytes);
            return [.. Regex.Matches(objects, @"/Rect ?\[[^\]]*\]").Select(m => m.Value)];
        }

        var plain = Boxes(false);
        Assert.Single(plain);
        Assert.Equal(plain, Boxes(true));
    }

    [Fact]
    public void EveryLineOfACellThatSplitsOverPagesEndsInASpace()
    {
        var words = string.Join(' ', Enumerable.Repeat("alpha beta", 40));
        var bytes = Render(PdfConformance.PdfA2a, false, 150, (d, s) => d.Add(Table(s, 80, new Cell(words))));

        Assert.Equal(words + " ", string.Concat(Strings(bytes)));
    }

    // A Standard 14 font writes literal strings, one to each entry here.
    private static List<string> Standard14Strings(double width, bool tagged, Action<Document> add) =>
        Strings(Render(PdfConformance.None, tagged, width, (d, _) => add(d)));

    [Fact]
    public void AContentsEntryEndsInASpace()
    {
        var strings = Standard14Strings(400, true, d =>
        {
            var style = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
            d.Add(new TableOfContents { EntryStyle = style });
            d.Add(new Heading("chapter one", style) { Level = 0 });
        });

        Assert.Equal(["chapter one ", "1 ", "chapter one "], strings);
    }

    [Fact]
    public void AnIndexEntryEndsInASpace()
    {
        void Add(Document d)
        {
            var style = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
            d.Add(new IndexElement { EntryStyle = style }.Add("alpha", "a"));
            d.Add(new Paragraph("target", style) { Anchor = "a" });
        }

        Assert.Equal(["alpha, ", "1", "target"], Standard14Strings(400, false, Add));
        Assert.Equal(["alpha, ", "1 ", "target "], Standard14Strings(400, true, Add));
    }

    // A justified line of a Standard 14 font is drawn with Tw, one string to a line.
    [Fact]
    public void AJustifiedStandard14LineEndsInASpace()
    {
        static void Add(Document d) => d.Add(new Paragraph("alpha beta gamma delta epsilon",
            new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 })
        { Alignment = HorizontalAlignment.Justify });

        var plain = Standard14Strings(110, false, Add);

        Assert.True(plain.Count > 1, "the paragraph does not wrap");
        Assert.All(plain, l => Assert.False(l.EndsWith(' '), l));
        Assert.Equal(plain.Select(l => l + " "), Standard14Strings(110, true, Add));
    }

    // A chain whose primary has no space glyph writes each space as a string of the fallback font,
    // at a line end as inside a line.
    [Fact]
    public void AChainWritesTheSpaceFromTheFontThatHasIt()
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.None, true, 110, (d, s) => d.Add(new Paragraph("alpha beta gamma delta",
            new TextStyle { FontRef = d.UseTrueTypeFont(nospace), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] })));

        Assert.Equal(["alpha", " ", "beta", " ", "gamma", " ", "delta", " "], Strings(bytes));
    }

    // Helvetica has a space and no U+2103, which DejaVu Sans has with a space. The space added after a
    // word that ends in the fallback font stands in that word's string: at a soft line end, and at the
    // end of the element. Helvetica is written as literal strings, so one ToUnicode map is read.
    [Theory]
    [InlineData(70, "20\u2103 30\u2103", new[] { "20", "\u2103 ", "30", "\u2103 " })]
    [InlineData(400, "20\u2103", new[] { "20", "\u2103 " })]
    public void TheSpaceAfterAWordThatEndsInAFallbackFontStandsInItsString(double width, string text, string[] expected)
    {
        var bytes = Render(PdfConformance.None, true, width, (d, s) => d.Add(new Paragraph(text,
            new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10, FallbackFonts = [s.FontRef.Embedded] })));

        Assert.Equal(expected, Strings(bytes));
    }

    // In a justified line each word is placed by its own matrix. The words are five glyphs of
    // Liberation Mono and one of DejaVu Sans, so the glyph counts tell the strings apart.
    [Fact]
    public void TheSpaceAfterAFallbackWordStandsInItsStringInAJustifiedLine()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 140, (d, s) => d.Add(new Paragraph(
            "wwwww\u2103 aaaaa\u2103 bbbbb\u2103",
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] })
        { Alignment = HorizontalAlignment.Justify }));

        Assert.Equal([5, 2, 5, 2, 5, 2], ShowLines(bytes).Select(l => (l.Length - 5) / 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSpaceAfterAFallbackWordStandsInItsStringAtTheEndOfACellLine(bool runs)
    {
        var bytes = Render(PdfConformance.None, true, 400, (d, s) =>
        {
            var style = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10, FallbackFonts = [s.FontRef.Embedded] };
            d.Add(Table(style, 200, runs ? new Cell([new TextRun("20\u2103", style)]) : new Cell("20\u2103") { Style = style }));
        });

        Assert.Equal(["20", "\u2103 "], Strings(bytes));
    }

    // A fallback font with no space keeps the word, and the space is a string of the primary.
    [Fact]
    public void AFallbackWordWhoseFontHasNoSpaceGetsItFromTheChain()
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.None, true, 400, (d, _) => d.Add(new Paragraph("20\u2103",
            new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10, FallbackFonts = [d.UseTrueTypeFont(nospace)] })));

        var strings = Strings(bytes);
        Assert.Equal(["20", "\u2103", " "], strings);
    }

    // Under PDF/A-2a a word has its space in its own string (ISO 19005-2, 6.7.3.2). Without that
    // claim the space after a fallback word starts the next string, as it did. The words are two
    // glyphs of Liberation Mono and one of DejaVu Sans, so the glyph counts tell the strings apart.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, new[] { 2, 2, 2, 2 })]
    [InlineData(PdfConformance.PdfUA1, new[] { 2, 1, 3, 2 })]
    [InlineData(PdfConformance.None, new[] { 2, 1, 3, 2 })]
    public void TheSpaceAfterAFallbackWordInsideALine(PdfConformance claim, int[] glyphs)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(new Paragraph("20\u2103 30\u2103",
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] })));

        Assert.Equal(glyphs, GlyphCounts(bytes));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, false, new[] { 2, 2, 3 })]
    [InlineData(PdfConformance.PdfA2a, true, new[] { 2, 2, 3 })]
    [InlineData(PdfConformance.None, false, new[] { 2, 1, 4 })]
    [InlineData(PdfConformance.None, true, new[] { 2, 1, 4 })]
    public void TheSpaceAfterAFallbackWordInsideACellLine(PdfConformance claim, bool runs, int[] glyphs)
    {
        var bytes = Render(claim, true, 400, (d, s) =>
        {
            var style = new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] };
            d.Add(Table(style, 200, runs ? new Cell([new TextRun("20\u2103 30", style)]) : new Cell("20\u2103 30") { Style = style }));
        });

        Assert.Equal(glyphs, GlyphCounts(bytes));
    }

    private static IEnumerable<int> GlyphCounts(byte[] pdf) => ShowLines(pdf).Select(l => (l.Length - 5) / 4);

    // The runs of a cell keep a space in the run that holds it. Only the first of several moves, and
    // a run that was one space shows no string. No string here reads back with a doubled space that
    // the text did not have.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, new[] { "alpha", " beta" }, new[] { "alpha ", "beta " })]
    [InlineData(PdfConformance.PdfA2a, new[] { "alpha", "  beta" }, new[] { "alpha ", " beta " })]
    [InlineData(PdfConformance.PdfA2a, new[] { "alpha", " ", "beta" }, new[] { "alpha ", "beta " })]
    [InlineData(PdfConformance.PdfA2a, new[] { "alpha ", "beta" }, new[] { "alpha ", "beta " })]
    [InlineData(PdfConformance.PdfA2a, new[] { "alpha ", " beta" }, new[] { "alpha ", " beta " })]
    [InlineData(PdfConformance.PdfA2a, new[] { "al", "pha" }, new[] { "al", "pha " })]
    [InlineData(PdfConformance.PdfUA1, new[] { "alpha", " beta" }, new[] { "alpha", " beta " })]
    [InlineData(PdfConformance.None, new[] { "alpha", " beta" }, new[] { "alpha", " beta " })]
    public void TheSpaceAtARunBoundaryOfACell(PdfConformance claim, string[] runs, string[] expected)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 200,
            new Cell([.. runs.Select((r, i) => new TextRun(r, i % 2 == 0 ? s : Bigger(s)))]))));

        Assert.Equal(expected, Strings(bytes));
    }

    // In a paragraph the wrap already leaves the space with the string before the boundary.
    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void TheSpaceAtARunBoundaryOfAParagraphEndsTheStringBefore(PdfConformance claim)
    {
        var bytes = Render(claim, true, 400, (d, s) =>
        {
            var paragraph = new Paragraph("alpha", s);
            paragraph.Add(" beta", Bigger(s));
            d.Add(paragraph);
        });

        Assert.Equal(["alpha ", "beta "], Strings(bytes));
    }

    // The next run starts where it did: one space of its own style further on than without the claim.
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void TheRunAfterAMovedSpaceStaysWhereItWas(HorizontalAlignment alignment)
    {
        var space = 0.0;
        void Add(Document d, TextStyle s)
        {
            space = Bigger(s).MeasureString(" ");
            d.Add(Table(s, 200, new Cell([new TextRun("alpha", s), new TextRun(" beta", Bigger(s))]) { Alignment = alignment }));
        }

        var moved = Matrices(Render(PdfConformance.PdfA2a, true, 400, Add));
        var kept = Matrices(Render(PdfConformance.None, true, 400, Add));

        Assert.Equal(kept[0], moved[0]);
        Assert.Equal(kept[1].X + space, moved[1].X, 3);
        Assert.Equal(kept[1].Y, moved[1].Y);
    }

    private static List<(double X, double Y)> Matrices(byte[] pdf) =>
        [.. PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Select(l => l.TrimEnd('\r').Split(' ')).Where(l => l[^1] == "Tm")
            .Select(l => (double.Parse(l[4], CultureInfo.InvariantCulture), double.Parse(l[5], CultureInfo.InvariantCulture)))];

    // The text after a moved space starts where it did: at the width of the line up to it, in the
    // fonts it was measured in. PDF/UA-1 moves nothing and shows the line with one text matrix. A
    // chain needs an embedded primary under a claim.
    [Fact]
    public void TheTextAfterAMovedSpaceDoesNotMove()
    {
        double first = 0.0, second = 0.0;
        void Add(Document d, TextStyle s)
        {
            var style = new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] };
            first = style.MeasureString("20\u2103 ");
            second = style.MeasureString("20\u2103 30\u2103 ");
            d.Add(new Paragraph("20\u2103 30\u2103 40", style));
        }

        var moved = Matrices(Render(PdfConformance.PdfA2a, true, 400, Add));
        var kept = Assert.Single(Matrices(Render(PdfConformance.PdfUA1, true, 400, Add)));

        Assert.Equal(3, moved.Count);
        Assert.Equal(kept, moved[0]);
        Assert.Equal(kept.X + first, moved[1].X, 3);
        Assert.Equal(kept.X + second, moved[2].X, 3);
        Assert.All(moved, m => Assert.Equal(kept.Y, m.Y));
    }

    // A word in a font without a space glyph takes none: it would be glyph 0 (ISO 19005-2, 6.2.11.8).
    [Fact]
    public void AWordOfACellInAFontWithoutASpaceTakesNoneFromTheNextRun()
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) => d.Add(Table(s, 200, new Cell(
            [new TextRun("alpha", new TextStyle { FontRef = d.UseTrueTypeFont(nospace), FontSize = 10 }), new TextRun(" beta", s)]))));

        Assert.Equal(["alpha", " beta "], Strings(bytes));
    }

    // The same where the word ends in a fallback font without a space: the last font of the chain
    // decides, in a cell line of two runs and inside a paragraph line.
    [Theory]
    [InlineData(false, new[] { 2, 1, 5 })]
    [InlineData(true, new[] { 2, 1, 4 })]
    public void AFallbackWordWithoutASpaceGlyphTakesNoneInsideALine(bool cell, int[] glyphs)
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, _) =>
        {
            var mono = d.UseTrueTypeFont(LiberationMonoBytes);
            var chained = new TextStyle { FontRef = mono, FontSize = 10, FallbackFonts = [d.UseTrueTypeFont(nospace)] };
            if (cell)
                d.Add(Table(chained, 200, new Cell([new TextRun("20\u2103", chained), new TextRun(" 30", new TextStyle { FontRef = mono, FontSize = 12 })])));
            else
                d.Add(new Paragraph("20\u2103 300", chained));
        });

        Assert.Equal(glyphs, GlyphCounts(bytes));
    }

    // The link box of a run whose space moved, a one-run colour and a table drawn twice.
    [Fact]
    public void TheLinkBoxOfARunWhoseSpaceMovedIsTheBoxOfTheWholeRun()
    {
        string[] Boxes(PdfConformance claim)
        {
            var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 200, new Cell(
                [new TextRun("alpha", s), new TextRun(" beta", new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/a" })]))));
            var objects = System.Text.Encoding.Latin1.GetString(bytes) + PdfTestUtil.DecompressAllFlatStreams(bytes);
            return [.. Regex.Matches(objects, @"/Rect ?\[[^\]]*\]").Select(m => m.Value)];
        }

        var kept = Boxes(PdfConformance.None);
        Assert.Single(kept);
        Assert.Equal(kept, Boxes(PdfConformance.PdfA2a));
    }

    [Fact]
    public void ARunOfOneMovedSpaceWritesNoColourOfItsOwn()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) => d.Add(Table(s, 200, new Cell(
            [new TextRun("alpha", s), new TextRun(" ", new TextStyle { FontRef = s.FontRef, FontSize = 10, Color = new ColorRgb(1, 0, 0) }), new TextRun("beta", s)]))));

        Assert.Equal(["alpha ", "beta "], Strings(bytes));
        Assert.DoesNotContain("1 0 0 rg", PdfTestUtil.DecompressAllFlatStreams(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void ATableDrawnTwiceMovesItsSpaceBothTimes()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, s) =>
        {
            var table = Table(s, 200, new Cell([new TextRun("alpha", s), new TextRun(" beta", Bigger(s))]));
            d.Add(table);
            d.Add(table);
        });

        Assert.Equal(["alpha ", "beta ", "alpha ", "beta "], Strings(bytes));
    }

    // Preformatted text in Liberation Mono at 10 pt: a column is 6 pt, and on a page 110 pt wide a
    // wrapped line holds ten columns and the mark. Under PDF/A-2a a cut just before a space leaves
    // that space at the end of the cut line, one space only. Other files are written as they were.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, false, "abcdefghij klmnopqrst uvwxyz", new[] { "abcdefghij ", "klmnopqrs", "t uvwxyz " })]
    [InlineData(PdfConformance.PdfUA1, false, "abcdefghij klmnopqrst uvwxyz", new[] { "abcdefghij", " klmnopqrs", "t uvwxyz " })]
    [InlineData(PdfConformance.PdfA2b, true, "abcdefghij klmnopqrst uvwxyz", new[] { "abcdefghij", " klmnopqrs", "t uvwxyz " })]
    [InlineData(PdfConformance.PdfA2b, false, "abcdefghij klmnopqrst uvwxyz", new[] { "abcdefghij", " klmnopqrs", "t uvwxyz" })]
    [InlineData(PdfConformance.None, false, "abcdefghij klmnopqrst uvwxyz", new[] { "abcdefghij", " klmnopqrs", "t uvwxyz" })]
    [InlineData(PdfConformance.PdfA2a, false, "abcdefghij  klm", new[] { "abcdefghij ", " klm " })]
    [InlineData(PdfConformance.PdfUA1, false, "abcdefghij  klm", new[] { "abcdefghij", "  klm " })]
    [InlineData(PdfConformance.PdfA2a, false, "abcdefghij  ", new[] { "abcdefghij ", " " })]
    [InlineData(PdfConformance.PdfA2a, false, "abcdefghi  klm", new[] { "abcdefghi ", " klm " })]
    public void APreformattedLineCutBeforeASpaceKeepsItInTheWordsString(PdfConformance claim, bool tagged, string text, string[] expected)
    {
        var bytes = Render(claim, tagged, 110, (d, _) => d.Add(new Preformatted(text, Mono(d))));

        Assert.Equal(expected, Strings(bytes));
    }

    // The line after the cut starts one space further on, and the marker stays where it was.
    [Fact]
    public void TheLineAfterACutBeforeASpaceStartsAfterTheSpace()
    {
        void Add(Document d, TextStyle s) => d.Add(new Preformatted("abcdefghij klm", Mono(d)));
        var moved = Render(PdfConformance.PdfA2a, true, 110, Add);
        var kept = Render(PdfConformance.PdfUA1, true, 110, Add);

        Assert.Equal(Matrices(kept)[0], Matrices(moved)[0]);
        Assert.Equal(Matrices(kept)[1].X + 6, Matrices(moved)[1].X, 3);
        Assert.Equal(Matrices(kept)[1].Y, Matrices(moved)[1].Y);
        Assert.Equal(PathLines(kept), PathLines(moved));
    }

    // Thirty lines of 12 pt fit the 360 pt of a page, so the cut before the space is the last thing
    // on the first page and the space would have started the second.
    [Fact]
    public void ACutBeforeASpaceAtAPageEndKeepsTheSpaceOnTheFirstPage()
    {
        var text = string.Concat(Enumerable.Repeat("x\n", 29)) + "abcdefghij klm";
        var bytes = Render(PdfConformance.PdfA2a, false, 110, (d, _) => d.Add(new Preformatted(text,
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, Leading = 12 })));

        Assert.Equal([.. Enumerable.Repeat("x ", 29), "abcdefghij ", "klm "], Strings(bytes));
        Assert.Equal(26, Matrices(bytes)[^1].X, 3);
    }

    // The library splits a line into strings of 4,096 scalars, well under the limit of 32,767 bytes
    // (ISO 32000-1, Annex C). Under PDF/A-2a a space that would start the next one goes with the word.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, " b", new[] { 4097, 2 })]
    [InlineData(PdfConformance.PdfUA1, " b", new[] { 4096, 3 })]
    [InlineData(PdfConformance.PdfA2a, "", new[] { 4097 })]
    [InlineData(PdfConformance.PdfUA1, "", new[] { 4096, 1 })]
    public void TheSplitOfALongPreformattedLineKeepsASpaceWithItsWord(PdfConformance claim, string tail, int[] glyphs)
    {
        var bytes = Render(claim, true, 400, (d, _) => d.Add(new Preformatted(new string('a', 4096) + tail,
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 0.01 })));

        Assert.Equal(glyphs, GlyphCounts(bytes));
    }

    // The string of 4,096 scalars that ends in a space takes no second one.
    [Fact]
    public void ASplitBetweenTwoSpacesMovesNone()
    {
        var bytes = Render(PdfConformance.PdfA2a, true, 400, (d, _) => d.Add(new Preformatted(new string('a', 4095) + "  b",
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 0.01 })));

        Assert.Equal([4096, 3], GlyphCounts(bytes));
    }

    private static TextStyle Mono(Document d) => new() { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10 };

    private static List<string> PathLines(byte[] pdf) =>
        [.. PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Where(l => l.EndsWith(" m", StringComparison.Ordinal) || l.EndsWith(" l", StringComparison.Ordinal))];

    // Counted rather than timed: an untagged paragraph adds no string, and a tagged one adds one for
    // each of its lines. Save lays out and draws on the calling thread.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 3)]
    public void OnlyATaggedFileBuildsAStringForTheSpace(bool tagged, int expected)
    {
        var before = ParagraphRenderer.WordSpacesAdded;
        _ = Render(PdfConformance.None, tagged, 400, (d, s) => d.Add(new Paragraph("alpha beta\ngamma delta\nlast", s)));

        Assert.Equal(expected, ParagraphRenderer.WordSpacesAdded - before);
    }

    // A justified line builds one string for each word: two lines of two words and one of one.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 5)]
    public void OnlyATaggedFileBuildsStringsForTheWordsOfAJustifiedLine(bool tagged, int expected)
    {
        var before = ParagraphRenderer.WordSpacesAdded;
        _ = Render(PdfConformance.None, tagged, 100, (d, s) =>
            d.Add(new Paragraph("aaaa aaaa aaaa aaaa aaaa", s) { Alignment = HorizontalAlignment.Justify }));

        Assert.Equal(expected, ParagraphRenderer.WordSpacesAdded - before);
    }

    // Without a space glyph anywhere the space would be glyph 0 (ISO 19005-2, 6.2.11.8).
    [Fact]
    public void AFontWithoutASpaceGlyphGetsNoSpace()
    {
        var nospace = WithoutSpace(DejaVuBytes);
        var bytes = Render(PdfConformance.PdfA2a, false, 400, (d, _) => d.Add(new Paragraph("alphabeta\ngamma",
            new TextStyle { FontRef = d.UseTrueTypeFont(nospace), FontSize = 10 })));

        Assert.Equal(["alphabeta", "gamma"], Strings(bytes));
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf("2a", bytes)));
    }

    // The space that ends a word stands in the word's own sequence: inside Link for a linked word,
    // also where unlinked text follows, and in the paragraph's sequence otherwise. The link's
    // description has the words and no space at its end.
    [Theory]
    [InlineData(100, HorizontalAlignment.Left, "/P{[see ]}/Link{[the ][linked ][words here ]}/P{[after it ]}")]
    [InlineData(100, HorizontalAlignment.Justify, "/P{[see ]}/Link{[the ][linked ][words ][here ]}/P{[after it ]}")]
    [InlineData(130, HorizontalAlignment.Left, "/P{[see ]}/Link{[the linked ][words here ]}/P{[after ][it ]}")]
    [InlineData(400, HorizontalAlignment.Left, "/P{[see ]}/Link{[the linked words here ]}/P{[after it ]}")]
    public void TheSpaceAfterALinkedWordStandsInTheLinkSequence(double width, HorizontalAlignment alignment, string expected)
    {
        var bytes = Render(PdfConformance.PdfUA1, false, width, (d, s) =>
        {
            var link = new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/" };
            d.Add(new Paragraph([new TextRun("see ", s), new TextRun("the linked words here", link), new TextRun(" after it", s)]) { Alignment = alignment });
        });

        Assert.Equal(expected, Marked(bytes));
        Assert.Contains("(the linked words here)", PdfTestUtil.DecompressAllFlatStreams(bytes) + System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }

    private static void RequireVeraPdf()
    {
        if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
            OracleGate.Unavailable("verapdf");
    }

    private static string Marked(byte[] pdf)
    {
        var strings = new Queue<string>(Strings(pdf));
        var text = new System.Text.StringBuilder();
        foreach (var line in PdfTestUtil.DecompressAllFlatStreams(pdf).Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.EndsWith(" BDC", StringComparison.Ordinal)) text.Append(line[..line.IndexOf(' ')]).Append('{');
            else if (line == "EMC") text.Append('}');
            else if (line.EndsWith(" Tj", StringComparison.Ordinal)) text.Append('[').Append(strings.Dequeue()).Append(']');
        }

        return text.ToString();
    }

    // The font with U+0020 taken out of its Unicode cmap subtables.
    internal static byte[] WithoutSpace(byte[] font)
    {
        var bytes = (byte[])font.Clone();
        ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at));
        uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
        void Put16(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at), (ushort)v);
        void Put32(int at, uint v) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at), v);
        var cmap = 0;
        for (var i = 0; i < U16(4); i++)
            if (U32(12 + i * 16) == 0x636D6170) cmap = (int)U32(12 + i * 16 + 8);
        var done = new HashSet<int>();
        for (var i = 0; i < U16(cmap + 2); i++)
        {
            var at = cmap + (int)U32(cmap + 4 + i * 8 + 4);
            if (!done.Add(at)) continue;
            if (U16(at) == 4)
            {
                var segments = U16(at + 6) / 2;
                for (var s = 0; s < segments; s++)
                {
                    var start = at + 16 + segments * 2 + s * 2;
                    if (U16(start) == 0x20 && U16(at + 14 + s * 2) > 0x20 && U16(at + 16 + segments * 6 + s * 2) == 0) Put16(start, 0x21);
                }
            }
            else if (U16(at) == 12)
            {
                for (var g = 0; g < U32(at + 12); g++)
                {
                    var group = at + 16 + g * 12;
                    if (U32(group) == 0x20 && U32(group + 4) > 0x20) { Put32(group, 0x21); Put32(group + 8, U32(group + 8) + 1); }
                }
            }
        }

        return bytes;
    }
}
