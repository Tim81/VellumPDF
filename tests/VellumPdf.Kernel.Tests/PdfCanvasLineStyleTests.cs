// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The operands of <c>J</c> and <c>j</c> (ISO 32000-1, 8.4.3.3 and 8.4.3.4) are written the same in every culture, and a
/// value the standard does not define is written as given (#1023).
/// </summary>
public sealed class PdfCanvasLineStyleTests
{
    // U+2212 is not an ASCII character, so a number formatted with this culture loses its sign in a content stream.
    private static CultureInfo OtherNegativeSign()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "\u2212";
        return culture;
    }

    private static string Draw(CultureInfo culture, int cap, int join)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using var doc = new PdfDocument();
            var page = doc.AddPage();
            var canvas = new PdfCanvas(page);
            canvas.SetLineCap(cap).SetLineJoin(join);
            canvas.Finish();
            return Encoding.Latin1.GetString(page.ContentBytes!);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(0, "0 J\n0 j\n")]
    [InlineData(1, "1 J\n1 j\n")]
    [InlineData(2, "2 J\n2 j\n")]
    [InlineData(3, "3 J\n3 j\n")]
    [InlineData(-1, "-1 J\n-1 j\n")]
    [InlineData(int.MaxValue, "2147483647 J\n2147483647 j\n")]
    [InlineData(int.MinValue, "-2147483648 J\n-2147483648 j\n")]
    public void CapAndJoin_areWrittenAsGiven_theSameInEveryCulture(int style, string expected)
    {
        var other = OtherNegativeSign();
        // The premise: this culture writes a negative number with another sign.
        Assert.Equal("\u22121", (-1).ToString(other));

        Assert.Equal(expected, Draw(CultureInfo.InvariantCulture, style, style));
        Assert.Equal(expected, Draw(other, style, style));
    }

    [Fact]
    public void CapAndJoin_writeTheirOwnOperand() =>
        Assert.Equal("1 J\n2 j\n", Draw(CultureInfo.InvariantCulture, 1, 2));
}
