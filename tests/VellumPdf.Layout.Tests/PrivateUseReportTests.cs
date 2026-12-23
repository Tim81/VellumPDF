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
/// Private-use text drawn with no <see cref="TextRun.ActualText"/> under PDF/A-2a is reported as an
/// error and written all the same (#602; ISO 19005-2, 6.2.11.7.3).
/// </summary>
public sealed class PrivateUseReportTests
{
    private const string Text = "A\uF000B";

    public static TheoryData<string> Places =>
        ["paragraph", "heading", "list item", "cell of a string", "cell of runs", "header", "zone", "note block"];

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
                var list = new ListElement();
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
            "such a character, so the file does not comply. An index term, a list marker and a running band given " +
            "as a string hold no run: remove the character there, or give the band a zone of runs. Elsewhere, put " +
            "it in a TextRun with ActualText set, remove it, or claim PdfA2u or None. Version 3.0 will refuse this save.",
            report.Message);
    }

    [Theory]
    [MemberData(nameof(Places))]
    public void StrictDiagnostics_refusesTheSave(string place)
    {
        using var doc = Build(PdfConformance.PdfA2a, place, strict: true);

        Assert.Throws<InvalidOperationException>(() => Save(doc));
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
        Assert.All(reports, r => Assert.True(r.Message.Length < 500, r.Message));
    }
}
