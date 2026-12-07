// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionNumberingGridTests;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>The cases of <see cref="TextRun.CaptionReference"/> that the grid does not vary (#301).</summary>
public sealed class CaptionReferenceTests
{
    private static readonly TextStyle Plain = Courier10;

    // The text of the page, one string per Tj, joined: the reference sits between markers.
    private static string Text(byte[] pdf) =>
        string.Concat(PageContents(pdf).SelectMany(c => CaptionNumberingGridTests.Tjs(c).Select(CaptionNumberingGridTests.Decode)));

    private static string Reference(CaptionCounter counter, bool includeLabel, int count = 1, HeadingNumbering? headings = null)
    {
        using var doc = Doc();
        if (headings is not null) doc.HeadingNumbering = headings;
        doc.CaptionNumbering = new CaptionNumbering { Tables = counter };
        if (headings is not null) doc.Add(new Heading("H", Plain));
        for (var i = 1; i <= count; i++)
            doc.Add(Table(1, new Caption("cap", Plain), anchor: "t" + i));
        doc.Add(new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("t" + count, Plain, includeLabel), new TextRun(">", Plain)]));
        return Regex.Match(Text(Save(doc)), "<(.*?)>").Groups[1].Value;
    }

    [Fact]
    public void TheReferenceReadsLabelSeparatorAndCount_butNotTheSuffixOrTheTextSeparator()
    {
        var counter = new CaptionCounter { Label = "Tabel", LabelSeparator = "_", Suffix = ":", TextSeparator = " - " };
        Assert.Equal("Tabel_2", Reference(counter, true, 2));
        Assert.Equal("2", Reference(counter, false, 2));
    }

    [Fact]
    public void AnEmptyLabelPrintsNoSeparator()
    {
        var counter = new CaptionCounter { LabelSeparator = "###" };
        Assert.Equal("1", Reference(counter, true));
        Assert.Equal("1", Reference(counter, false));
    }

    [Theory]
    [InlineData(NumberingFormat.UpperRoman, 4, "Tabel IV")]
    [InlineData(NumberingFormat.LowerRoman, 9, "Tabel ix")]
    [InlineData(NumberingFormat.UpperAlpha, 28, "Tabel AB")]
    [InlineData(NumberingFormat.LowerAlpha, 3, "Tabel c")]
    [InlineData(NumberingFormat.Decimal, 12, "Tabel 12")]
    public void TheReferenceWritesTheCountInTheCountersFormat(NumberingFormat format, int count, string expected) =>
        Assert.Equal(expected, Reference(new CaptionCounter { Label = "Tabel", Format = format }, true, count));

    [Fact]
    public void TheChapterPartAndItsSeparatorLeadTheCount()
    {
        var counter = new CaptionCounter { Label = "Tabel", ChapterLevel = 0, ChapterSeparator = "/" };
        Assert.Equal("Tabel 1/2", Reference(counter, true, 2, new HeadingNumbering()));
        Assert.Equal("1/2", Reference(counter, false, 2, new HeadingNumbering()));
    }

    [Fact]
    public void TheDefaultIncludesTheLabel()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Tabel" } };
        doc.Add(Table(1, new Caption("cap", Plain), anchor: "t"));
        doc.Add(new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("t", Plain), new TextRun(">", Plain)]));
        Assert.Contains("<Tabel 1>", Text(Save(doc)), StringComparison.Ordinal);
    }

    // Nothing is stored in an element, so a document built again from the same elements saves the same bytes.
    [Fact]
    public void TheSameElementsInAnotherDocumentSaveTheSameBytes()
    {
        var table = Table(1, new Caption("cap", Plain), anchor: "t");
        var paragraph = new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("t", Plain), new TextRun(">", Plain)]);

        byte[] Build()
        {
            using var doc = Doc();
            doc.Timestamp = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
            doc.DocumentId = new byte[16];
            doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Tabel" } };
            doc.Add(table);
            doc.Add(paragraph);
            return Save(doc);
        }

        var first = Build();
        Assert.Contains("<Tabel 1>", Text(first), StringComparison.Ordinal);
        Assert.Equal(first, Build());
    }

    [Fact]
    public void TheMethodRefusesItsArguments()
    {
        Assert.Throws<ArgumentNullException>(() => TextRun.CaptionReference(null!, Plain));
        Assert.Throws<ArgumentNullException>(() => TextRun.CaptionReference("a", null!));
        Assert.Throws<ArgumentException>(() => TextRun.CaptionReference("", Plain));
        Assert.Throws<ArgumentException>(() => TextRun.CaptionReference("a b", Plain));
        Assert.Throws<ArgumentException>(() => TextRun.CaptionReference(new string('a', 128), Plain));
        Assert.NotNull(TextRun.CaptionReference(new string('a', 127), Plain));
    }

    [Fact]
    public void AReferenceRunHoldsNoTextOfItsOwn()
    {
        var run = TextRun.CaptionReference("a", Plain);
        Assert.Equal("", run.Text);
        Assert.Null(run.Anchor);
    }

    [Fact]
    public void ABandZoneRefusesIt_namingTheKind()
    {
        var ex = Assert.Throws<ArgumentException>(() => new BandZone([TextRun.CaptionReference("a", Plain)]));
        Assert.Contains("caption reference", ex.Message, StringComparison.Ordinal);
        Assert.Contains("index 0", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReferenceLaidOutOutsideASave_isRefusedNamingItsKind()
    {
        var renderer = new VellumPdf.Layout.Rendering.ParagraphRenderer(new Paragraph([TextRun.CaptionReference("t", Plain)]));
        var ex = Assert.Throws<InvalidOperationException>(
            () => renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 100, 100))));
        Assert.Contains("The caption reference to the anchor 't' was laid out outside a save", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReferenceInTheCaptionOfItsOwnElementResolves()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Tabel", Suffix = ":" } };
        doc.Add(Table(1, new Caption([new TextRun("(see <", Plain), TextRun.CaptionReference("t", Plain), new TextRun(">)", Plain)]), anchor: "t"));
        Assert.Contains("Tabel 1: (see <Tabel 1>)", Text(Save(doc)), StringComparison.Ordinal);
    }

    [Fact]
    public void AReferenceToAnImageInABlock_isAcceptedBesideAParagraphThatHoldsAnAnchor()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Figures = new CaptionCounter { Label = "Figuur" } };
        doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page }
            .Add(new Paragraph("p", Plain) { Anchor = "para" })
            .Add(Image(10, 10, new Caption("cap", Plain), width: 40, anchor: "img")));
        doc.Add(new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("img", Plain), new TextRun(">", Plain)]));
        Assert.Contains("<Figuur 1>", Text(Save(doc)), StringComparison.Ordinal);
    }

    [Fact]
    public void ALaterNumberedElementDoesNotMoveTheEarlierReference()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Tabel" } };
        doc.Add(new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("second", Plain), new TextRun(">", Plain)]));
        doc.Add(Table(1, new Caption("one", Plain), anchor: "first"));
        doc.Add(Table(1, new Caption("two", Plain), anchor: "second"));
        Assert.Contains("<Tabel 2>", Text(Save(doc)), StringComparison.Ordinal);
    }

    [Fact]
    public void ACaptionWithNumberedFalseBeforeTheTarget_leavesTheCountAlone()
    {
        using var doc = Doc();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Tabel" } };
        doc.Add(Table(1, new Caption("skip", Plain) { Numbered = false }));
        doc.Add(Table(1, new Caption("target", Plain), anchor: "t"));
        doc.Add(new Paragraph([new TextRun("<", Plain), TextRun.CaptionReference("t", Plain), new TextRun(">", Plain)]));
        Assert.Contains("<Tabel 1>", Text(Save(doc)), StringComparison.Ordinal);
    }
}
