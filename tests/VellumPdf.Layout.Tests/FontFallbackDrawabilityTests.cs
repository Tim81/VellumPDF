// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using Xunit;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the list rule that decides whether an entry can be drawn says about a style with a
/// fallback chain (#601), and the two draw-time cases of the chain: a page reference's label and a
/// band's cut tail. The rule asks the document, so each row builds the document's own fonts with
/// the kernel document and compares an entry whose chain is fine with one whose chain the emitter
/// would refuse.
/// </summary>
public sealed class FontFallbackDrawabilityTests
{
    private static EmbeddedFontHandle Sans(PdfDocument pdf) =>
        pdf.UseTrueTypeFont(File.ReadAllBytes(Path.Combine(FontsDir, "LiberationSans-Regular.ttf")));

    private static bool Holds(PdfDocument pdf, ListElement list)
    {
        var run = ListLayoutRun.Begin(pdf, out var previous);
        try
        {
            return ListRenderer.HoldsUndrawableEntry(list, run);
        }
        finally
        {
            ListLayoutRun.End(previous);
        }
    }

    private static ListElement OneItem(string text, TextStyle style) =>
        new ListElement().Add(new ListItem(text, style));

    private static ListElement OneRunItem(string text, TextStyle style) =>
        new ListElement().Add(new ListItem([new TextRun(text, style)]));

    [Fact]
    public void AnEntryWhoseChainTheDocumentOwns_CanBeDrawn()
    {
        var pdf = new PdfDocument();
        var sans = Sans(pdf);
        var dejavu = pdf.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = sans, FallbackFonts = [dejavu] };

