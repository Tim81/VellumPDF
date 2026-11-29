// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for a list nested four levels deep (#483): veraPDF checks the PDF/A-2u and
/// PDF/UA-1 claims, qpdf the syntax, and pdftotext what a reader extracts. Each test first asserts
/// that the saved file holds a list item for every level, so a verdict is never about a file that
/// dodges the feature. Files go in a directory made under the temp path, because veraPDF can run as
/// another user.
/// </summary>
public sealed class ListNestingOracleTests : IDisposable
{
    private readonly string _dir;

    public ListNestingOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumnest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    private static readonly string DejaVu = Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf");

    // Four levels, an unordered list so the markers are the white bullet and the black small square,
    // in an embedded font that holds both.
    private static Document Build(PdfConformance claim, ListStyle style)
    {
        var doc = new Document
        {
            Conformance = claim,
            DrawNestedListLevels = true,
            Language = "en-US",
            Tagged = true,
            PageSize = new PdfRectangle(0, 0, 400, 300),
            Margins = new EdgeInsets(20),
        };
        doc.Info.Title = "Nested list";
        if (claim is PdfConformance.PdfA2u)
            doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");

        var font = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVu), FontSize = 10 };
        var deepest = new ListItem("Level four");
        var third = new ListItem("Level three").AddChild(deepest).AddChild("Level four, second");
        var second = new ListItem("Level two").AddChild(third);
        var first = new ListItem("Level one").AddChild(second).AddChild("Level two, second");
        doc.Add(new ListElement(style, [first, new ListItem("Level one, second")]) { DefaultStyle = font });
        return doc;
    }

    private string Write(Document doc, string name)
    {
        var path = Path.Combine(_dir, name);
        using var ms = new MemoryStream();
        doc.Save(ms);
        File.WriteAllBytes(path, ms.ToArray());
        return path;
    }

    // One list item for each of the seven entries, under the one list.
    private static void AssertTheFileHoldsEveryLevel(string path)
    {
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.Single(Regex.Matches(text, @"/S /L(?![A-Za-z])"));
        Assert.Equal(7, Regex.Matches(text, @"/S /LI(?![A-Za-z])").Count);
        Assert.Equal(7, Regex.Matches(text, @"/S /LBody(?![A-Za-z])").Count);
    }

    private static void AssertVeraPdfPasses(string path, string flavour)
    {
        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);

        Assert.False(timedOut, "veraPDF timed out");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");

        var failed = Regex.Matches(report, @"<ruleSummary\b[^>]*\bstatus=""failed""[^>]*>")
            .Select(m => Regex.Match(m.Value, @"clause=""([^""]*)""").Groups[1].Value + "#" + Regex.Match(m.Value, @"testNumber=""([^""]*)""").Groups[1].Value)
            .ToArray();
        Assert.Empty(failed);
        Assert.True(
            report.Contains("isCompliant=\"true\"", StringComparison.Ordinal),
            $"veraPDF reported the document non-compliant (exit {exit}).\n{report}");
    }

    private static void AssertQpdfClean(string path)
    {
        ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut);
        Assert.False(timedOut, "qpdf --check timed out, or its output could not be fully captured.");
        Assert.True(
            stdout.Contains("No syntax or stream encoding errors found", StringComparison.Ordinal),
            $"qpdf --check did not report a clean verdict (exit {exit}).\nstdout: {stdout}\nstderr: {stderr}");
    }

    [Theory]
    [InlineData(ListStyle.Unordered)]
    [InlineData(ListStyle.OrderedDecimal)]
    public void PdfA2u_withAListFourLevelsDeep_passesVeraPdf_andQpdf(ListStyle style)
    {
        using var doc = Build(PdfConformance.PdfA2u, style);
        var path = Write(doc, "a2u.pdf");

        AssertTheFileHoldsEveryLevel(path);
        AssertVeraPdfPasses(path, "2u");
        AssertQpdfClean(path);
    }

    [Theory]
    [InlineData(ListStyle.Unordered)]
    [InlineData(ListStyle.OrderedDecimal)]
    public void PdfUA1_withAListFourLevelsDeep_passesVeraPdf_andQpdf(ListStyle style)
    {
        using var doc = Build(PdfConformance.PdfUA1, style);
        var path = Write(doc, "ua1.pdf");

        AssertTheFileHoldsEveryLevel(path);
        AssertVeraPdfPasses(path, "ua1");
        AssertQpdfClean(path);
    }

    [Fact]
    public void Pdftotext_readsEveryLevelInOrder_withTheMarkerOfItsLevel()
    {
        using var doc = Build(PdfConformance.PdfA2u, ListStyle.Unordered);
        var path = Write(doc, "text.pdf");

        AssertTheFileHoldsEveryLevel(path);
        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", "-layout", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);

        // The bullet, the white bullet and the black small square stand at levels 1, 2 and 3, and
        // the bullet again at level 4. The order is the order of the document.
        var lines = text.Split('\n').Select(l => Regex.Replace(l, @"\s+", " ").Trim()).Where(l => l.Length > 0).ToArray();
        string[] expected =
        [
            "\u2022 Level one",
            "\u25E6 Level two",
            "\u25AA Level three",
            "\u2022 Level four",
            "\u2022 Level four, second",
            "\u25E6 Level two, second",
            "\u2022 Level one, second",
        ];
        Assert.Equal(expected, lines);
    }
}
