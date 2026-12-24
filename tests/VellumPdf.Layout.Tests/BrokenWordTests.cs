// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A word cut over two or more lines of one page is shown inside one <c>Span</c> with the whole
/// word as <c>ActualText</c>, in a tagged document (#602; ISO 32000-1, 14.9.4).
/// </summary>
public sealed partial class WordSpaceTests
{
    private const string Long = "supercalifragilisticexpialidocious";

    private static TextStyle Linked(TextStyle s) =>
        new() { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/" };

    // A value that is not ASCII is written as UTF-16BE after its byte order mark.
    private static string Utf16Span(string text) =>
        "/Span <</ActualText (\u00FE\u00FF" + Encoding.Latin1.GetString(Encoding.BigEndianUnicode.GetBytes(text)) + ")>> BDC";

    // Every content stream on its own: each BDC and BMC has its EMC, and neither kind of pair
    // crosses BT and ET (ISO 32000-1, 14.6).
    private static void AssertBalanced(byte[] pdf)
    {
        var file = Encoding.Latin1.GetString(pdf);
        var streams = 0;
        for (var at = file.IndexOf("\nstream\n", StringComparison.Ordinal); at >= 0;
             at = file.IndexOf("\nstream\n", at + 1, StringComparison.Ordinal))
        {
            var dictionary = file[file.LastIndexOf("obj\n", at, StringComparison.Ordinal)..at];
            var length = Regex.Match(dictionary, @"/Length (\d+)");
            if (!length.Success || !dictionary.Contains("/FlateDecode", StringComparison.Ordinal)) continue;

            using var input = new MemoryStream(pdf, at + "\nstream\n".Length, int.Parse(length.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            using var zlib = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            var lines = Encoding.Latin1.GetString(output.ToArray()).Split('\n');
            if (!lines.Contains("BT")) continue;

            streams++;
            var open = new Stack<string>();
            foreach (var line in lines)
            {
                if (line == "BT") open.Push("BT");
                else if (line == "BMC" || line.EndsWith(" BMC", StringComparison.Ordinal) || line.EndsWith(" BDC", StringComparison.Ordinal)) open.Push("BDC");
                else if (line == "ET") Assert.Equal("BT", Assert.Single(open.Take(1)));
                else if (line == "EMC") Assert.Equal("BDC", Assert.Single(open.Take(1)));
                else continue;

                if (line is "ET" or "EMC") open.Pop();
            }

            Assert.Empty(open);
        }

        Assert.True(streams > 0, "no content stream with text was read");
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Justify)]
    public void AWordCutOverLines_isOneSpanWithTheWholeWord(HorizontalAlignment alignment)
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph(Long, s) { Alignment = alignment }));

        Assert.True(Strings(bytes).Count > 1);
        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void AnUntaggedDocument_writesNoSpanForACutWord()
    {
        var bytes = Render(PdfConformance.None, false, 100, (d, s) => d.Add(new Paragraph(Long, s)));

        Assert.True(Strings(bytes).Count > 1);
        Assert.Empty(Replacements(bytes));
    }

