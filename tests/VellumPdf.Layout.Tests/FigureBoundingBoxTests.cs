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
        Assert.Equal(["40 300 100 360", "45.98635 193.98635 146.01365 294.01365"], Boxes(Save(doc)));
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

    // Diameter 100 about (96, 304). Unstroked, the curve reaches 50 x 1.000273 = 50.01365. With a
    // stroke of 4 the corner where a radius meets the arc is hypot(52, 2) = 52.03845 out.
    [Theory]
    [InlineData(null, 4.0, HorizontalAlignment.Left, "45.98635 253.98635 146.01365 354.01365")]
    [InlineData("black", 4.0, HorizontalAlignment.Left, "43.96155 251.96155 148.03845 356.03845")]
    [InlineData("black", 0.0, HorizontalAlignment.Left, "45.98635 253.98635 146.01365 354.01365")]
    [InlineData("black", 4.0, HorizontalAlignment.Center, "97.96155 251.96155 202.03845 356.03845")]
    [InlineData("black", 4.0, HorizontalAlignment.Right, "151.96155 251.96155 256.03845 356.03845")]
    public void APieFigureCarriesTheCircleAndTheStroke(
        string? stroke, double width, HorizontalAlignment align, string expected)
    {
        using var doc = Doc();
        doc.Add(Pie(stroke is null ? null : ColorRgb.Black, width, align));
        Assert.Equal([expected], Boxes(Save(doc)));
    }

    // Stroke 12 on two wedges. The miter at the centre reaches 6 / sin(angle / 2) while 1 / sin(angle / 2)
    // is 10 or less, that is from 11.47834 degrees: 59.37285 at 11.6 and 59.93932 at 11.49. At 11.47 the
    // join is a bevel and the rim decides, hypot(56, 6) = 56.32051. The wide wedge is 360 less the
    // narrow one, and its miter is as long. PieChart.Alignment defaults to Center: the centre is at x 150.
    [Theory]
    [InlineData(11.6, 59.37285)]
    [InlineData(11.49, 59.93932)]
    [InlineData(11.47, 56.32051)]
    public void TheBoxOfAStrokedPieHoldsTheMiterOfANarrowWedge(double degrees, double half)
    {
        using var doc = Doc();
        doc.Add(new PieChart
        {
            Slices = [new PieSlice(degrees, new ColorRgb(1, 0, 0)), new PieSlice(360 - degrees, new ColorRgb(0, 0, 1))],
            Diameter = 100,
            StrokeColor = ColorRgb.Black,
            StrokeWidth = 12,
        });
        var pdf = Save(doc);

        // Each wedge starts at the centre: "cx cy m", then the line to the rim.
        var start = Regex.Match(PreformattedSupport.PageContents(pdf)[0], @"(\S+) (\S+) m\s+\S+ \S+ l");
        Assert.True(start.Success);
        AssertSquareAbout(Num(start.Groups[1].Value), Num(start.Groups[2].Value), half, Boxes(pdf));
    }

    // One drawable slice is a circle with no radius, so there is no corner at the centre or the rim.
    [Fact]
    public void TheBoxOfAOneSlicePieIsTheCircleAndTheStroke()
    {
        using var doc = Doc();
        doc.Add(new PieChart
        {
            Slices = [new PieSlice(1, new ColorRgb(1, 0, 0))],
            Diameter = 100,
            StrokeColor = ColorRgb.Black,
            StrokeWidth = 12,
        });
        var pdf = Save(doc);

        // The circle starts at the top and is four curves, which end on its four outermost points.
        var ends = Regex.Matches(PreformattedSupport.PageContents(pdf)[0], @"(\S+) (\S+) c\b");
        Assert.Equal(4, ends.Count);
        var xs = ends.Select(m => Num(m.Groups[1].Value)).ToList();
        var ys = ends.Select(m => Num(m.Groups[2].Value)).ToList();
        AssertSquareAbout((xs.Min() + xs.Max()) / 2, (ys.Min() + ys.Max()) / 2, 56.01365, Boxes(pdf));
    }

    private static double Num(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    // The centre is read from the drawing, so a box that is shifted against it fails.
    private static void AssertSquareAbout(double cx, double cy, double half, string[] boxes)
    {
        Assert.Equal(150, cx, 1e-4);
        Assert.Equal(304, cy, 1e-4);
        var box = Assert.Single(boxes).Split(' ').Select(Num).ToArray();
        double[] expected = [cx - half, cy - half, cx + half, cy + half];
        for (var i = 0; i < 4; i++)
            Assert.Equal(expected[i], box[i], 1e-4);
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

    // A negative drawn width or height, which LayoutImage accepts until 3.0, puts the corners of the
    // painted rectangle the other way round (#996). The box is that rectangle. With no Height the
    // derived height takes the sign of the width; side margins of 120 leave a width of -20.
    public static TheoryData<PdfConformance, double?, double?, double, string> NegativeExtents
    {
        get
        {
            var data = new TheoryData<PdfConformance, double?, double?, double, string>();
            foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2a, PdfConformance.PdfUA1 })
            {
                data.Add(claim, -40, null, 0, "0 360 40 400");
                data.Add(claim, -40, 60, 0, "0 300 40 360");
                data.Add(claim, 60, -40, 0, "40 360 100 400");
                data.Add(claim, null, null, 120, "140 360 160 380");
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(NegativeExtents))]
    public void AnImageWithANegativeExtentSavesWithTheBoxOfWhatItPaints(
        PdfConformance claim, double? width, double? height, double sideMargins, string expected)
    {
        using var doc = Doc(claim);
        doc.Add(new LayoutImage(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10)))
        {
            Width = width,
            Height = height,
            Margins = new EdgeInsets(0, sideMargins),
            AltText = "A square",
        });

        Assert.Equal([expected], Boxes(Save(doc)));
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(60.0, 0.0)]
    public void AnImageWithAZeroExtentIsStillRefused(double width, double? height)
    {
        using var doc = Doc();
        doc.Add(new LayoutImage(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10)))
        {
            Width = width,
            Height = height,
        });

        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    [Fact]
    public void TheElementBoxTakesAnyTwoOppositeCorners()
    {
        using var pdf = new PdfDocument();
        var page = pdf.AddPage();
        var draw = new DrawContext(
            new PdfCanvas(page), new LayoutBox(0, 0, 300, 400), new RendererContext(page, pdf), pdf, page);

        var box = draw.ElementBox(10, 20, 0, 5);

        Assert.NotNull(box);
        Assert.Equal((0d, 5d, 10d, 20d), (box.LlX, box.LlY, box.UrX, box.UrY));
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
