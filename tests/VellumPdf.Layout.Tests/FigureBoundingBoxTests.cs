// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The <c>/BBox</c> of the Figure elements Layout writes (#587; ISO 32000-1, 14.8.5.4.3, Table 344). The page is
/// 300 by 400 with margins of 40, so the content box runs from x 40 to 260 and its top is at y 360.
/// </summary>
public sealed class FigureBoundingBoxTests
{
    private static readonly PdfConformance[] Claims =
    [
        PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1,
    ];

    public static TheoryData<PdfConformance> AllClaims => [.. Claims];

    private static Document Doc(PdfConformance claim = PdfConformance.None, bool tagged = true, PdfRectangle? page = null)
    {
        var doc = new Document
        {
            PageSize = page ?? new PdfRectangle(0, 0, 300, 400),
            Margins = new EdgeInsets(40),
            Timestamp = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
            DocumentId = new byte[16],
        };
        doc.Conformance = claim;
        doc.Tagged = tagged;
        doc.Language = "en-US";
        doc.Info.Title = "Figures";
        return doc;
    }

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static LayoutImage Image(
        double width = 60, HorizontalAlignment align = HorizontalAlignment.Left, EdgeInsets? margins = null,
        Caption? caption = null) =>
        new(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10)))
        {
            Width = width,
            Alignment = align,
            Margins = margins ?? EdgeInsets.Zero,
            Caption = caption,
            AltText = "A square",
        };

    private static PieChart Pie(
        ColorRgb? stroke = null, double strokeWidth = 4, HorizontalAlignment align = HorizontalAlignment.Left,
        bool decorative = false) => new()
        {
            Slices = [new PieSlice(1, new ColorRgb(1, 0, 0)), new PieSlice(2, new ColorRgb(0, 0, 1))],
            Diameter = 100,
            StrokeColor = stroke,
            StrokeWidth = strokeWidth,
            Alignment = align,
            Decorative = decorative,
        };

    private static List<string> Elements(byte[] pdf, string type)
    {
        var text = Encoding.Latin1.GetString(pdf);
        return [.. Regex.Matches(text, @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Where(d => d.Contains("/Type /StructElem", StringComparison.Ordinal)
                && Regex.IsMatch(d, @"/S /" + type + @"\b"))];
    }

    /// <summary>The four numbers of each element's Layout BBox as written, or "none" for an element with no /A.</summary>
    private static string[] Boxes(byte[] pdf, string type = "Figure") => [.. Elements(pdf, type).Select(Box)];

    private static string Box(string dict)
    {
        if (!Regex.IsMatch(dict, @"/A\b")) return "none";
        var m = Regex.Match(dict, @"/A <<\s*/O /Layout\s*/BBox \[([^\]]*)\]\s*>>");
        return m.Success ? m.Groups[1].Value : "other";
    }

    [Theory]
    [MemberData(nameof(AllClaims))]
    public void AnImageFigureAndAPieFigureCarryTheirBoxesUnderEveryClaim(PdfConformance claim)
    {
        using var doc = Figures(claim);
        Assert.Equal(["40 300 100 360", "46 194 146 294"], Boxes(Save(doc)));
    }

    private static Document Figures(PdfConformance claim)
    {
        var doc = Doc(claim);
        doc.Add(Image());
        doc.Add(Pie());
        return doc;
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, "40 300 100 360")]
    [InlineData(HorizontalAlignment.Center, "120 300 180 360")]
    [InlineData(HorizontalAlignment.Right, "200 300 260 360")]
    public void TheImageBoxFollowsTheAlignment(HorizontalAlignment align, string expected)
    {
        using var doc = Doc();
        doc.Add(Image(align: align));
        Assert.Equal([expected], Boxes(Save(doc)));
    }

    [Fact]
    public void TheImageBoxLeavesOutTheMargins()
    {
        using var doc = Doc();
        doc.Add(Image(margins: new EdgeInsets(6)));
        Assert.Equal(["46 294 106 354"], Boxes(Save(doc)));
    }

    [Fact]
    public void EachImageHasItsOwnBox()
    {
        using var doc = Doc();
        doc.Add(Image());
        doc.Add(Image(width: 80, align: HorizontalAlignment.Right));
        Assert.Equal(["40 300 100 360", "180 220 260 300"], Boxes(Save(doc)));
    }

    [Fact]
    public void TheBoxOfACaptionedImageHoldsTheImageOnlyAndTheDivAndCaptionHaveNone()
    {
        using var doc = Doc();
        doc.Add(Image(caption: new Caption("Figure 1", new TextStyle { Font = Fonts.Standard14.Courier, FontSize = 10 })));
        var pdf = Save(doc);
        Assert.Equal(["40 300 100 360"], Boxes(pdf));
        Assert.Equal(["none"], Boxes(pdf, "Div"));
        Assert.Equal(["none"], Boxes(pdf, "Caption"));
    }

    [Fact]
    public void TheBoxIsInTheNumbersTheImageMatrixWrites()
    {
        // A MediaBox that does not start at 0,0: the drawing measures from the page height, and the box follows it.
        using var doc = Doc(page: new PdfRectangle(100, 100, 400, 500));
        doc.Add(Image(width: 60));
        var pdf = Save(doc);
        var content = PreformattedSupport.PageContents(pdf)[0];
        var cm = Regex.Match(content, @"60 0 0 60 (\S+) (\S+) cm");
        Assert.True(cm.Success, content);
        var x = double.Parse(cm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var y = double.Parse(cm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal([FormattableString.Invariant($"{x} {y} {x + 60} {y + 60}")], Boxes(pdf));
    }

    [Fact]
    public void AnImageInAnAnchoredBlockCarriesItsBox()
    {
        using var doc = Doc();
        doc.Add(new AnchoredBlock(60) { OffsetX = 30, OffsetY = 50 }.Add(Image()));
        var pdf = Save(doc);
        var cm = Regex.Match(PreformattedSupport.PageContents(pdf)[0], @"60 0 0 60 (\S+) (\S+) cm");
        Assert.True(cm.Success);
        var x = double.Parse(cm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var y = double.Parse(cm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal([FormattableString.Invariant($"{x} {y} {x + 60} {y + 60}")], Boxes(pdf));
    }

    [Theory]
    [InlineData(null, 4.0, HorizontalAlignment.Left, "46 254 146 354")]
    [InlineData("black", 4.0, HorizontalAlignment.Left, "44 252 148 356")]
    [InlineData("black", 0.0, HorizontalAlignment.Left, "46 254 146 354")]
    [InlineData("black", 4.0, HorizontalAlignment.Center, "98 252 202 356")]
    [InlineData("black", 4.0, HorizontalAlignment.Right, "152 252 256 356")]
    public void APieFigureCarriesTheCircleAndHalfTheStroke(
        string? stroke, double width, HorizontalAlignment align, string expected)
    {
        using var doc = Doc();
        doc.Add(Pie(stroke is null ? null : ColorRgb.Black, width, align));
        Assert.Equal([expected], Boxes(Save(doc)));
    }

    [Fact]
    public void ADecorativePieIsAnArtifactWithNoElement()
    {
        using var doc = Doc();
        doc.Add(Pie(decorative: true));
        Assert.Empty(Elements(Save(doc), "Figure"));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFigureDrawnInsideACallersTransformHasNoBoxAndTheNextFigureHasOne(bool pie)
    {
        using var doc = Doc();
        IRenderer inner = pie ? new PieChartRenderer(Pie()) : new LayoutImageRenderer(Image());
        doc.Add(new Wrapper(inner, c => c.SaveState().Concat(1, 0, 0, 1, 10, 0), c => c.RestoreState()));
        doc.Add(Image());
        var boxes = Boxes(Save(doc));
        Assert.Equal(2, boxes.Length);
        Assert.Equal("none", boxes[0]);
        Assert.NotEqual("none", boxes[1]);
    }

    [Fact]
    public void ATransformWithNoSaveStateStaysInForceForTheRestOfThePage()
    {
        using var doc = Doc();
        doc.Add(new Wrapper(new LayoutImageRenderer(Image()), c => c.Concat(1, 0, 0, 1, 10, 0), _ => { }));
        doc.Add(Image());
        Assert.Equal(["none", "none"], Boxes(Save(doc)));
    }

    [Fact]
    public void ASaveStateWithNoTransformKeepsTheBox()
    {
        using var doc = Doc();
        doc.Add(new Wrapper(new LayoutImageRenderer(Image()), c => c.SaveState(), c => c.RestoreState()));
        Assert.Equal(["40 300 100 360"], Boxes(Save(doc)));
    }

    [Fact]
    public void ATransformOutsideAnInnerSaveStateStillHidesTheBoxAfterTheInnerRestore()
    {
        using var doc = Doc();
        doc.Add(new Wrapper(
            new LayoutImageRenderer(Image()),
            c => c.SaveState().Concat(1, 0, 0, 1, 10, 0).SaveState().Concat(1, 0, 0, 1, 1, 0).RestoreState(),
            c => c.RestoreState()));
        Assert.Equal(["none"], Boxes(Save(doc)));
    }

    [Fact]
    public void ABoxWithASumThatIsNotFiniteIsNotWritten()
    {
        // Each operand can be finite and left + width not; the setter would refuse that box from inside the save.
        using var pdf = new PdfDocument();
        var page = pdf.AddPage();
        using var doc = Doc();
        var draw = new DrawContext(
            new PdfCanvas(page), new LayoutBox(0, 0, 300, 400), new RendererContext(page, pdf), pdf, page);
        Assert.Null(draw.ElementBox(0, 0, double.PositiveInfinity, 1));
        Assert.Null(draw.ElementBox(double.NaN, 0, 1, 1));
        Assert.Null(draw.ElementBox(0, double.NegativeInfinity, 1, 1));
        Assert.Null(draw.ElementBox(0, 0, 1, double.NaN));
        Assert.NotNull(draw.ElementBox(0, 0, 1, 1));
    }

    // Pins recorded on main (7bd6177e), before the box was written.

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    [Fact]
    public void AnUntaggedDocumentWithAnImageAndAPieKeepsItsBytes()
    {
        using var doc = Doc(tagged: false);
        doc.Add(Image());
        doc.Add(Pie(ColorRgb.Black));
        Assert.Equal("5121BD59C74ED9473EA6A173D1CBEB1F97AB2D33FD432D18B69B587F3CB98BF1", Sha(Save(doc)));
    }

    [Fact]
    public void ATaggedDocumentWithNoFigureKeepsItsBytes()
    {
        using var doc = Doc();
        var style = new TextStyle { Font = Fonts.Standard14.Helvetica, FontSize = 10 };
        doc.Add(new Paragraph("Text", style));
        var table = new TableElement { DefaultCellStyle = style };
        table.SetColumnWidths(100);
        table.AddRow().AddCell("Cell");
        doc.Add(table);
        Assert.Equal("BF38819453D6C5166B8194B60F551794F90C22BA6AC6CE7E9A099B68B1DBAAF0", Sha(Save(doc)));
    }

    private sealed class OwnFigure : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => LayoutResult.Full(ctx.Area.WithHeight(20));

        public void Draw(DrawContext ctx)
        {
            var mcid = ctx.Canvas.BeginMarkedContent("Figure");
            ctx.Canvas.Rectangle(40, 340, 20, 20).Fill();
            ctx.Canvas.EndMarkedContent();
            ctx.RegisterStructElem(new PdfStructElem("Figure") { Mcid = mcid, AltText = "A square" });
        }
    }

    [Fact]
    public void ACallersOwnFigureWithNoBoxKeepsItsBytes()
    {
        using var doc = Doc();
        doc.Add(new OwnFigure());
        var pdf = Save(doc);
        Assert.Equal(["none"], Boxes(pdf));
        Assert.Equal("5579A9376267B84FADC21AA512BD5C9E40B42EDE3486C2111A7ED57DC9A4921E", Sha(pdf));
    }
}