    // The sequence opens before the word's first line and closes after its last.
    [Fact]
    public void TheSpan_holdsTheLinesOfTheWordOnly()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph("a " + Long + " b c d", s)));

        Assert.Equal("/P{[a ]/Span{[supercalifra][gilisticexpia][lidocious ]}[b c d ]}", Marked(bytes));
        AssertBalanced(bytes);
    }

    // The word's last line holds the word alone, so its value ends in the space of that line end.
    [Fact]
    public void ALinkedCutWord_holdsTheSpaceOfItsLineEnd()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(
            [new TextRun(Long, Linked(s)), new TextRun(" b", s)])));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALinkedCutWordOfACell_holdsTheSpaceOfItsLineEnd(PdfConformance claim)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 120,
            new Cell([new TextRun(Long, Linked(s)), new TextRun(" b", s)]))));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    // A tagged link under PDF/UA-1 shows a piece with no width outside the link, so a sequence over
    // the word would cross the link's sequence.
    [Fact]
    public void ALinkedCutWordThatStartsWithAPieceOfNoWidth_getsNoSpanUnderPdfUA1()
    {
        var width = -1.0;
        var bytes = Render(PdfConformance.PdfUA1, false, 100, (d, s) =>
        {
            width = s.MeasureString("\u200B");
            d.Add(new Paragraph([new TextRun("\u200B", Linked(s)), new TextRun(Long, Linked(s))]));
        });

        Assert.Equal(0, width);
        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void ALinkedCutWordOfACellThatStartsWithAPieceOfNoWidth_getsNoSpanUnderPdfUA1()
    {
        var bytes = Render(PdfConformance.PdfUA1, true, 400, (d, s) => d.Add(Table(s, 120,
            new Cell([new TextRun("\u200B", Linked(s)), new TextRun(Long, Linked(s))]))));

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    // The replaced run's sequence ends inside the link's own, before the link changes.
    [Fact]
    public void ALinkedCellRunWithActualText_isDescribedByTheReplacementUnderPdfUA1()
    {
        var bytes = Render(PdfConformance.PdfUA1, true, 400, (d, s) => d.Add(Table(s, 120,
            new Cell([new TextRun("Q", Linked(s)) { ActualText = "Lilith" }, new TextRun(" b", s)]))));

        Assert.Equal(["Lilith"], Regex.Matches(Encoding.Latin1.GetString(bytes), @"/Contents \((?<t>[^)]*)\)")
            .Select(m => m.Groups["t"].Value));
        AssertBalanced(bytes);
    }

    // The word's last line ends in a fallback font, and "x" stands at the start of the next one.
    [Fact]
    public void ACutWordThatEndsInAFallbackFont_leavesTheNextLineWhereItWas()
    {
        var bytes = Render(PdfConformance.PdfA2a, false, 100, (d, s) => d.Add(new Paragraph(Long + "\u2103 x",
            new TextStyle { FontRef = d.UseTrueTypeFont(LiberationMonoBytes), FontSize = 10, FallbackFonts = [s.FontRef.Embedded] })));

        Assert.Equal([Utf16Span(Long + "\u2103 ")], Replacements(bytes));
        Assert.Equal(20, Matrices(bytes)[^1].X, 3);
        AssertBalanced(bytes);
    }

    [Fact]
    public void AWordCutOverPages_writesNoSpan()
    {
        using var doc = NewDocument(PdfConformance.None);
        doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, 70, 66);
        doc.Margins = new EdgeInsets(20);
        doc.Add(new Paragraph(Long, new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 }));

        var bytes = Save(doc);

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutInACell_isOneSpan(bool runs)
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
        {
            var table = new TableElement();
            table.AddRow().AddCell(runs ? new Cell([new TextRun(Long, s)]) : new Cell(Long) { Style = s });
            d.Add(table);
        });

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    // A table that a caller's renderer lays out is read unbroken: the line break is measured in the
    // word, and a line of breaks alone is not drawn.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnUnbrokenCellWithControlCharacters_writesNoSpan(bool runs, bool head)
    {
        var text = head ? new string('\n', 40) + Long : Long + "\n";
        var bytes = Render(PdfConformance.None, true, 400, (d, s) =>
        {
            var table = new TableElement().SetColumnWidths(96);
            table.AddRow().AddCell(runs ? new Cell([new TextRun(text, s)]) : new Cell(text) { Style = s });
            d.Add(new Caller(new TableRenderer(table)));
        });

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    private sealed class Caller(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    // The bound of TextRun.ActualText, with the space counted.
    [Theory]
    [InlineData(16_380, true)]
    [InlineData(16_381, false)]
    public void TheLongestWordThatGetsASpan(int letters, bool span)
    {
        var word = new string('a', letters);
        var bytes = Render(PdfConformance.None, true, 400, (d, s) =>
            d.Add(new Paragraph(word, new TextStyle { FontRef = s.FontRef, FontSize = 1 })));

        string[] expected = span ? [Span(word + " ")] : [];
        Assert.Equal(expected, Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void TwoCutWordsWithALineBreakBetween_areTwoSpans()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(Long + "\n" + Long, s)));

        Assert.Equal([Span(Long + " "), Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void AWordCutAfterATab_isOneSpan()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph("a\t" + Long, s) { TabStops = [new TabStop(30)] }));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    // The row is cut over pages. A word that lies on one page gets its sequence.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWordCutInARowThatSplitsOverPages_balancesEveryPage(bool linked)
    {
        using var doc = NewDocument(linked ? PdfConformance.PdfUA1 : PdfConformance.None);
        doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, 100, 130);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        var words = string.Join(' ', Enumerable.Repeat(Long, 6));
        doc.Add(Table(style, 60, new Cell(words) { Style = linked ? Linked(style) : style }));

        var bytes = Save(doc);

        // Four lines a word and six a page: words 1, 3, 4 and 6 lie on one page.
        Assert.Equal(4, Replacements(bytes).Count);
        Assert.All(Replacements(bytes), r => Assert.Equal(Span(Long + " "), r));
        AssertBalanced(bytes);
        // The row is one TD with one P, which holds a Link for each page (#285, #550).
        var links = string.Join(",", Enumerable.Repeat("Link", PlacementLoopSupport.PageCount(bytes)));
        Assert.Equal(
            [linked ? $"Table(TR(TD(P({links}))))" : "Table(TR(TD(P)))"], CaptionSupport.Subtrees(bytes, "Table"));
    }

    // Hebrew, in the order of the text, and a letter outside the Basic Multilingual Plane.
    [Theory]
    [InlineData("\u05D0\u05D1\u05D2\u05D3\u05D4\u05D5\u05D6\u05D7\u05D8\u05D9")]
    [InlineData("\U0001D538")]
    public void ACutWordOutsideAscii_isOneSpan(string letters)
    {
        var word = string.Concat(Enumerable.Repeat(letters, 10));
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(word, s)));

        Assert.Equal([Utf16Span(word + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void AnAddressCutAtItsPlaces_isOneSpan()
    {
        const string Address = "https://example.com/aaaa/bbbb/cccc";
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
        {
            d.BreakLongWordsAtPlaces = true;
            d.Add(new Paragraph(Address, s));
        });

        Assert.Equal([Span(Address + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    // What the sequences rest on: the lines of a cut word hold the word and nothing else, in every
    // wrap. Courier is 6 pt a character, so a line of 60 holds ten.
    [Theory]
    [InlineData("paragraph", false)]
    [InlineData("paragraph", true)]
    [InlineData("tabs", false)]
    [InlineData("tabs", true)]
    [InlineData("string cell", false)]
    [InlineData("string cell", true)]
    [InlineData("unbroken string cell", false)]
    [InlineData("run cell", false)]
    [InlineData("run cell", true)]
    public void TheLinesOfACutWord_holdNothingElse(string wrap, bool atPlaces)
    {
        var style = new TextStyle { Font = Standard14.Courier, FontSize = 10 };
        var other = new TextStyle { Font = Standard14.Courier, FontSize = 10 };
        const string Address = "aa/bbbbbbbbbbbb/cc";
        var text = "x " + Long + " y " + Address + " z";
        TextRun[] runs = [new TextRun("x " + Long[..5], style), new TextRun(Long[5..] + " y " + Address + " z", other)];
        if (wrap == "tabs")
        {
            text = "x\t" + Long + "\ty " + Address + "\tz";
            runs = [new TextRun(text, style)];
        }

        List<string> lines = [];
        List<bool> cut = [];
        if (wrap is "paragraph" or "tabs")
        {
            var (wrapped, ends) = ParagraphRenderer.WordWrapWith(
                runs, 60, out _, wrap == "tabs" ? [new TabStop(30)] : null, atPlaces: atPlaces);
            lines = [.. wrapped.Select(l => string.Concat(l.Select(f => f.Text)))];
            cut = [.. ends.Select(e => e == LineEnd.Forced)];
        }
        else if (wrap == "run cell")
        {
            var found = new CellRunText(runs).Lines(60, true, atPlaces);
            lines = [.. found];
            cut = [.. lines.Select((_, i) => i + 1 < found.Count && found.CutAfter(i))];
        }
        else
        {
            var found = (CellStringLines)TableRenderer.WordWrapLines(text, style, 60, wrap == "string cell", atPlaces);
            lines = [.. found];
            cut = [.. lines.Select((_, i) => found.CutAfter(i))];
        }

        var words = new List<string>();
        var word = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (!cut[i] && word.Length == 0) continue;
            word.Append(lines[i]);
            if (cut[i]) continue;
            words.Add(word.ToString());
            word.Clear();
        }

        Assert.Equal([Long, Address], words);
    }

    // A run with ActualText has its own span, and a private-use character stands for itself.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWordThatCannotBeAReplacement_getsNoSpanOfItsOwn(bool replaced)
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph([replaced
                ? new TextRun(Long, s) { ActualText = "Q" }
                : new TextRun(Long + "\uF000", s)])));

        string[] expected = replaced ? [Span("Q ")] : [];
        Assert.Equal(expected, Replacements(bytes));
        AssertBalanced(bytes);
    }

    // Under PDF/UA-1 a link has a sequence and a text object of its own, and the word's Span lies
    // inside it.
    [Fact]
    public void ALinkedCutWordUnderPdfUA1_isASpanInsideItsLink()
    {
        var bytes = Render(PdfConformance.PdfUA1, false, 100, (d, s) => d.Add(new Paragraph(
            [new TextRun(Long, Linked(s)), new TextRun(" b", s)])));

        Assert.Equal("/Link{/Span{[supercalifra][gilisticexpia][lidocious ]}}/P{[b ]}", Marked(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void ACutWordThatChangesLink_getsNoSpan()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(
            [new TextRun(Long, Linked(s)), new TextRun(Long, new TextStyle { FontRef = s.FontRef, FontSize = 10, LinkUri = "https://example.com/b" })])));

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    // The canvas refuses U+001B in ActualText, so without the check a file that saved before would
    // not save.
    [Theory]
    [InlineData(0xFEFF)]
    [InlineData(0xFFFE)]
    [InlineData(0x0001)]
    [InlineData(0x001B)]
    public void ACutWordWithACharacterNoReplacementMayHold_getsNoSpan(int character)
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(Long + (char)character, s)));

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    // The line break stands inside the text, so no line of the word is empty.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnbrokenCellWithABreakBetweenTwoWords_writesNoSpanOverBoth(bool runs)
    {
        const string Text = "supercalifragil\nisticexpialidocious";
        var bytes = Render(PdfConformance.None, true, 400, (d, s) =>
        {
            var table = new TableElement().SetColumnWidths(96);
            table.AddRow().AddCell(runs ? new Cell([new TextRun(Text, s)]) : new Cell(Text) { Style = s });
            d.Add(new Caller(new TableRenderer(table)));
        });

        Assert.Empty(Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void AHeading_hasTheSpanToo()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Heading(Long, s)));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void AListItem_hasTheSpanToo()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new ListElement { DefaultStyle = s }.Add(new ListItem(Long, s))));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Fact]
    public void ACaption_hasTheSpanToo()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
        {
            var table = new TableElement { DefaultCellStyle = s, Caption = new Caption(Long, s) }.SetColumnWidths(60);
            table.AddRow().AddCell("a");
            d.Add(table);
        });

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        AssertBalanced(bytes);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void Pdftotext_readsACutWordWhole_andVeraPdfAccepts(PdfConformance claim, string flavour)
    {
        var bytes = Render(claim, false, 100, (d, s) => d.Add(new Paragraph(Long, s)));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        using var dir = new TempDir();
        var path = dir.Path("cut.pdf");
        File.WriteAllBytes(path, bytes);
        if (!ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        Assert.Contains(Long, text, StringComparison.Ordinal);
        RequireVeraPdf();
        Assert.Empty(FailedRules(VeraPdf(flavour, bytes)));
    }
}
