// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.ClaimReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The report of a heading level that breaks ISO 14289-1:2014, 7.4.2 under a PDF/UA-1 claim (#767).
/// The clause: H1 is the first heading, and a descent proceeds in strict numerical order without
/// skipping a level ("H1 H2 H3 is permissible, while H1 H3 is not"); a document "may use more than
/// one instance of any specific tag level" and may rise to a shallower level at any point.
/// </summary>
public sealed class HeadingLevelReportTests
{
    private const string Clause = "ISO 14289-1:2014, 7.4.2";

    // The tags under PDF/UA-1, 1 for H1: level n is H(n+1) and a level below 0 is H6. Where any level
    // past the sixth would skip with those tags, every level past the sixth is H6.
    private static int[] TagsOf(int[] levels)
    {
        var own = levels.Select(l => l < 0 ? 6 : l + 1).ToArray();
        var skips = own.Where((tag, i) => tag > 6 && tag > (i == 0 ? 0 : own[i - 1]) + 1).Any();
        return skips ? [.. own.Select(tag => Math.Min(tag, 6))] : own;
    }

    // The clause, applied to a list of tags: the headings that are the first and not H1, and those
    // whose tag is more than one below the one before.
    private static int[] BreakingIndexes(int[] levels)
    {
        var tags = TagsOf(levels);
        var found = new List<int>();
        for (var i = 0; i < tags.Length; i++)
        {
            var allowed = i == 0 ? tags[i] == 1 : tags[i] <= tags[i - 1] + 1;
            if (!allowed) found.Add(i);
        }

        return [.. found];
    }

    public static TheoryData<int[]> Sequences => new()
    {
        // The issue's measured rows and the one it says must keep saving.
        { new[] { 2, 0 } },
        { new[] { 0, 2 } },
        { new[] { 0, 1 } },
        { new[] { 0, 1, 2, 2, 1 } },
        // The clause's own notes: H1 H2 H3 H4 H3 H4 H3 H4 H2 H3 is permissible.
        { new[] { 0, 1, 2, 3, 2, 3, 2, 3, 1, 2 } },
        // H1 to H6 and on to H8, one level at a time; level 7 after level 5 would skip and makes both H6.
        { new[] { 0, 1, 2, 3, 4, 5, 6, 7 } },
        { new[] { 0, 1, 2, 3, 4, 5, 7 } },
        { new[] { 0, 1, 2, 3, 4, 5 } },
        { new[] { 0, 9 } },
        // A break moves the baseline: H4 after the H3 that skipped is one level down and allowed.
        { new[] { 0, 2, 3 } },
        { new[] { 0, 2, 3, 5 } },
        { new[] { 0, -1 } },
        { new[] { 0, 1, 2, 3, 4, 9, -3, 5 } },
        // Only the first heading is checked for being H1; a rise past H1 is fine, a later skip is not.
        { new[] { 1 } },
        { new[] { 0, 2, 0, 2, 4 } },
        { new[] { 0, 3, 1, 2, 4 } },
        { new[] { 0 } },
    };

    [Theory]
    [MemberData(nameof(Sequences))]
    public void UnderPdfUa1_aHeadingThatIsFirstAndNotH1_orSkipsALevel_isReportedOnce_andNoOtherIs(int[] levels)
    {
        var doc = WithLevels(PdfConformance.PdfUA1, levels);

        var bytes = Save(doc);

        var reported = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa).ToList();
        var expected = BreakingIndexes(levels);
        Assert.Equal(expected, reported.Select(d => d.ElementIndex!.Value));
        Assert.All(reported, d =>
        {
            Assert.Equal(LayoutDiagnosticSeverity.Error, d.Severity);
            Assert.Equal(Clause, d.Clause);
            Assert.Equal(LayoutElementKind.Heading, d.ElementKind);
            Assert.Equal(1, d.Count);
            Assert.Contains($"\"h{d.ElementIndex}\"", d.Message);
            Assert.Contains($"(level {levels[d.ElementIndex!.Value]})", d.Message);
            Assert.Contains($"H{TagsOf(levels)[d.ElementIndex!.Value]}", d.Message);
        });

