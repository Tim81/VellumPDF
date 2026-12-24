// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport;

namespace VellumPdf.Barcodes.Tests;

/// <summary>
/// The <c>/BBox</c> of the Figure a barcode writes (#587; ISO 32000-1, 14.8.5.4.3, Table 344). The page is 300 by
/// 400 with margins of 40, so the content box runs from x 40 to 260 and its top is at y 360.
/// </summary>
public sealed class BarcodeBoundingBoxTests
{
    private static VellumPdf.Layout.Document Doc(bool tagged = true, PdfConformance claim = PdfConformance.None)
    {
        var doc = new VellumPdf.Layout.Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(40),
            Timestamp = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
        };
        doc.Conformance = claim;
        doc.Tagged = tagged;
        doc.Language = "en-US";
        if (claim != PdfConformance.None) doc.Info.Title = "Barcodes"; // the claims need a title; the pin has none
        return doc;
    }

    private static byte[] Save(VellumPdf.Layout.Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static string[] Boxes(byte[] pdf) =>
    [
        .. Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => d.Contains("/Type /StructElem", StringComparison.Ordinal)
                && Regex.IsMatch(d, @"/S /Figure\b"))
            .Select(d =>
            {
                if (!Regex.IsMatch(d, @"/A\b")) return "none";
                var box = Regex.Match(d, @"/A <<\s*/O /Layout\s*/BBox \[([^\]]*)\]\s*>>");
                return box.Success ? box.Groups[1].Value : "other";
            }),
    ];

    private static QrCode Qr(HorizontalAlignment align = HorizontalAlignment.Left, EdgeInsets? margins = null) =>
        new("A")
        {
            Version = 1,
            ErrorCorrection = QrErrorCorrection.L,
            ModuleSize = 2,
            Alignment = align,
            Margins = margins ?? EdgeInsets.Zero,
        };

    [Theory]
    [InlineData(HorizontalAlignment.Left, "40 302 98 360")]
    [InlineData(HorizontalAlignment.Center, "121 302 179 360")]
    [InlineData(HorizontalAlignment.Right, "202 302 260 360")]
    public void AMatrixSymbolCarriesItsFootprintQuietZoneIncluded(HorizontalAlignment align, string expected)
    {
        using var doc = Doc();
        doc.Add(Qr(align));
        Assert.Equal([expected], Boxes(Save(doc)));
    }

    [Fact]
    public void TheBoxLeavesOutTheMargins()
    {
        using var doc = Doc();
        doc.Add(Qr(margins: new EdgeInsets(6)));
        Assert.Equal(["46 296 104 354"], Boxes(Save(doc)));
    }

    // The baseline of the text is 0.2 of the size above the foot of the symbol, and Helvetica's bounding box
    // reaches 0.225 below a baseline, so the box starts 0.025 of 8 pt lower, at 311.
    // EAN-13 and UPC-A draw their first and last digits outside the bars. With the quiet zone the digits are
    // inside the footprint; without it they are not, and the box grows to them. A digit of Helvetica at the
    // automatic 8 pt is 4.448 pt wide, one module (1 pt) left or right of the bars.
    [Theory]
    [InlineData("4006381333931", EanSymbology.Ean13, true, "40 311 153 360")]
    [InlineData("4006381333931", EanSymbology.Ean13, false, "34.552 311 135 360")]
    [InlineData("036000291452", EanSymbology.UpcA, false, "34.552 311 139.448 360")]
    public void ALinearSymbolCarriesItsFootprintAndItsPrintedText(
        string digits, EanSymbology symbology, bool quiet, string expected)
    {
        using var doc = Doc();
        doc.Add(new EanBarcode(symbology, digits) { IncludeQuietZone = quiet, ModuleSize = 1 });
        Assert.Equal([expected], Boxes(Save(doc)));
    }

    // The descenders of g, j, p, q and y reach below the foot of the symbol (ISO 32000-1, Table 344: the box
    // encloses the visible content). Text size 20: the foot is at 360 - 40 - 22 = 298, the baseline at 302 and
    // the font's bounding box ends 4.5 below it.
    [Fact]
    public void DescendersOfThePrintedTextAreInTheBox()
    {
        using var doc = Doc();
        doc.Add(new Code128Barcode("gjpqy") { ModuleSize = 1, TextSize = 20 });
        var box = Assert.Single(Boxes(Save(doc))).Split(' ');
        Assert.Equal("297.5", box[1]);
    }

    [Fact]
    public void TextWiderThanTheSymbolIsInTheBox()
    {
        var itf = new Itf14Barcode("1540014128876") { ModuleSize = 0.5, TextSize = 30 };
        var size = itf.Measure();
        var half = Standard14Metrics.MeasureString(Standard14.Helvetica, itf.Digits, 30) / 2;
        Assert.True(half > size.Width / 2, "the text is wider than the symbol");
        var centre = 40 + (size.Width / 2);

        using var doc = Doc();
        doc.Add(itf);
        Assert.Equal(
            [string.Create(CultureInfo.InvariantCulture,
                $"{centre - half:0.#####} {360 - size.Height:0.#####} {centre + half:0.#####} 360")],
            Boxes(Save(doc)));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b, "2b")]
    [InlineData(PdfConformance.PdfA2u, "2u")]
    [InlineData(PdfConformance.PdfA2a, "2a")]
    [InlineData(PdfConformance.PdfUA1, "ua1")]
    public void AFileWithBarcodeBoxesPassesVeraPdfAndQpdfUnderEachClaim(PdfConformance claim, string flavour)
    {
        using var doc = Doc(claim: claim);
        doc.Add(Qr());
        doc.Add(new EanBarcode(EanSymbology.Ean13, "4006381333931") { ShowText = false, ModuleSize = 1 });
        var pdf = Save(doc);
        Assert.Equal(["40 302 98 360", "40 262 153 302"], Boxes(pdf));

        var path = Path.Combine(Path.GetTempPath(), "vellum-bbox-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, pdf);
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

    [Fact]
    public void ADecorativeBarcodeIsAnArtifactWithNoElement()
    {
        using var doc = Doc();
        doc.Add(new QrCode("A") { Decorative = true });
        Assert.Empty(Boxes(Save(doc)));
    }

    private sealed class Wrapper(IRenderer inner, Action<PdfCanvas> before, Action<PdfCanvas> after) : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => inner.Layout(ctx);

        public void Draw(DrawContext ctx)
        {
            before(ctx.Canvas);
            inner.Draw(ctx);
            after(ctx.Canvas);
        }
    }

    [Fact]
    public void ABarcodeDrawnInsideACallersTransformHasNoBoxAndTheNextOneHasOne()
    {
        using var doc = Doc();
        doc.Add(new Wrapper(
            new BarcodeRenderer(Qr()), c => c.SaveState().Concat(1, 0, 0, 1, 10, 0), c => c.RestoreState()));
        doc.Add(Qr());
        Assert.Equal(["none", "40 244 98 302"], Boxes(Save(doc)));
    }

    // Recorded on main (7bd6177e), before the box was written.
    // #844: re-recorded; the language is a plain literal string.
    [Fact]
    public void AnUntaggedDocumentWithABarcodeKeepsItsBytes()
    {
        using var doc = Doc(tagged: false);
        doc.Add(Qr());
        doc.Add(new EanBarcode(EanSymbology.Ean13, "4006381333931"));
        Assert.Equal("702BF5660D692D507103408901C4A783278F28015EB8093C395B9DF6D280FF68", Convert.ToHexString(SHA256.HashData(Save(doc))));
    }
}