        Assert.False(Holds(pdf, OneItem("a☉", style)));
        Assert.False(Holds(pdf, OneRunItem("a☉", style)));
    }

    [Fact]
    public void AForeignFallback_MakesTheEntryUndrawable_EvenWhenTheDocumentDefinesItsResourceName()
    {
        var pdf = new PdfDocument();
        var sans = Sans(pdf);
        pdf.UseTrueTypeFont(DejaVuBytes);

        // The other document's first font is called TT1, which this document defines too, so the
        // document's own font check accepts the handle; the emitter refuses it for not being its own.
        using var other = new Document();
        var foreign = other.UseTrueTypeFont(Bytes("LiberationMono-Regular.ttf"));
        Assert.Equal("TT1", foreign.ResourceName);

        var style = new TextStyle { FontRef = sans, FallbackFonts = [foreign] };
        Assert.True(Holds(pdf, OneItem("abc", style)));
        Assert.True(Holds(pdf, OneRunItem("abc", style)));
    }

    [Theory]
    [InlineData(Standard14.Symbol)]
    [InlineData(Standard14.ZapfDingbats)]
    [InlineData((Standard14)99)]
    public void AChainOnAPrimaryItCannotExtend_MakesTheEntryUndrawable(Standard14 font)
    {
        var pdf = new PdfDocument();
        var dejavu = pdf.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { Font = font, FallbackFonts = [dejavu] };

        Assert.True(Holds(pdf, OneItem("abc", style)));
    }

    [Fact]
    public void AStandardFourteenPrimaryWithAChain_IsUndrawableUnderAClaimOnly()
    {
        var pdf = new PdfDocument();
        var dejavu = pdf.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [dejavu] };

        Assert.False(Holds(pdf, OneItem("abc", style)));
        pdf.Conformance = PdfConformance.PdfA2u;
        Assert.True(Holds(pdf, OneItem("abc", style)));
    }

    [Theory]
    [InlineData("a⚹", true)]
    [InlineData("a☉", false)]
    [InlineData("a﻿", true)]
    public void ACharacterTheClaimRefuses_MakesTheEntryUndrawable_UnderTheClaim(string text, bool undrawable)
    {
        var pdf = new PdfDocument { Conformance = PdfConformance.PdfA2u };
        var sans = Sans(pdf);
        var dejavu = pdf.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = sans, FallbackFonts = [dejavu] };

        Assert.Equal(undrawable, Holds(pdf, OneItem(text, style)));
        Assert.Equal(undrawable, Holds(pdf, OneRunItem(text, style)));
    }

    [Fact]
    public void WithoutAClaim_AnUncoveredCharacterIsDrawable()
    {
        var pdf = new PdfDocument();
        var sans = Sans(pdf);
        var dejavu = pdf.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = sans, FallbackFonts = [dejavu] };

        Assert.False(Holds(pdf, OneItem("a⚹", style)));
    }

    // A list of a document that holds a foreign fallback is refused where the text is drawn, and
    // the same list with the document's own font saves: the drawability rule changes only how the
    // list is laid out, never what the emitter then refuses.
    [Fact]
    public void AForeignFallbackInAList_IsRefused_AndTheSameListWithAnOwnFontSaves()
    {
        string Run(bool foreign)
        {
            using var doc = NewDocument(PdfConformance.None);
            var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
            using var other = new Document();
            other.UseTrueTypeFont(Bytes("LiberationMono-Regular.ttf"));
            var chained = new TextStyle
            {
                FontRef = sans,
                FallbackFonts = [foreign ? other.UseTrueTypeFont(DejaVuBytes) : doc.UseTrueTypeFont(DejaVuBytes)],
            };

            // Four lead lines leave the list's first entry the last place on the page.
            for (var i = 0; i < 4; i++)
                doc.Add(new Paragraph("lead" + i, new TextStyle { FontSize = 10 }) { Margins = EdgeInsets.Zero });
            doc.PageSize = new PdfRectangle(0, 0, 200, 100);
            doc.Margins = new EdgeInsets(10);
            var list = new ListElement(ListStyle.OrderedDecimal)
                .Add(new ListItem("one", new TextStyle { FontSize = 10 }))
                .Add(new ListItem("two", chained));
            doc.Add(list);
            try
            {
                return string.Join("|", ShowLines(Save(doc)));
            }
            catch (ArgumentException e)
            {
                return "ArgumentException " + e.ParamName;
            }
        }

        Assert.Equal("ArgumentException FallbackFonts", Run(foreign: true));
        Assert.NotEqual(string.Empty, Run(foreign: false));
    }

    private static byte[] Bytes(string file) => File.ReadAllBytes(Path.Combine(FontsDir, file));

    // ── draw-time cases ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void APageReferenceLabelWithAnUncoveredCharacter_IsRefusedWhereItIsDrawn()
    {
        using var doc = NewDocument(PdfConformance.PdfA2u);
        var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        var dejavu = doc.UseTrueTypeFont(DejaVuBytes);
        var chain = new TextStyle { FontRef = sans, FallbackFonts = [dejavu] };

        // U+26B9 is in neither font, and the label is "<prefix>1", known only once the pages exist.
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "⚹");
        doc.Add(new Paragraph([new TextRun("see page ", chain), TextRun.PageReference("target", chain)]));
        doc.Add(new Paragraph("target text", chain) { Anchor = "target" });

        var e = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("cannot be saved again", again.Message, StringComparison.Ordinal);

        // The same document with a label every font covers saves.
        using var fine = NewDocument(PdfConformance.PdfA2u);
        var s2 = fine.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        var d2 = fine.UseTrueTypeFont(DejaVuBytes);
        var chain2 = new TextStyle { FontRef = s2, FallbackFonts = [d2] };
        fine.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal, "☉");
        fine.Add(new Paragraph([new TextRun("see page ", chain2), TextRun.PageReference("target", chain2)]));
        fine.Add(new Paragraph("target text", chain2) { Anchor = "target" });
        Assert.Contains("<0EE1>", string.Join("|", ShowLines(Save(fine))), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUncoveredCharacterInTheCutTailOfAFooter_IsNotDrawn_SoItIsNotRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfA2u);
        var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        var dejavu = doc.UseTrueTypeFont(DejaVuBytes);
        var chain = new TextStyle { FontRef = sans, FallbackFonts = [dejavu] };
        doc.Add(new Paragraph("body", chain));

        // About 1,000 pt of text on a 451 pt band; the character sits at the end, past the cut.
        doc.SetFooter(string.Concat(Enumerable.Repeat("word ", 200)) + "⚹", chain);

        var pdf = Save(doc);
        Assert.DoesNotContain("<0000>", string.Join("|", ShowLines(pdf)), StringComparison.Ordinal);
        Assert.NotEmpty(ShowLines(pdf));
    }
}