        // Nothing else is reported but the negative levels, and the headings are written as given.
        Assert.Equal(reported.Count + levels.Count(l => l < 0), doc.Diagnostics.Count);
        Assert.Equal(TagsOf(levels).Select(t => "H" + t), HeadingTypes(bytes));
    }

    [Theory]
    [MemberData(nameof(Sequences))]
    public void Strict_refusesExactlyTheSequencesThatAreReported_beforeAnyLayout(int[] levels)
    {
        // A negative level is a warning, which strict mode saves.
        var broken = BreakingIndexes(levels).Length > 0;
        var strict = WithLevels(PdfConformance.PdfUA1, levels, strict: true);

        if (!broken)
        {
            Assert.Equal(TagsOf(levels).Select(t => "H" + t), HeadingTypes(Save(strict)));
            return;
        }

        var ex = Assert.Throws<InvalidOperationException>(() => Save(strict));
        Assert.Contains("StrictDiagnostics refused the save", ex.Message);
        Assert.Contains(nameof(LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa), ex.Message);
        Assert.Contains(Clause, ex.Message);
        Assert.Equal(
            BreakingIndexes(levels),
            strict.Diagnostics.Where(d => d.Severity == LayoutDiagnosticSeverity.Error).Select(d => d.ElementIndex!.Value));

        // The refusal came before any layout, so the document still saves once the switch is off.
        strict.StrictDiagnostics = false;
        Assert.Equal(TagsOf(levels).Select(t => "H" + t), HeadingTypes(Save(strict)));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.None)]
    public void WithoutAPdfUa1Claim_nothingIsReported(PdfConformance claim)
    {
        var doc = WithLevels(claim, [2, 0, 4], strict: true);

        var bytes = Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
        // Only a tagged document writes the Hn types: PDF/A-2a does, 2b, 2u and no claim do not.
        Assert.Equal(claim == PdfConformance.PdfA2a ? ["H3", "H1", "H5"] : [], HeadingTypes(bytes));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, true)]
    [InlineData(PdfConformance.PdfUA1, true)]
    [InlineData(PdfConformance.PdfA2u, false)]
    [InlineData(PdfConformance.None, false)]
    public void ANegativeLevel_isReportedUnderPdfA2aAndPdfUa1(PdfConformance claim, bool reported)
    {
        var doc = WithLevels(claim, [0, 1, 2, 3, 4, -1], strict: true);

        // A warning does not stop the save: the headings are in the file.
        var bytes = Save(doc);
        Assert.Equal(reported ? ["H1", "H2", "H3", "H4", "H5", "H6"] : [], HeadingTypes(bytes));

        if (!reported)
        {
            Assert.Empty(doc.Diagnostics);
            return;
        }

        var item = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NegativeHeadingLevel, item.Code);
        Assert.Equal(LayoutDiagnosticSeverity.Warning, item.Severity);
        Assert.Equal(5, item.ElementIndex);
        Assert.Null(item.Clause);
        Assert.Contains("(level -1) is tagged H6", item.Message);
        Assert.Contains("Give it a level of 0 or more.", item.Message);
    }

    // Under PDF/UA-1 one level past the sixth that would skip makes every level past the sixth H6,
    // as 2.3 wrote it, so headings of one level get one tag. PDF/A-2a writes the level.
    [Theory]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 5, 7 }, "H1 H2 H3 H4 H5 H6 H6")]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 6 }, "H1 H2 H3 H4 H5 H6")]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 5, 7, 6 }, "H1 H2 H3 H4 H5 H6 H6 H6")]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 6, 6 }, "H1 H2 H3 H4 H5 H6 H6")]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 9 }, "H1 H2 H3 H4 H5 H6 H6 H6 H6")]
    [InlineData(PdfConformance.PdfUA1, new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, "H1 H2 H3 H4 H5 H6 H7 H8")]
    [InlineData(PdfConformance.PdfA2a, new[] { 0, 1, 2, 3, 4, 5, 7 }, "H1 H2 H3 H4 H5 H6 H8")]
    [InlineData(PdfConformance.PdfA2a, new[] { 0, 1, 2, 3, 4, 6 }, "H1 H2 H3 H4 H5 H7")]
    public void ALevelPastTheSixthThatWouldSkip_isH6UnderPdfUa1(PdfConformance claim, int[] levels, string tags)
    {
        var doc = WithLevels(claim, levels, strict: true);

        Assert.Equal(tags.Split(' '), HeadingTypes(Save(doc)));
        Assert.Empty(doc.Diagnostics);
    }

    // H(n+1) for the largest level there is, in a tagged document without a claim.
    [Fact]
    public void TheLargestLevel_isWrittenWithItsNumber()
    {
        var doc = WithLevels(PdfConformance.None, [int.MaxValue]);
        doc.Tagged = true;

        Assert.Equal(["H2147483648"], HeadingTypes(Save(doc)));
    }

    // The heading's element is made where its links are written, and its pieces share it.
    [Theory]
    [InlineData(null)]
    [InlineData("https://example.com/a")]
    public void AHeadingPastTheSixth_thatAPageEndSplits_isOneH7(string? link)
    {
        var doc = WithLevels(PdfConformance.PdfUA1, [0, 1, 2, 3, 4, 5]);
        var style = new TextStyle
        {
            FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes),
            FontSize = 12,
            LinkUri = link,
        };
        doc.Add(new Heading(string.Join(' ', Enumerable.Repeat("word", 3000)), style) { Level = 6 });

        var bytes = Save(doc);

        Assert.True(PlacementLoopSupport.PageCount(bytes) > 1);
        Assert.Equal(["H1", "H2", "H3", "H4", "H5", "H6", "H7"], HeadingTypes(bytes));
    }

    [Fact]
    public void TheMessage_quotesAtMostFortyCharactersOfTheHeadingText()
    {
        var (doc, style) = Headings(PdfConformance.PdfUA1);
        var text = new string('a', 40) + "TAIL";
        doc.Add(new Heading(text, style) { Level = 2 });

        Save(doc);

        var item = Assert.Single(doc.Diagnostics);
        Assert.Contains("\"" + new string('a', 40) + "...\"", item.Message);
        Assert.DoesNotContain("TAIL", item.Message);
    }

    // A cut that lands between the two halves of a surrogate pair steps back, so the message holds no lone surrogate.
    [Fact]
    public void TheQuote_neverEndsInALoneSurrogate()
    {
        var (doc, style) = Headings(PdfConformance.PdfUA1);
        doc.Add(new Heading(new string('a', 39) + "\U0001F600 tail", style) { Level = 2 });

        Save(doc);

        var item = Assert.Single(doc.Diagnostics);
        Assert.Contains("\"" + new string('a', 39) + "...\"", item.Message);
        Assert.DoesNotContain(item.Message, char.IsSurrogate);
    }

    // No element but a Heading added to the document writes an Hn, so these hold none: a list, a table,
    // a note block, an anchored block and a running band, between two headings that are in order.
    // A table of contents is refused under PDF/UA-1 before any report (GeneratedContents.Prepare), so none can
    // hold a heading there. Had any of them written an H3 the file would hold it.
    [Fact]
    public void ElementsThatCannotHoldAHeading_writeNoHn_andReportNothing()
    {
        var (doc, style) = Headings(PdfConformance.PdfUA1);
        doc.Header = new RunningBand("band", style);
        doc.Add(new Heading("first", style) { Level = 0, Anchor = "first" });
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [new ListItem("item", style)]) { DefaultStyle = style });
        var table = new TableElement { DefaultCellStyle = style }.SetColumnWidths(100, 100);
        table.AddHeaderRow().AddCell("h1").AddCell("h2");
        table.AddRow().AddCell("a").AddCell("b");
        doc.Add(table);
        doc.Add(new NoteBlock().Add("note", style));
        doc.Add(new AnchoredBlock(100).Add(new Paragraph("anchored", style)));
        doc.Add(new Heading("second", style) { Level = 1 });

        var bytes = Save(doc);

        Assert.Equal(["H1", "H2"], HeadingTypes(bytes));
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
    }

    // The walk of HeadingNumbering refuses the same two defects before any layout (that refusal
    // predates the report and stays), so with numbering set a broken sequence throws and the channel holds no report; an
    // unbroken one saves with none.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithHeadingNumbering_theExistingRefusalStaysAndNothingIsReportedTwice(bool strict)
    {
        var doc = WithLevels(PdfConformance.PdfUA1, [2, 0], strict);
        doc.HeadingNumbering = new HeadingNumbering();

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Contains("7.4.2", ex.Message);
        Assert.DoesNotContain("StrictDiagnostics", ex.Message);
        Assert.Empty(doc.Diagnostics);

        var fine = WithLevels(PdfConformance.PdfUA1, [0, 1, 1], strict);
        fine.HeadingNumbering = new HeadingNumbering();
        Save(fine);
        Assert.DoesNotContain(fine.Diagnostics, d => d.Code == LayoutDiagnosticCode.HeadingLevelNotAllowedByPdfUa);
    }
}
