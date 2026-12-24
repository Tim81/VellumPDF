// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Graphics;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Every canvas numbers its graphics states and shadings from 1, so two canvases of one page use the same names.
/// The names in the content the page keeps stand for the values of the canvas that wrote it (#966).
/// </summary>
public sealed class CanvasStateNameTests
{
    private static PdfCanvas WithAlpha(PdfPage page, double alpha)
    {
        var canvas = new PdfCanvas(page);
        canvas.SetFillAlpha(alpha);
        return canvas;
    }

    // The size is the end of the axis of an axial gradient, and the outer radius of a radial one.
    private static PdfCanvas WithGradient(PdfPage page, bool radial, double size)
    {
        var canvas = new PdfCanvas(page);
        if (radial)
            canvas.PaintRadialGradient(0, 0, 0, 0, 0, size, KernelColor.Black, KernelColor.White);
        else
            canvas.PaintAxialGradient(0, 0, size, 0, KernelColor.Black, KernelColor.White);
        return canvas;
    }

    private static Scan.PDict Resource(PdfDocument doc, string category, string name)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        var parsed = Scan.Parse(ms.ToArray());
        var page = parsed.Objects.Select(o => o.Value).OfType<Scan.PDict>()
            .Single(d => d["Type"] is Scan.PName { Raw: "Page" });
        var resources = (Scan.PDict)parsed.Resolve(page["Resources"])!;
        var entries = (Scan.PDict)parsed.Resolve(resources[category])!;
        return (Scan.PDict)parsed.Resolve(entries[name])!;
    }

    private static string FillAlpha(PdfDocument doc, string name) => ((Scan.PNum)Resource(doc, "ExtGState", name)["ca"]!).Raw;

    private static string GradientSize(PdfDocument doc, bool radial, string name) =>
        ((Scan.PNum)((List<object?>)Resource(doc, "Shading", name)["Coords"]!)[radial ? 5 : 2]!).Raw;

    [Fact]
    public void Finish_FirstCanvasFinishedLast_KeepsItsOwnState()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var first = WithAlpha(page, 0.5);
        var second = WithAlpha(page, 0.2);

        second.Finish();
        first.Finish();

        Assert.Equal("0.5", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void Finish_SecondCanvasDrawnAfterwardsAndNeverFinished_LeavesTheFirstOnesState()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        WithAlpha(page, 0.5).Finish();

        WithAlpha(page, 0.2);

        Assert.Equal("0.5", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void Finish_SecondCanvasDrawnBeforeTheFirstIsFinished_LeavesTheFirstOnesState()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var first = WithAlpha(page, 0.5);
        WithAlpha(page, 0.2);

        first.Finish();

        Assert.Equal("0.5", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void Finish_SecondCanvasFinished_TakesTheName()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        WithAlpha(page, 0.5).Finish();

        WithAlpha(page, 0.2).Finish();

        Assert.Equal("0.2", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void Finish_CalledAgainAfterAnotherCanvas_RestoresTheState()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var first = WithAlpha(page, 0.5);
        first.Finish();
        WithAlpha(page, 0.2).Finish();

        first.Finish();

        Assert.Equal("0.5", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void SetFillAlpha_OnTheFinishedCanvas_IsStillRegistered()
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var canvas = WithAlpha(page, 0.5);
        canvas.Finish();

        canvas.SetFillAlpha(0.2);

        Assert.Equal("0.2", FillAlpha(doc, "GS2"));
    }

    // The first number a PDF/A-2 save refuses (ISO 19005-2, 6.1.13).
    private const double Over = 3.40300000000001e38;

    [Fact]
    public void Save_PdfAClaim_AnOverLimitValueOfAnUnfinishedSecondCanvasDoesNotReplaceTheKeptOne()
    {
        using var doc = new PdfDocument { Conformance = PdfConformance.PdfA2b };
        var page = doc.AddPage();
        WithAlpha(page, 0.5).Finish();
        WithAlpha(page, Over);

        Assert.Equal("0.5", FillAlpha(doc, "GS1"));
    }

    [Fact]
    public void Save_PdfAClaim_AnOverLimitValueOfTheKeptContentIsNotHiddenByAnotherCanvas()
    {
        using var doc = new PdfDocument { Conformance = PdfConformance.PdfA2b };
        var page = doc.AddPage();
        var first = WithAlpha(page, Over);
        var second = WithAlpha(page, 0.5);
        second.Finish();
        first.Finish();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(Stream.Null));

        Assert.Contains("Page 1 has an opacity of", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaintGradient_SecondCanvasNeverFinished_LeavesTheFirstOnesShading(bool radial)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        WithGradient(page, radial, 100).Finish();

        WithGradient(page, radial, 200);

        Assert.Equal("100", GradientSize(doc, radial, "Sh1"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaintGradient_FirstCanvasFinishedLast_KeepsItsOwnShading(bool radial)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var first = WithGradient(page, radial, 100);
        var second = WithGradient(page, radial, 200);

        second.Finish();
        first.Finish();

        Assert.Equal("100", GradientSize(doc, radial, "Sh1"));
    }
}
