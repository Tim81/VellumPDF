// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Private-use text drawn with no <see cref="TextRun.ActualText"/> under PDF/A-2a is reported as an
/// error and written all the same (#602; ISO 19005-2, 6.2.11.7.3).
/// </summary>
public sealed class PrivateUseReportTests
{
    private const string Text = "A\uF000B";

    public static TheoryData<string> Places =>
        ["paragraph", "heading", "list item", "cell of a string", "cell of runs", "cell run before a space",
            "linked cell of a string", "linked cell of runs", "header", "zone", "note block"];

    private static Document Build(PdfConformance claim, string place, bool replaced = false, bool strict = false)
    {
        var doc = NewDocument(claim);
        doc.Info.Title = "Private use";
        doc.Language = "en-US";
        doc.StrictDiagnostics = strict;
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        var run = replaced ? new TextRun(Text, style) { ActualText = "Lilith" } : new TextRun(Text, style);
        switch (place)
        {
            case "paragraph":
                doc.Add(new Paragraph([run]));
                break;
            case "heading":
                doc.Add(new Heading([run]) { Level = 0 });
                break;
            case "list item":
                var list = new ListElement { DefaultStyle = style };
                list.Add(new ListItem([run]));
                doc.Add(list);
                break;
            case "cell of a string":
                var strings = new TableElement();
                strings.AddRow().AddCell(new Cell(Text) { Style = style });
                doc.Add(strings);
                break;
            case "cell of runs":
                var runs = new TableElement();
                runs.AddRow().AddCell(new Cell([run]));
                doc.Add(runs);
                break;
            case "linked cell of a string":
                var linkedStrings = new TableElement();
                linkedStrings.AddRow().AddCell(new Cell(Text) { Style = Linked(style) });
                doc.Add(linkedStrings);
                break;
            case "linked cell of runs":
                var linkedRuns = new TableElement();
                linkedRuns.AddRow().AddCell(new Cell([new TextRun(Text, Linked(style))]));
                doc.Add(linkedRuns);
                break;
            // Under PDF/A-2a this run's string takes the space that starts the next run. The report
            // quotes the text without it.
            case "cell run before a space":
                var spaced = new TableElement();
                var next = new TextRun(" x", new TextStyle { FontRef = style.FontRef, FontSize = 14 });
                spaced.AddRow().AddCell(new Cell([run, next]));
                doc.Add(spaced);
                break;
            case "header":
                doc.Header = new RunningBand(Text, style);
                doc.Add(new Paragraph("body", style));
                break;
            case "zone":
                doc.Header = new RunningBand(new BandZone([run]), BandZone.Empty, BandZone.Empty);
                doc.Add(new Paragraph("body", style));
                break;
            default:
                var note = new NoteBlock();
                note.Add(new Paragraph([run]));
                doc.Add(note);
                break;
        }

        return doc;
    }

    private static TextStyle Linked(TextStyle style) =>
        new() { FontRef = style.FontRef, FontSize = style.FontSize, LinkUri = "https://example.com/" };

