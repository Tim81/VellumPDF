// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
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

    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Justify)]
    public void AWordCutOverLines_isOneSpanWithTheWholeWord(HorizontalAlignment alignment)
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph(Long, s) { Alignment = alignment }));

        Assert.True(Strings(bytes).Count > 1);
        Assert.Equal([Span(Long + " ")], Replacements(bytes));
    }

    [Fact]
    public void AnUntaggedDocument_writesNoSpanForACutWord()
    {
        var bytes = Render(PdfConformance.None, false, 100, (d, s) => d.Add(new Paragraph(Long, s)));

        Assert.True(Strings(bytes).Count > 1);
        Assert.Empty(Replacements(bytes));
    }

    // The text before the word and after it stays outside the sequence, the space after it inside.
    [Fact]
    public void TheSpan_holdsTheWordAndItsSpaceOnly()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) =>
            d.Add(new Paragraph("a " + Long + " b c d", s)));

        Assert.Equal([Span(Long + " ")], Replacements(bytes));
        Assert.Contains("/Span{[", Marked(bytes), StringComparison.Ordinal);
    }

    // A linked word takes the sequence without the space that the unlinked text after it holds.
    [Fact]
    public void ALinkedCutWord_closesBeforeTheUnlinkedSpace()
    {
        var bytes = Render(PdfConformance.None, true, 100, (d, s) => d.Add(new Paragraph(
            [new TextRun(Long, Linked(s)), new TextRun(" b", s)])));

        Assert.Equal([Span(Long)], Replacements(bytes));
    }

    [Fact]
    public void AWordCutOverPages_writesNoSpan()
    {
        using var doc = NewDocument(PdfConformance.None);
        doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, 70, 66);
        doc.Margins = new EdgeInsets(20);
        doc.Add(new Paragraph(Long, new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 }));

        Assert.Empty(Replacements(Save(doc)));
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
    }

    // Under PDF/A-2a the space moves into the linked word's string, so the word's sequence holds
    // it. Without that move it stays outside, with the text after the link.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, " ")]
    [InlineData(PdfConformance.PdfUA1, "")]
    public void ALinkedCutWordOfACell_holdsTheSpaceItTakes(PdfConformance claim, string taken)
    {
        var bytes = Render(claim, true, 400, (d, s) => d.Add(Table(s, 120,
            new Cell([new TextRun(Long, Linked(s)), new TextRun(" b", s)]))));

        Assert.Equal([Span(Long + taken)], Replacements(bytes));
    }

    // The last line of the word ends in a fallback font, which takes the space before "x". The word
    // is shown apart from "x", so the text matrix is set where "x" starts.
    [Fact]
    public void TheTextAfterACutWordThatEndsInAFallbackFont_staysWhereItWas()
    {
        var x = 0.0;
        var bytes = Render(PdfConformance.PdfA2a, false, 100, (d, s) =>
        {
            var style = new TextStyle
            {
                FontRef = d.UseTrueTypeFont(LiberationMonoBytes),
                FontSize = 10,
                FallbackFonts = [s.FontRef.Embedded],
            };
            x = 20 + style.MeasureString("ious\u2103 ");
            d.Add(new Paragraph(Long + "\u2103 x", style));
        });

        Assert.Equal(x, Matrices(bytes)[^1].X, 3);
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
