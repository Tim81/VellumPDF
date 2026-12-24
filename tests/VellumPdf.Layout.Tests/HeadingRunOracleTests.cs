// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.CaptionSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for numbered appendices (#1055): veraPDF checks the PDF/A-2a, PDF/A-2u and
/// PDF/UA-1 claims and qpdf the syntax. pdftotext first shows that the file holds the appendix
/// numbers, so a verdict is never about a file that leaves them out.
/// </summary>
public sealed class HeadingRunOracleTests : IDisposable
{
    private readonly string _dir;

    public HeadingRunOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumheadingrun_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    // A chapter in Dutch, so that the document's "Chapter " is declared, and two appendices with a
    // subsection, a caption counted per chapter and references. PDF/UA-1 refuses a contents table.
    private static Document Build(PdfConformance claim)
    {
        var doc = Doc();
        doc.Conformance = claim;
        doc.HeadingNumbering = new HeadingNumbering { Prefix = "Chapter " };
        doc.CaptionNumbering = new CaptionNumbering
        {
            Tables = new CaptionCounter { Label = "Table", Suffix = ":", ChapterLevel = 0 },
        };
        var appendices = new HeadingNumbering
        {
            Formats = [NumberingFormat.UpperAlpha, NumberingFormat.Decimal],
            Prefix = "Appendix\u00A0",
        };
        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(PreformattedSupport.DejaVuPath), FontSize = 10 };
        if (claim != PdfConformance.PdfUA1) doc.Add(new TableOfContents { EntryStyle = body });
        doc.Add(new Heading("Inleiding", body) { Language = "nl-NL" });
        doc.Add(new Heading("Commands", body) { Numbering = appendices, Anchor = "c" });
        doc.Add(new Heading("Status", body) { Level = 1, Anchor = "s" });
        var table = new TableElement { DefaultCellStyle = body, Caption = new Caption("Codes", body) };
        table.SetColumnWidths(200);
        table.AddRow().AddCell("x");
        doc.Add(table);
        doc.Add(new Heading("Glossary", body) { Numbering = appendices });
        doc.Add(new Paragraph(
        [
            new TextRun("See appendix ", body), TextRun.HeadingReference("c", body),
            new TextRun(" and ", body), TextRun.HeadingReference("s", body, includeTitle: true),
        ]));
        return doc;
    }

    // Appendices in Dutch, and captions with a word of their own (#1056).
    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void DutchAppendices_withCaptionsOfTheirOwnWord_passVeraPdf(PdfConformance claim, string flavour)
    {
        var path = Path.Combine(_dir, "nl-" + flavour + ".pdf");
        using (var doc = Doc())
        {
            doc.Conformance = claim;
            doc.HeadingNumbering = new HeadingNumbering();
            doc.CaptionNumbering = new CaptionNumbering
            {
                Tables = new CaptionCounter { Label = "Table", Suffix = ".", ChapterLevel = 0 },
            };
            var appendices = new HeadingNumbering { Formats = [NumberingFormat.UpperAlpha], Prefix = "Bijlage\u00A0" };
            var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(PreformattedSupport.DejaVuPath), FontSize = 10 };
            doc.Add(new Heading("Introduction", body));
            doc.Add(new Heading("Opdrachten", body) { Numbering = appendices, Language = "nl-NL", Anchor = "c" });
            var table = new TableElement
            {
                DefaultCellStyle = body,
                Caption = new Caption("Codes", body) { Label = "Tabel", Language = "nl-NL" },
                Anchor = "t",
            };
            table.SetColumnWidths(200);
            table.AddRow().AddCell("x");
            doc.Add(table);
            doc.Add(new Paragraph(
            [
                new TextRun("See ", body), TextRun.CaptionReference("t", body),
                new TextRun(" in ", body), TextRun.HeadingReference("c", body, includeTitle: true),
            ]));
            File.WriteAllBytes(path, PreformattedSupport.Save(doc));
        }

        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        var flat = Regex.Replace(text, @"\s+", " ");
        foreach (var expected in new[] { "Bijlage A Opdrachten", "Tabel A.1. Codes", "See Tabel A.1 in A Opdrachten" })
            Assert.Contains(expected, flat, StringComparison.Ordinal);
        Assert.Contains("/Lang (nl-NL)", Encoding.Latin1.GetString(File.ReadAllBytes(path)), StringComparison.Ordinal);

        AssertVeraPdf(path, flavour);
    }

    private static void AssertVeraPdf(string path, string flavour)
    {
        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);
        Assert.False(timedOut, "veraPDF timed out");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");
        Assert.Empty(FontReportSupport.FailedRules(report));
        Assert.True(
            report.Contains("isCompliant=\"true\"", StringComparison.Ordinal),
            $"veraPDF reported the document non-compliant (exit {exit}).\n{report}");
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void Appendices_passVeraPdfAndQpdf(PdfConformance claim, string flavour)
    {
        var path = Path.Combine(_dir, flavour + ".pdf");
        using (var doc = Build(claim))
            File.WriteAllBytes(path, PreformattedSupport.Save(doc));

        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        var flat = Regex.Replace(text, @"\s+", " ");
        foreach (var expected in new[]
        {
            "Chapter 1 Inleiding", "Appendix A Commands", "A.1 Status", "Table A.1: Codes", "Appendix B Glossary",
            "See appendix A and A.1 Status",
        })
            Assert.Contains(expected, flat, StringComparison.Ordinal);
        Assert.Contains("/Lang (en-US)", PdfTestUtil.DecompressAllFlatStreams(File.ReadAllBytes(path)), StringComparison.Ordinal);

        AssertVeraPdf(path, flavour);

        ExternalTool.TryRun("qpdf", ["--check", path], out exit, out var stdout, out stderr, out timedOut);
        Assert.False(timedOut, "qpdf --check timed out, or its output could not be fully captured.");
        Assert.True(
            stdout.Contains("No syntax or stream encoding errors found", StringComparison.Ordinal),
            $"qpdf --check did not report a clean verdict (exit {exit}).\nstdout: {stdout}\nstderr: {stderr}");
    }
}