    [Theory]
    [MemberData(nameof(Places))]
    public void APrivateUseCharacter_withoutActualText_isReportedUnderPdfA2a(string place)
    {
        using var doc = Build(PdfConformance.PdfA2a, place);

        Assert.NotEmpty(Save(doc));

        var report = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
        Assert.Equal(LayoutDiagnosticSeverity.Error, report.Severity);
        Assert.Equal("ISO 19005-2:2011, 6.2.11.7.3", report.Clause);
        Assert.Equal(
            "U+F000, a character of the Private Use Area, is drawn with no ActualText in the text \"A\uF000B\". " +
            "The document claims PDF/A-2a, and ISO 19005-2:2011, 6.2.11.7.3 asks for an ActualText entry for " +
            "such a character, so the file does not comply. Put it in a TextRun with ActualText set where the " +
            "element takes runs (a run cell for a string cell, a zone for a running band). A plain string that no " +
            "runs can replace, such as an index term, a bookmark title, a page label prefix or the text of a number " +
            "label, takes none: leave the character out. Or claim PdfA2u or None. Version 3.0 will refuse this save.",
            report.Message);
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void StrictDiagnostics_refusesTheSave(string place)
    {
        using var doc = Build(PdfConformance.PdfA2a, place, strict: true);

        var refused = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith(
            "StrictDiagnostics refused the save: PrivateUseWithoutActualText (ISO 19005-2:2011, 6.2.11.7.3)",
            refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfUA1)]
    public void NoOtherClaim_reportsIt(PdfConformance claim)
    {
        using var doc = Build(claim, "paragraph");

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
    }

    // Under PDF/UA-1 a cell's link is tagged and its text is drawn stretch by stretch, a path of its own.
    [Theory]
    [InlineData("linked cell of a string")]
    [InlineData("linked cell of runs")]
    public void ATaggedCellLink_reportsNothingOfItUnderPdfUA1(string place)
    {
        using var doc = Build(PdfConformance.PdfUA1, place);

        var bytes = Save(doc);

        Assert.Single(new TaggedLinkSupport(bytes).LinkElements());
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("heading")]
    [InlineData("list item")]
    [InlineData("cell of runs")]
    [InlineData("zone")]
    [InlineData("note block")]
    public void ARunWithActualText_isNotReported_andPassesVeraPdf(string place)
    {
        using var doc = Build(PdfConformance.PdfA2a, place, replaced: true, strict: true);

        var bytes = Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
        if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
            OracleGate.Unavailable("verapdf");
        Assert.Empty(FailedRules(VeraPdf("2a", bytes)));
    }

    // One item per element and character, however many strings of the element hold it.
    [Fact]
    public void TheReport_isOnePerElementAndCharacter_andCutsTheQuotedString()
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.Language = "en-US";
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        var text = "\uF000\uF001 " + new string('x', 60) + "\n\uF000";
        doc.Add(new Paragraph(text, style));
        doc.Add(new Paragraph("\uF000", style));

        Save(doc);

        var reports = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText).ToList();
        Assert.Equal(3, reports.Count);
        Assert.Contains(reports, r => r.ElementIndex == 0 && r.Count == 2);
        // The quoted string is cut after 40 code units.
        Assert.Contains(reports, r => r.ElementIndex == 0
            && r.Message.Contains("\"\uF000\uF001 " + new string('x', 37) + "...\"", StringComparison.Ordinal));
    }

    // DejaVu has no glyph for U+E000: it is glyph 0, which the clause does not reach.
    [Fact]
    public void ACharacterTheFontLacks_isReportedAsGlyphZeroOnly()
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.Language = "en-US";
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(new Paragraph("a\uE000b", style));

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NotdefGlyph);
    }

    // The elements that draw text another element or the library holds.
    [Theory]
    [InlineData("caption", LayoutElementKind.Table)]
    [InlineData("contents", LayoutElementKind.TableOfContents)]
    [InlineData("index", LayoutElementKind.Index)]
    [InlineData("reference label", LayoutElementKind.Paragraph)]
    public void TheDrawingElement_isTheOneNamed(string place, LayoutElementKind kind)
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.Language = "en-US";
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        switch (place)
        {
            case "caption":
                var table = new TableElement { Caption = new Caption([new TextRun(Text, style)]) };
                table.AddRow().AddCell(new Cell("cell") { Style = style });
                doc.Add(table);
                break;
            case "contents":
                doc.Add(new TableOfContents { EntryStyle = style });
                doc.Add(new Heading([new TextRun(Text, style)]) { Level = 0 });
                break;
            case "index":
                doc.Add(new Paragraph("target", style) { Anchor = "a" });
                doc.Add(new IndexElement { EntryStyle = style }.Add(Text, "a"));
                break;
            default:
                doc.HeadingNumbering = new HeadingNumbering();
                doc.Add(new Heading([new TextRun(Text, style)]) { Level = 0, Anchor = "a" });
                doc.Add(new Paragraph([TextRun.HeadingReference("a", style, includeTitle: true)]));
                break;
        }

        Save(doc);

        var report = Assert.Single(doc.Diagnostics,
            d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText && d.ElementKind == kind);
        Assert.Equal(1, report.PageNumber);
        Assert.NotNull(report.ElementIndex);
    }

    private static readonly string X39 = new('x', 39);

    // DejaVu with a cmap of its own: the ASCII characters and the ends of the private-use ranges,
    // and three characters beside them, each on a glyph.
    private static byte[] WithPrivateUseGlyphs(byte[] font)
    {
        int[] codes =
        [
            .. Enumerable.Range(0x20, 0x5F),
            0xE000, 0xF000, 0xF8FF, 0xF900, 0x1F600, 0xEFFFD, 0xF0000, 0xFFFFD, 0x100000, 0x10FFFD,
        ];
        var at = (font.Length + 3) & ~3;
        var subtable = 16 + 12 * codes.Length;
        var bytes = new byte[at + 12 + subtable];
        font.CopyTo(bytes, 0);
        void Put16(int to, int v) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(to), (ushort)v);
        void Put32(int to, int v) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(to), (uint)v);

        // One encoding record, platform 3 encoding 10, and a format 12 subtable.
        Put16(at + 2, 1);
        Put16(at + 4, 3);
        Put16(at + 6, 10);
        Put32(at + 8, 12);
        Put16(at + 12, 12);
        Put32(at + 16, subtable);
        Put32(at + 24, codes.Length);
        for (var i = 0; i < codes.Length; i++)
        {
            var group = at + 28 + i * 12;
            Put32(group, codes[i]);
            Put32(group + 4, codes[i]);
            Put32(group + 8, 4 + i);
        }

        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4)); i++)
        {
            var record = 12 + i * 16;
            if (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(record)) != 0x636D6170) continue;
            Put32(record + 8, at);
            Put32(record + 12, 12 + subtable);
        }

        return bytes;
    }

    private static List<LayoutDiagnostic> Reports(Func<TextStyle, Paragraph> paragraph)
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.Language = "en-US";
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(WithPrivateUseGlyphs(DejaVuBytes)), FontSize = 10 };
        doc.Add(paragraph(style));
        Save(doc);
        return [.. doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText)];
    }

    [Theory]
    [InlineData(0xE000)]
    [InlineData(0xF8FF)]
    [InlineData(0xF0000)]
    [InlineData(0xFFFFD)]
    [InlineData(0x100000)]
    [InlineData(0x10FFFD)]
    public void TheEndsOfThePrivateUseRanges_areReportedWithTheirPlace(int scalar)
    {
        var report = Assert.Single(Reports(s => new Paragraph("a" + char.ConvertFromUtf32(scalar) + "b", s)));

        Assert.StartsWith($"U+{scalar:X4}, a character of the Private Use Area", report.Message, StringComparison.Ordinal);
        Assert.Equal(LayoutElementKind.Paragraph, report.ElementKind);
        Assert.Equal(0, report.ElementIndex);
        Assert.Equal(1, report.PageNumber);
        Assert.Equal(1, report.Count);
    }

    [Theory]
    [InlineData(0xF900)]
    [InlineData(0x1F600)]
    [InlineData(0xEFFFD)]
    public void ACharacterBesideTheRanges_isNotReported(int scalar) =>
        Assert.Empty(Reports(s => new Paragraph("a" + char.ConvertFromUtf32(scalar) + "b", s)));

    public static TheoryData<string, string> Cuts => new()
    {
        { "\uF000" + X39, "\uF000" + X39 },
        { "\uF000" + X39 + "yz", "\uF000" + X39 + "..." },
        // A pair at 39 and 40 is left out whole.
        { X39 + "\U000F0000yz", X39 + "..." },
    };

    [Theory]
    [MemberData(nameof(Cuts))]
    public void TheQuotedString_isCutAfterFortyAndNeverInAPair(string text, string quoted)
    {
        var report = Assert.Single(Reports(s => new Paragraph(text, s)));

        Assert.Contains($" in the text \"{quoted}\". The document claims", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACharacterTwiceInOneString_countsOnce() =>
        Assert.Equal(1, Assert.Single(Reports(s => new Paragraph("\uF000 \uF000", s))).Count);

    [Fact]
    public void AJustifiedLine_isReported()
    {
        var text = "\uF000 " + string.Join(' ', Enumerable.Repeat("word", 40));
        Assert.Single(Reports(s => new Paragraph(text, s) { Alignment = HorizontalAlignment.Justify }));
    }

    [Fact]
    public void AStandard14Font_isReportedAsNotEmbeddedOnly()
    {
        using var doc = NewDocument(PdfConformance.PdfA2a);
        doc.Language = "en-US";
        doc.Add(new Paragraph("\uF000", new TextStyle { Font = Standard14.Helvetica, FontSize = 10 }));

        Save(doc);

        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.PrivateUseWithoutActualText);
    }
}
