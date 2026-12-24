// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.TestSupport;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Fill in front of an EOL (ITU-T T.4, 4.1.3) and runs of 2,624 pixels or more, which are written
/// as make-up codes of 2,560 followed by the rest (T.4, the note under the table of make-up
/// codes) (#971).
/// </summary>
public sealed class CcittFillAndLongRunTests
{
    private const string Eol = "000000000001";

    // White 0, black 3, white 5.
    private const string ThreeBlack = "00110101" + "10" + "1100";

    private const string White2560 = "000000011111";

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Fill_in_front_of_an_EOL_is_skipped(bool endOfLine, bool encodedByteAlign)
    {
        var strip = Strip(tag: "", ThreeBlack, ThreeBlack);
        Assert.Equal([0x00, 0x01, 0x35, 0xB0, 0x00, 0x01, 0x35, 0xB0], strip);

        var raster = Raster(strip, 8, 2,
            new CcittOptions { K = 0, EndOfLine = endOfLine, EncodedByteAlign = encodedByteAlign });

        Assert.Equal([0x1F, 0x1F], raster);
    }

    [Fact]
    public void Fill_is_skipped_in_front_of_the_tag_bit_of_a_mixed_strip()
    {
        var raster = Raster(Strip(tag: "1", ThreeBlack, ThreeBlack), 8, 2,
            new CcittOptions { K = 2, EndOfLine = true, EncodedByteAlign = true });

        Assert.Equal([0x1F, 0x1F], raster);
    }

    [Fact]
    public void Zeros_inside_a_line_are_refused()
    {
        // White 3, then zeros where the black code has to stand.
        var strip = Pack("1000" + "000000000000000" + "1" + "10011");

        Assert.Throws<InvalidDataException>(() =>
            Raster(strip, 8, 1, new CcittOptions { K = 0, EndOfLine = true }));
    }

    // The first row ends one bit into a byte, so seven padding bits stand in front of the make-up
    // code of 1,792, which starts with seven zeros of its own. Together they are not an EOL.
    [Fact]
    public void Padding_and_a_code_that_starts_with_zeros_are_not_read_as_an_EOL()
    {
        var first = "00110101" + "00000001000" + "000101"; // white 0, black 1792, black 8
        var second = "00000001000" + "10011"; // white 1792, white 8
        var strip = Pack(first + "0000000" + second);

        var raster = Raster(strip, 1800, 2, new CcittOptions { K = 0, EncodedByteAlign = true });

        byte[] expected = [.. new byte[225], .. Enumerable.Repeat((byte)0xFF, 225)];
        Assert.Equal(expected, raster);
    }

    [Fact]
    public void A_run_of_more_than_two_codes_of_2560_is_read()
    {
        var white = White2560 + White2560 + "11011" + "101010"; // 5120 + 64 + 16
        var black = "00110101" + White2560 + White2560 + "0000001111" + "0000010111";
        var strip = Pack(Align(white) + black);

        var raster = Raster(strip, 5200, 2, new CcittOptions { K = 0, EncodedByteAlign = true });

        byte[] expected = [.. Enumerable.Repeat((byte)0xFF, 650), .. new byte[650]];
        Assert.Equal(expected, raster);
    }

    [Fact]
    public void A_run_past_the_end_of_the_row_is_refused()
    {
        var strip = Pack(White2560 + "10010" + "00110101"); // 2688 in a row of 2600

        Assert.Throws<InvalidDataException>(() =>
            Raster(strip, 2600, 1, new CcittOptions { K = 0 }));
    }

    // Poppler decodes the passed-through strip itself, so this compares our decoder with another.
    [Fact]
    public void Raster_and_passthrough_draw_the_same_picture()
    {
        // Row 0: white 2688, black 12. Row 1: white 0, black 2688, white 12.
        var strip = Strip(
            tag: "",
            White2560 + "10010" + "00110101" + "0000111",
            "00110101" + White2560 + "000011001000" + "0000110111" + "001000");
        var ccitt = new CcittOptions { K = 0, EndOfLine = true, EncodedByteAlign = true };

        var passed = Render(CcittImageLoader.Load(strip, 2700, 2, ccitt));
        var raster = Render(CcittImageLoader.Load(
            strip, 2700, 2, ccitt, new ImageLoadOptions { DecodeMode = ImageDecodeMode.DecodeToRaster }));

        // The page is 2700 by 8 points, so each row of the image is 4 pixels high at 72 dpi.
        Assert.Equal(2700 * 8, passed.Length);
        Assert.True(passed[(2 * 2700) + 5] > 200);
        Assert.True(passed[(2 * 2700) + 2695] < 50);
        Assert.True(passed[(6 * 2700) + 5] < 50);
        Assert.True(passed[(6 * 2700) + 2695] > 200);
        Assert.Equal(passed, raster);
    }

    private static byte[] Raster(byte[] strip, int columns, int rows, CcittOptions ccitt) =>
        CcittImageTests.DecompressFlateStream(CcittImageLoader.Load(
            strip, columns, rows, ccitt,
            new ImageLoadOptions { DecodeMode = ImageDecodeMode.DecodeToRaster }).BuildStream());

    // Each line has an EOL in front of it, with the fill that ends the EOL on a byte boundary,
    // which is what TIFF's T4Options bit 2 asks for.
    internal static byte[] Strip(string tag, params string[] lines)
    {
        var bits = new StringBuilder();
        foreach (var line in lines)
        {
            while ((bits.Length + Eol.Length) % 8 != 0)
                bits.Append('0');
            bits.Append(Eol).Append(tag).Append(line);
        }
        return Pack(bits.ToString());
    }

    private static string Align(string bits) => bits.PadRight((bits.Length + 7) / 8 * 8, '0');

    internal static byte[] Pack(string bits)
    {
        var bytes = new byte[(bits.Length + 7) / 8];
        for (var i = 0; i < bits.Length; i++)
        {
            if (bits[i] == '1')
                bytes[i / 8] |= (byte)(0x80 >> (i % 8));
        }
        return bytes;
    }

    // The grey samples of a page that the image fills, as pdftoppm draws it at 72 dpi.
    private static byte[] Render(PdfImageXObject image)
    {
        byte[] pdf;
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage(new PdfRectangle(0, 0, 2700, 8));
            var name = doc.RegisterImageXObject(page, image, "Im0");
            new PdfCanvas(page).SaveState().Concat(2700, 0, 0, 8, 0, 0).DoXObject(name).RestoreState().Finish();
            using var saved = new MemoryStream();
            doc.Save(saved);
            pdf = saved.ToArray();
        }

        using var dir = new ConformanceAuditG1Support.TempDir();
        var path = dir.Path("fax.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun(
                "pdftoppm", ["-r", "72", "-gray", "-singlefile", path, dir.Path("page")],
                out var exit, out _, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftoppm");
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);

        var file = File.ReadAllBytes(dir.Path("page.pgm"));
        return file[^(2700 * 8)..];
    }
}
