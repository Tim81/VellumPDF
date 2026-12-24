// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The <c>/BBox</c> of the Figures of an image and a pie chart, and of a Table (#587; ISO 32000-1, 14.8.5.4.3, Table 344), read
/// from the structure tree of the written file on every save path.
/// </summary>
public sealed class FigureBoundingBoxSaveTests
{
    // The content box runs from x 40 to 260 and its top is at y 360. The image is 60 square and on the left;
    // the pie is 100 across, centred by default, with margins of 6.
    private static readonly string[] Expected = ["40 300 100 360", "99.98635 193.98635 200.01365 294.01365"];

    private static LayoutDocument Figures(PdfConformance claim)
    {
        var doc = new LayoutDocument
        {
            PageSize = new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(40),
            Conformance = claim,
            Tagged = true,
            Language = "en-US",
        };
        doc.Info.Title = "Figures";
        doc.Add(new LayoutImage(BmpImageLoader.Load(TinyBmp())) { Width = 60, AltText = "A square" });
        doc.Add(new PieChart
        {
            Slices = [new PieSlice(1, new ColorRgb(1, 0, 0)), new PieSlice(2, new ColorRgb(0, 0, 1))],
            Diameter = 100,
        });
        return doc;
    }

    private static LayoutDocument ATable(PdfConformance claim)
    {
        var doc = new LayoutDocument
        {
            PageSize = new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(40),
            Conformance = claim,
            Tagged = true,
            Language = "en-US",
        };
        doc.Info.Title = "A table";
        var table = new TableElement
        {
            DefaultCellStyle = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 },
        };
        table.SetColumnWidths(50, 60);
        table.AddRow().AddCell("a").AddCell("b");
        table.AddRow().AddCell("c").AddCell("d");
        doc.Add(table);
        return doc;
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task TheTableBoxIsInTheFileOnEverySavePath(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(ATable, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null) return;
            var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            Assert.Equal(["40 320 150 360"],
                Boxes(outcome.Bytes, encrypted ? SaveMatrix.OwnerPassword : null, "Table"));
        });

    private static string[] Boxes(byte[] bytes, string? password = null, string type = "Figure")
    {
        using var pdf = new Pdf(bytes, password);
        var structure = ReadStructure(pdf);
        return [.. structure.OfType(type).Select(figure =>
        {
            var attributes = pdf.Dict(figure.Dict.Get(N("A")));
            Assert.Equal("Layout", Assert.IsType<PdfName>(attributes.Get(N("O"))).Value);
            return string.Join(' ', pdf.Array(attributes.Get(N("BBox"))).Items()
                .Select(n => Number(n).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        })];
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task TheBoxesAreInTheFileOnEverySavePath(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(Figures, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null) return;
            var encrypted = (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0;
            Assert.Equal(Expected, Boxes(outcome.Bytes, encrypted ? SaveMatrix.OwnerPassword : null));
        });

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void AFileWithTheBoxesPassesVeraPdfAndQpdf(PdfConformance claim, string flavour)
    {
        using var doc = Figures(claim);
        using var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();
        Assert.Equal(Expected, Boxes(bytes));

        var path = Path.Combine(Path.GetTempPath(), "vellum-bbox-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            if (!ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut))
                OracleGate.Unavailable("qpdf");
            Assert.False(timedOut);
            Assert.True(exit == 0, stdout + stderr);
            if (!ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out _, out var report, out var errors, out timedOut, timeoutMs: 120_000))
                OracleGate.Unavailable("verapdf");
            Assert.False(timedOut);
            Assert.True(report.Contains("isCompliant=\"true\"", StringComparison.Ordinal), report + errors);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
