// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Images;

/// <summary>
/// Creates a PDF Image XObject by passing raw JPEG bytes through as DCTDecode data.
/// No JPEG decoding is performed — the bytes are embedded verbatim.
/// </summary>
public static class JpegImageLoader
{
    /// <summary>
    /// Reads JPEG markers to extract width, height, and component count,
    /// then wraps the raw bytes as a DCTDecode Image XObject.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The bytes do not begin with the SOI marker, or no usable frame header can be read from
    /// them: absent, truncated, or behind a segment whose declared length does not fit. Or the
    /// frame header declares a frame type other than SOF0, SOF1 or SOF2, a precision other than 8
    /// bits, or a component count other than 1, 3 or 4.
    /// </exception>
    /// <remarks>
    /// This loader decodes nothing. The bytes are embedded verbatim as DCTDecode data and only
    /// the frame header is read. A file this accepts is therefore not necessarily a file a reader
    /// can render: corruption past the header passes straight into the document.
    /// <para><b>A frame header that DCTDecode data cannot have is refused.</b> The call throws
    /// <see cref="InvalidDataException"/> naming the value for a start-of-frame marker other than
    /// SOF0 (baseline), SOF1 (extended sequential) or SOF2 (progressive), that is SOF3 (lossless),
    /// SOF5 to SOF7 (differential), SOF9 to SOF11 (arithmetic) and SOF13 to SOF15; for a precision
    /// other than 8 bits, because DCTDecode delivers 8-bit samples; and for a component count other
    /// than 1, 3 or 4, because the colour space written is chosen from that count and no device
    /// space has another. Only the first start-of-frame header is read, and the checks run in that
    /// order. The same applies to a JPEG strip of a TIFF read by <see cref="TiffImageLoader"/>.
    /// <b>Do not pass</b> a JPEG whose frame type, precision or component count you have not read:
    /// such a file is refused here, and was written as DCTDecode data under <c>/DeviceRGB</c> or the
    /// colour space of its count by earlier versions.</para>
    /// <para>The 100,000,000-pixel limit is not checked for a JPEG. A file carrying nothing but a
    /// frame header saying 65535 by 65535 returns an image of <b>4,294,836,225</b> pixels, where
    /// <see cref="PngImageLoader"/> refuses the same declaration. Nothing allocates a raster,
    /// since the bytes pass through, but the width and height reach the image dictionary.</para>
    /// <para>Do not pass a JPEG larger than 100,000,000 pixels, or rely on this loader to refuse
    /// one. It is accepted today and 3.0 will refuse it, as the other loaders do. If the input is
    /// untrusted, check <c>Width</c> and <c>Height</c> on the result yourself. The same applies to
    /// a JPEG reached through <see cref="TiffImageLoader"/>, which also does not compare it with
    /// the TIFF's own size (#505).</para>
    /// <para><see langword="null"/> is not checked either. It raises
    /// <see cref="NullReferenceException"/>, not <see cref="ArgumentNullException"/>.</para>
    /// </remarks>
    public static PdfImageXObject Load(byte[] jpegBytes)
    {
        var (width, height, components) = ReadSof(jpegBytes);
        var cs = components switch
        {
            1 => ImageColorSpace.DeviceGray,
            4 => ImageColorSpace.DeviceCmyk,
            _ => ImageColorSpace.DeviceRgb, // 3: ReadSof refuses every other count
        };
        return new PdfImageXObject(width, height, jpegBytes, PdfName.DCTDecode, cs, 8);
    }

    // The three refusals of a frame DCTDecode data cannot be. ISO 32000-2, 7.4.8, describes the data
    // as JPEG baseline format of one, three or four components, each a byte; 8.9.5 (BitsPerComponent)
    // says DCTDecode always delivers 8-bit samples. SOF0 to SOF2 are the frames this loader keeps:
    // baseline, extended sequential and progressive, all Huffman coded.
    private static void RefuseFrame(byte marker, int precision, int components)
    {
        if (marker > 0xC2)
            throw new InvalidDataException(
                $"JPEG frame type SOF{marker - 0xC0} (marker 0xFF{marker:X2}) is not accepted: only SOF0, SOF1 " +
                "and SOF2 frames are written as DCTDecode data (ISO 32000-2, 7.4.8).");
        if (precision != 8)
            throw new InvalidDataException(
                $"JPEG frame precision {precision} is not accepted: DCTDecode data has 8-bit samples " +
                "(ISO 32000-2, 7.4.8 and 8.9.5).");
        if (components is not (1 or 3 or 4))
            throw new InvalidDataException(
                $"JPEG frame has {components} components: DCTDecode data has one, three or four " +
                "(ISO 32000-2, 7.4.8).");
    }

    private static (int width, int height, int components) ReadSof(byte[] data)
    {
        // Validate the SOI (Start Of Image) marker before scanning.
        if (data.Length < 2 || data[0] != 0xFF || data[1] != 0xD8)
            throw new InvalidDataException("Not a JPEG file (missing FFD8 SOI marker).");

        var i = 2; // past SOI
        while (i + 1 < data.Length)
        {
            if (data[i] != 0xFF) break;
            var marker = data[i + 1];
            i += 2;
            if (marker == 0xD9) break; // EOI

            // Every marker segment except SOI/EOI carries a 2-byte length (ITU-T T.81 §B.1.1.4).
            // Table B.1 marks SOI and EOI with an asterisk because each "stands alone, that is,
            // ... is not the start of a marker segment" (§B.1.1.3) — neither has one to read.
            if (i + 1 >= data.Length) break;
            var length = (data[i] << 8) | data[i + 1];
            if (length < 2)
                throw new InvalidDataException("Malformed JPEG: invalid marker segment length.");

            // SOF markers: C0-C3, C5-C7, C9-CB, CD-CF. Table B.1 assigns the gaps to other
            // marker segments, not to frame headers: C4 is DHT (Define Huffman table), C8 is
            // JPG (reserved for JPEG extensions), CC is DAC (Define arithmetic coding
            // conditioning).
            if ((marker >= 0xC0 && marker <= 0xC3) ||
                (marker >= 0xC5 && marker <= 0xC7) ||
                (marker >= 0xC9 && marker <= 0xCB) ||
                (marker >= 0xCD && marker <= 0xCF))
            {
                // SOF payload (relative to the length field): precision(+2), height(+3..+4),
                // width(+5..+6), components(+7) — the P/Y/X/Nf field order after Lf in the
                // frame header syntax of Figure B.3 (ITU-T T.81 §B.2.2). Bound the read before
                // touching those bytes.
                if (i + 7 >= data.Length)
                    throw new InvalidDataException("Malformed JPEG: truncated SOF segment.");
                var h = (data[i + 3] << 8) | data[i + 4];
                var w = (data[i + 5] << 8) | data[i + 6];
                var c = data[i + 7];
                RefuseFrame(marker, data[i + 2], c);
                return (w, h, c);
            }
            i += length;
        }
        throw new InvalidDataException("Could not find SOF marker in JPEG data.");
    }
}
