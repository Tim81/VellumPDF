// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// <see cref="PdfStructElem.BoundingBox"/>: the Layout attribute object it writes and what its setter refuses (#587;
/// ISO 32000-1, 14.8.5.4.3, Table 344), and the canvas flag Layout reads before it writes a box.
/// </summary>
public sealed class StructElemBoundingBoxTests
{
    private const double NaN = double.NaN;
    private const double Inf = double.PositiveInfinity;

    private const string NotFinite = "holds a number that is not finite. A PDF number is written in decimal digits " +
        "(ISO 32000-2, 7.3.3), which NaN and infinity have none of, so the BBox cannot be written. Give four finite " +
        "numbers, or set null to write no box.";

    private const string LeftRight = "has its left edge right of its right edge. ISO 32000-1, Table 344 gives a BBox " +
        "as left, bottom, right, top. Swap the left and right values, or set null to write no box.";

    private const string BottomTop = "has its bottom edge above its top edge. ISO 32000-1, Table 344 gives a BBox " +
        "as left, bottom, right, top. Swap the bottom and top values, or set null to write no box.";

    [Theory]
    [InlineData(NaN, 0.0, 20.0, 10.0, "[NaN 0 20 10] " + NotFinite)]
    [InlineData(0.0, NaN, 20.0, 10.0, "[0 NaN 20 10] " + NotFinite)]
    [InlineData(0.0, 0.0, NaN, 10.0, "[0 0 NaN 10] " + NotFinite)]
    [InlineData(0.0, 0.0, 20.0, NaN, "[0 0 20 NaN] " + NotFinite)]
    [InlineData(-Inf, 0.0, 20.0, 10.0, "[-Infinity 0 20 10] " + NotFinite)]
    [InlineData(0.0, -Inf, 20.0, 10.0, "[0 -Infinity 20 10] " + NotFinite)]
    [InlineData(0.0, 0.0, Inf, 10.0, "[0 0 Infinity 10] " + NotFinite)]
    [InlineData(0.0, 0.0, 20.0, Inf, "[0 0 20 Infinity] " + NotFinite)]
    [InlineData(50.0, 0.0, 20.0, 10.0, "[50 0 20 10] " + LeftRight)]
    [InlineData(0.0, 30.5, 20.0, 10.0, "[0 30.5 20 10] " + BottomTop)]
    public void TheSetterRefusesABoxAndKeepsTheValue(double llx, double lly, double urx, double ury, string message)
    {
        var kept = new PdfRectangle(1, 2, 3, 4);
        var element = new PdfStructElem("Figure") { BoundingBox = kept };

        var error = Assert.Throws<ArgumentException>(() => element.BoundingBox = new PdfRectangle(llx, lly, urx, ury));

        Assert.Equal("value", error.ParamName);
        Assert.Equal("The BoundingBox " + message + " (Parameter 'value')", error.Message);
        Assert.Same(kept, element.BoundingBox);
    }

    /// <summary>The <c>/A</c> entry as written for a saved element, or "none".</summary>
    private static string Attributes(Action<PdfStructElem> set, string type = "Figure")
    {
        using var doc = new PdfDocument { Tagged = true };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("Figure");
        canvas.EndMarkedContent();
        canvas.Finish();
        var element = new PdfStructElem(type) { Mcid = mcid, Page = page, AltText = "x" };
        set(element);
        doc.RegisterStructElem(element);
        using var ms = new MemoryStream();
        doc.Save(ms);
        var dict = Regex.Matches(Encoding.Latin1.GetString(ms.ToArray()), @"(?m)^\d+ 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value)
            .Single(d => d.Contains("/S /" + type + "\n", StringComparison.Ordinal));
        var a = Regex.Match(dict, @"/A (\[.*\]|<<.*?>>)\s*(?=/|$)", RegexOptions.Singleline);
        return a.Success ? Regex.Replace(a.Groups[1].Value, @"\s+", " ") : "none";
    }

    [Fact]
    public void NoBoxWritesNoAttribute()
    {
        Assert.Equal("none", Attributes(_ => { }));
        Assert.Equal("none", Attributes(e =>
        {
            e.BoundingBox = new PdfRectangle(0, 0, 1, 1);
            e.BoundingBox = null;
        }));
    }

    [Theory]
    [InlineData(10.0, 20.5, 30.0, 40.0, "<< /O /Layout /BBox [10 20.5 30 40] >>")]
    [InlineData(10.0, 20.0, 10.0, 20.0, "<< /O /Layout /BBox [10 20 10 20] >>")]
    [InlineData(-5.0, 0.0, 10000000000.0, 1.0, "<< /O /Layout /BBox [-5 0 10000000000.0 1] >>")]
    public void TheBoxIsALayoutAttributeObject(double llx, double lly, double urx, double ury, string expected) =>
        Assert.Equal(expected, Attributes(e => e.BoundingBox = new PdfRectangle(llx, lly, urx, ury)));

    [Fact]
    public void WithOtherOwnersTheBoxIsLastInAnArray()
    {
        var box = new PdfRectangle(0, 0, 1, 1);
        Assert.Equal(
            "[<< /O /Table /ColSpan 2 >> << /O /Layout /BBox [0 0 1 1] >>]",
            Attributes(e => { e.TableColSpan = 2; e.BoundingBox = box; }));
        Assert.Equal(
            "[<< /O /List /ListNumbering /Disc >> << /O /Layout /BBox [0 0 1 1] >>]",
            Attributes(e => { e.ListNumbering = "Disc"; e.BoundingBox = box; }, "L"));
        Assert.Equal(
            "[<< /O /Table /ColSpan 2 >> << /O /List /ListNumbering /Disc >> << /O /Layout /BBox [0 0 1 1] >>]",
            Attributes(e => { e.TableColSpan = 2; e.ListNumbering = "Disc"; e.BoundingBox = box; }, "L"));
    }

    private static PdfCanvas Canvas() => new(new PdfDocument().AddPage());

    [Fact]
    public void TheCanvasKnowsWhetherAMatrixIsInForce()
    {
        var canvas = Canvas();
        Assert.False(canvas.HasTransform);
        canvas.SaveState();
        Assert.False(canvas.HasTransform);
        canvas.Concat(2, 0, 0, 2, 0, 0);
        Assert.True(canvas.HasTransform);
        canvas.SaveState().Concat(1, 0, 0, 1, 1, 1).RestoreState();
        Assert.True(canvas.HasTransform);
        canvas.SaveState().RestoreState();
        Assert.True(canvas.HasTransform);
        canvas.RestoreState();
        Assert.False(canvas.HasTransform);
        canvas.Concat(1, 0, 0, 1, 1, 1).SaveState().RestoreState();
        Assert.True(canvas.HasTransform);
    }

    [Fact]
    public void ARestoreWithNothingSavedLeavesTheFlagAsItIs()
    {
        var canvas = Canvas();
        canvas.RestoreState().Concat(2, 0, 0, 2, 0, 0);
        Assert.True(canvas.HasTransform);
        canvas.RestoreState();
        Assert.True(canvas.HasTransform);
    }

    [Fact]
    public void ARefusedMatrixSetsNothing()
    {
        var canvas = Canvas();
        Assert.ThrowsAny<ArgumentException>(() => canvas.Concat(NaN, 0, 0, 1, 0, 0));
        Assert.False(canvas.HasTransform);
    }
}
