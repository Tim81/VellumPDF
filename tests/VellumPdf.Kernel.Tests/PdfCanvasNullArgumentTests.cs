// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;

namespace VellumPdf.Kernel.Tests;

/// <summary>A null name, font or text passed to <see cref="PdfCanvas"/> is refused before the canvas writes a byte or changes state.</summary>
public sealed class PdfCanvasNullArgumentTests
{
    // qpdf --check accepts a stray "/" in a content stream, so the tests compare the content bytes.
    public static TheoryData<string, string> Members => new()
    {
        { "BeginMarkedContent", "tag" },
        { "SetFillColorSpace", "resourceName" },
        { "SetStrokeColorSpace", "resourceName" },
        { "SetFontByName", "resourceName" },
        { "DoXObject", "resourceName" },
        { "ShowText", "text" },
        { "ShowTextAligned", "text" },
        { "SetFont", "font" },
    };

    private static void CallWithNull(PdfCanvas canvas, string member)
    {
        switch (member)
        {
            case "BeginMarkedContent": canvas.BeginMarkedContent(null!); break;
            case "SetFillColorSpace": canvas.SetFillColorSpace(null!); break;
            case "SetStrokeColorSpace": canvas.SetStrokeColorSpace(null!); break;
            case "SetFontByName": canvas.SetFontByName(null!, 9); break;
            case "DoXObject": canvas.DoXObject(null!); break;
            case "ShowText": canvas.ShowText(null!); break;
            case "ShowTextAligned": canvas.ShowTextAligned(null!, 0, 0); break;
            case "SetFont": canvas.SetFont(null!, 9); break;
            default: throw new ArgumentOutOfRangeException(nameof(member), member, null);
        }
    }

    private static (PdfPage Page, PdfCanvas Canvas) CanvasWithFont()
    {
        var page = new PdfPage(new PdfRectangle(0, 0, 612, 792));
        var canvas = new PdfCanvas(page);
        canvas.SetFont(new PdfFontResource(Standard14.Helvetica, "F1"), 12);
        return (page, canvas);
    }

    // Draws with the current font and MCID, so either one changing shows in the bytes or the asserts.
    private static string DrawAfter(PdfPage page, PdfCanvas canvas)
    {
        Assert.Equal(0, canvas.BeginMarkedContent("P"));
        canvas.ShowGlyphs([0]);
        canvas.ShowTextAligned("x", 10, 20, TextAlignment.Right);
        canvas.EndMarkedContent();
        canvas.Finish();
        Assert.Equal("F1", Assert.Single(canvas.NotdefGlyphs).FontResourceName);
        return Encoding.Latin1.GetString(page.ContentBytes!);
    }

    [Theory]
    [MemberData(nameof(Members))]
    public void ANullArgumentIsRefusedAndLeavesTheCanvasAsItWas(string member, string parameter)
    {
        var control = CanvasWithFont();
        var refused = CanvasWithFont();

        var ex = Assert.Throws<ArgumentNullException>(() => CallWithNull(refused.Canvas, member));

        Assert.Equal(parameter, ex.ParamName);
        Assert.Equal(DrawAfter(control.Page, control.Canvas), DrawAfter(refused.Page, refused.Canvas));
    }

    [Fact]
    public void ANullTagAfterARecordedOneIsRefusedBeforeAByteIsWritten()
    {
        var control = CanvasWithFont();
        var refused = CanvasWithFont();
        foreach (var canvas in new[] { control.Canvas, refused.Canvas })
            canvas.BeginMarkedContent("Figure");

        var ex = Assert.Throws<ArgumentNullException>(() => refused.Canvas.BeginMarkedContent(null!));

        Assert.Equal("tag", ex.ParamName);
        control.Canvas.Finish();
        refused.Canvas.Finish();
        Assert.Equal(control.Page.ContentBytes, refused.Page.ContentBytes);
    }

    [Fact]
    public void ANullNameIsReportedAheadOfANonFiniteSize()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => CanvasWithFont().Canvas.SetFontByName(null!, double.NaN));
        Assert.Equal("resourceName", ex.ParamName);
    }

    [Fact]
    public void ANullFontIsReportedAheadOfANonFiniteSize()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => CanvasWithFont().Canvas.SetFont(null!, double.NaN));
        Assert.Equal("font", ex.ParamName);
    }

    [Fact]
    public void ShowTextAlignedWithNoMeasurableFontStillReportsThatForNullText()
    {
        var canvas = new PdfCanvas(new PdfPage(new PdfRectangle(0, 0, 612, 792)));
        Assert.Throws<InvalidOperationException>(() => canvas.ShowTextAligned(null!, 0, 0));
    }

    // The hashes were recorded from the 2.3.3 package and from main before the checks were added.
    [Theory]
    [InlineData("P", "E6D22F8101F8394F")]
    [InlineData("", "B4EEDAE5D9CBCC96")]
    [InlineData("a b/c", "2471538769D33D10")]
    [InlineData("é", "87263DD7BD128E65")]
    [InlineData("日", "53D8756C08CE556E")]
    public void ANonNullNameKeepsItsBytes(string name, string expected)
    {
        var page = new PdfPage(new PdfRectangle(0, 0, 1, 1));
        var canvas = new PdfCanvas(page);
        canvas.BeginMarkedContent(name);
        canvas.SetFillColorSpace(name);
        canvas.SetStrokeColorSpace(name);
        canvas.SetFontByName(name, 9);
        canvas.DoXObject(name);
        canvas.Finish();

        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(page.ContentBytes!))[..16]);
    }
}
