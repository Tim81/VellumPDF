// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;

namespace VellumPdf.Barcodes.Tests;

/// <summary>Tests for <see cref="BarcodeRenderer"/> and <see cref="DocumentBarcodeExtensions"/>: pagination, alignment, tagging, and the fluent binding.</summary>
public sealed class BarcodeRendererTests
{
    [Fact]
    public void Constructor_nullBarcode_throws() =>
        Assert.Throws<ArgumentNullException>(() => new BarcodeRenderer(null!));

    /// <summary>
    /// The layout library treats a renderer from outside it as a caller's, and lays every list
    /// out as it did before the list fixes, unless that renderer is marked as one of the
    /// library's own. The mark is an internal interface, which only this package can implement
    /// through the layout library's friend assembly; the document reads it, and nothing in the
    /// public surface shows it.
    /// </summary>
    [Fact]
    public void TheRenderer_carriesTheMarkThatItIsOneOfTheLibrarysOwn()
    {
        var marks = typeof(BarcodeRenderer).GetInterfaces()
            .Where(i => i.FullName == "VellumPdf.Layout.Rendering.IListFreeRenderer").ToArray();

        var mark = Assert.Single(marks);
        Assert.False(mark.IsPublic);
        Assert.Empty(mark.GetMembers());
    }

    // #847: with LayoutContext.FitExactHeights the room may be short by rounding, and by no more.
    [Theory]
    [InlineData(5e-10, false, LayoutResult.Outcome.Nothing)]
    [InlineData(5e-10, true, LayoutResult.Outcome.Full)]
    [InlineData(1e-7, true, LayoutResult.Outcome.Nothing)]
    public void Layout_roomShortOfTheBarcode_isTakenOnlyForRoundingWithTheSwitch(
        double shortBy, bool fit, LayoutResult.Outcome expected)
    {
        var renderer = new BarcodeRenderer(new Code128Barcode("X") { ShowText = false, BarHeight = 100 });
        var height = renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 500, 500))).OccupiedArea!.Value.Height;

        var result = renderer.Layout(
            new LayoutContext(new LayoutBox(0, 0, 500, height - shortBy)) { FitExactHeights = fit });

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public void TooTallForRemainingSpace_overflowsToPage2()
    {
        using var doc = new VellumPdf.Layout.Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 300),
            Margins = EdgeInsets.Zero,
        };

        // The first barcode consumes 250pt of the 300pt-tall page, leaving 50pt. The second is
        // 100pt tall: it does not fit that 50pt remainder, but does fit a fresh 300pt page — the
        // "Nothing" -> new page -> retry path in DocumentRenderer.PlaceRenderer.
        doc.Add(new Code128Barcode("FILLER") { ShowText = false, BarHeight = 250 });
        doc.Add(new Code128Barcode("SECOND") { ShowText = false, BarHeight = 100 });

        var ms = new MemoryStream();
        doc.Save(ms);
        var pdfText = Encoding.Latin1.GetString(ms.ToArray());

        var countMatch = Regex.Match(pdfText, @"/Count (\d+)");
        Assert.True(countMatch.Success, "expected a /Count entry in the page tree");
        Assert.Equal(2, int.Parse(countMatch.Groups[1].Value));
    }

    [Fact]
    public void TooWideForPage_throwsArgumentException()
    {
        using var doc = new VellumPdf.Layout.Document
        {
            PageSize = new PdfRectangle(0, 0, 50, 300),
            Margins = EdgeInsets.Zero,
        };
        doc.Add(new QrCode("A") { ModuleSize = 5 }); // far wider than the 50pt page

        var ms = new MemoryStream();
        Assert.Throws<ArgumentException>(() => doc.Save(ms));
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left, 8.0)]
    [InlineData(HorizontalAlignment.Center, 129.0)]
    [InlineData(HorizontalAlignment.Right, 250.0)]
    public void Alignment_offsetsTheSymbolHorizontally(HorizontalAlignment alignment, double expectedFirstRectX)
    {
        // Version-1 QR at ModuleSize 2: quiet zone 4 modules each side, matrix 21x21 ->
        // footprint (21 + 2*4) * 2 = 58pt wide on a 300pt-wide, zero-margin page. Row 0's first
        // dark run is the top-left finder corner (module (0,0) is always dark), so the very
        // first "re" operator's x is the symbol's left edge (quiet zone included).
        using var doc = new VellumPdf.Layout.Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 300),
            Margins = EdgeInsets.Zero,
        };
        doc.Add(new QrCode("A") { Version = 1, ErrorCorrection = QrErrorCorrection.L, ModuleSize = 2, Alignment = alignment });

        var ms = new MemoryStream();
        doc.Save(ms);
        var ops = PdfTestUtil.DecompressAllFlatStreams(ms.ToArray());

        var match = Regex.Match(ops, @"(?<x>-?[\d.]+) -?[\d.]+ -?[\d.]+ -?[\d.]+ re");
        Assert.True(match.Success, "expected at least one re operator");
        Assert.Equal(expectedFirstRectX, double.Parse(match.Groups["x"].Value), 3);
    }

    [Fact]
    public void Tagged_dataBearingBarcode_emitsFigureWithAltText()
    {
        using var doc = new VellumPdf.Layout.Document { Tagged = true, Language = "en-US" };
        doc.Add(new QrCode("hello"));

        var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        var ops = PdfTestUtil.DecompressAllFlatStreams(bytes);
        Assert.Contains("/Figure", ops, StringComparison.Ordinal);
        Assert.DoesNotContain("/Artifact", ops, StringComparison.Ordinal);

        var raw = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Figure", raw, StringComparison.Ordinal);
        Assert.Contains("/Alt", raw, StringComparison.Ordinal);
        Assert.True(ContainsUtf16BeLiteral(bytes, "QR code: hello"), "expected the default alt text as a /Alt UTF-16BE literal string");
    }

    [Fact]
    public void Tagged_gs1ElementStringQrCode_emitsParenthesizedAiAltText()
    {
        using var doc = new VellumPdf.Layout.Document { Tagged = true, Language = "en-US" };
        doc.Add(new QrCode("(01)09501101020917(17)261231") { Gs1 = QrGs1Mode.ElementString });

        var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        Assert.True(
            ContainsUtf16BeLiteral(bytes, "QR code (GS1): (01)09501101020917(17)261231"),
            "expected the parenthesized-AI human-readable form in the default alt text");
    }

    [Fact]
    public void Tagged_gs1DigitalLinkQrCode_emitsUriAltText()
    {
        using var doc = new VellumPdf.Layout.Document { Tagged = true, Language = "en-US" };
        doc.Add(new QrCode("(01)09501101020917(17)261231") { Gs1 = QrGs1Mode.DigitalLink });

        var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        Assert.True(
            ContainsUtf16BeLiteral(bytes, "QR code (GS1 Digital Link): https://id.gs1.org/01/09501101020917/17/261231"),
            "expected the canonical Digital Link URI in the default alt text");
    }

    [Fact]
    public void Decorative_emitsArtifactNotFigure()
    {
        using var doc = new VellumPdf.Layout.Document { Tagged = true, Language = "en-US" };
        doc.Add(new QrCode("hello") { Decorative = true });

        var ms = new MemoryStream();
        doc.Save(ms);
        var ops = PdfTestUtil.DecompressAllFlatStreams(ms.ToArray());

        Assert.Contains("/Artifact", ops, StringComparison.Ordinal);
        Assert.DoesNotContain("/Figure", ops, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitAltText_overridesTheDefault()
    {
        using var doc = new VellumPdf.Layout.Document { Tagged = true, Language = "en-US" };
        doc.Add(new QrCode("hello") { AltText = "Custom description" });

        var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        Assert.True(ContainsUtf16BeLiteral(bytes, "Custom description"), "expected the explicit AltText as a /Alt UTF-16BE literal string");
        Assert.False(ContainsUtf16BeLiteral(bytes, "QR code: hello"), "the default alt text must not be written once AltText is set");
    }

    [Fact]
    public void DocumentAddExtension_qrCode_bindsAndProducesValidPdf()
    {
        using var doc = new VellumPdf.Layout.Document();
        var returned = doc.Add(new QrCode("https://example.com/vellumpdf"));

        Assert.Same(doc, returned); // fluent chaining returns the same document

        var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        Assert.True(bytes.Length > 100);
        Assert.Equal("%PDF-2.0"u8.ToArray(), bytes[..8]);
    }

    [Fact]
    public void DocumentAddExtension_nullDocument_throws() =>
        Assert.Throws<ArgumentNullException>(() =>
            VellumPdf.Barcodes.DocumentBarcodeExtensions.Add(null!, new QrCode("A")));

    [Fact]
    public void DocumentAddExtension_nullBarcode_throws()
    {
        using var doc = new VellumPdf.Layout.Document();
        Assert.Throws<ArgumentNullException>(() => doc.Add((Barcode)null!));
    }

    /// <summary>
    /// Whether <paramref name="pdf"/> contains <paramref name="text"/> encoded the way
    /// <c>PdfLiteralString.FromUnicode</c> writes a <c>/Alt</c> value: a UTF-16BE literal
    /// string with a leading <c>FE FF</c> byte-order mark.
    /// </summary>
    private static bool ContainsUtf16BeLiteral(byte[] pdf, string text)
    {
        // Mirrors PdfLiteralString.WriteTo's balanced-parenthesis/backslash escaping (ISO
        // 32000-2 §7.3.4.2): each raw '(', ')' or '\' byte -- including the low byte of a
        // UTF-16BE code unit that happens to equal one of them, as GS1's parenthesized-AI
        // human-readable text does -- is preceded by an extra '\' in the written stream.
        var unescaped = new byte[2 + (text.Length * 2)];
        unescaped[0] = 0xFE;
        unescaped[1] = 0xFF;
        Encoding.BigEndianUnicode.GetBytes(text).CopyTo(unescaped, 2);

        var needle = new List<byte>(unescaped.Length);
        foreach (var b in unescaped)
        {
            if (b is (byte)'(' or (byte)')' or (byte)'\\') needle.Add((byte)'\\');
            needle.Add(b);
        }

        for (var i = 0; i <= pdf.Length - needle.Count; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Count; j++)
            {
                if (pdf[i + j] != needle[j]) { match = false; break; }
            }
            if (match) return true;
        }

        return false;
    }
}
