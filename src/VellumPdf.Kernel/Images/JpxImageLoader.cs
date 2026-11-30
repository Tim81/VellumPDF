// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Images;

/// <summary>
/// Creates a PDF Image XObject from JPEG 2000 data, emitted as a <c>/JPXDecode</c> stream.
/// The JPEG 2000 codestream is always preserved verbatim (lossless); the surrounding JP2
/// box structure is normalised so the image satisfies PDF/A-2 clause 6.2.8.3, which reads the
/// colour-channel count and bit depth from the JP2 <c>ihdr</c>/<c>colr</c> boxes rather than
/// the codestream <c>SIZ</c> marker. Embedding only the bare codestream (the historical
/// behaviour) leaves those boxes absent, so veraPDF reads 0/0 and PDF/A validation fails.
///
/// <para>Input may be either of the two standard JPEG 2000 container formats:</para>
/// <list type="bullet">
///   <item>
///     <b>JP2 box file</b> — begins with the 12-byte JP2 signature box
///     (<c>00 00 00 0C 6A 50 20 20 0D 0A 87 0A</c>). The box structure is walked
///     to extract geometry from the <c>jp2h</c>/<c>ihdr</c> box and colour space from
///     the optional <c>colr</c> box. A minimal conformant JP2 — signature + <c>ftyp</c> +
///     <c>jp2h</c> + <c>jp2c</c> — is then embedded, preserving the <c>jp2h</c> superbox
///     (and therefore its <c>colr</c>/<c>bpcc</c>/<c>pclr</c>/<c>cmap</c>/<c>cdef</c> sub-boxes)
///     and the codestream verbatim, while dropping only ancillary top-level metadata boxes
///     (<c>xml</c>/<c>uuid</c>/…). This never increases — and usually reduces — the embedded size.
///   </item>
///   <item>
///     <b>Raw codestream</b> (<c>.j2k</c>/<c>.j2c</c>) — begins with the SOC marker
///     (<c>FF 4F</c>). The <c>SIZ</c> marker is scanned to extract width, height,
///     component count, and bit depth; the codestream is then wrapped verbatim in a minimal
///     JP2 box structure (signature + <c>ftyp</c> + synthesised <c>jp2h</c> + <c>jp2c</c>) so it
///     carries the boxes PDF/A-2 requires. The codestream bytes are unchanged.
///   </item>
/// </list>
///
/// <para>No JPEG 2000 decode-to-raster is performed in this release —
/// <see cref="ImageDecodeMode.DecodeToRaster"/> throws <see cref="NotSupportedException"/>.</para>
///
/// <para><b>Colour space</b> (<c>/ColorSpace</c> of the image dictionary). ISO 32000-2, 7.4.9,
/// says a <c>ColorSpace</c> that is present replaces the colour specification in the JPEG 2000
/// data, so this loader writes one only where it is the same colour space.</para>
/// <list type="table">
///   <item><term>A bare codestream, or a JP2 file with no <c>jp2h</c> box</term><description>1, 3 or
///   4 channels give <c>DeviceGray</c>, <c>DeviceRGB</c> or <c>DeviceCMYK</c> and a <c>colr</c> box
///   naming that space. Any other channel count is refused.</description></item>
///   <item><term>A JP2 file with an enumerated <c>colr</c> of sRGB (16), greyscale (17) or CMYK
///   (12) among its colour specifications</term><description>the last enumerated value decides when
///   it is 16 (<c>DeviceRGB</c>) or 17 (<c>DeviceGray</c>); otherwise the channel count: 1 gives
///   <c>DeviceGray</c>, 4 gives <c>DeviceCMYK</c> and any other count gives
///   <c>DeviceRGB</c>.</description></item>
///   <item><term>A JP2 file with no <c>colr</c> box the loader can read</term><description>the
///   channel count chooses, as above.</description></item>
///   <item><term>A JP2 file with exactly one <c>colr</c> box, naming no device space: an ICC profile,
///   or an enumerated space such as sYCC (18)</term><description><c>ColorSpace</c> is left out, so the
///   colour specification in the file decides.</description></item>
///   <item><term>A JP2 file with two or more <c>colr</c> boxes, none naming a device
///   space</term><description>the channel count chooses, as above. Without the name, veraPDF 1.30.4
///   fails these files under PDF/A-2b, which it passes with it.</description></item>
///   <item><term>A JP2 file whose only colour specifications are enumerated colour space 19
///   (CIEJab)</term><description>refused, because ISO 32000-2, 7.4.9, excludes CIEJab and there is
///   nothing else to use.</description></item>
/// </list>
/// <para><b>A device name is written only for a channel count that fits it.</b> The <c>ihdr</c> box
/// of a JP2 file with a <c>jp2h</c> box gives the channel count, and ISO 32000-2, 7.4.9, says the
/// ordinary colour channels shall match the components of the colour space. A device name fits a
/// count equal to its components (1, 3 or 4) or one more, which the loader takes as one opacity
/// channel; the <c>cdef</c> box is not read. Where the name chosen above does not fit and a
/// <c>colr</c> box names CMYK, <c>DeviceCMYK</c> is written if the count fits that. Any other file is
/// refused with <see cref="InvalidDataException"/>, because the dictionary would describe samples
/// the data does not have. A file with a <c>pclr</c> or <c>cmap</c> box keeps the name, because a
/// palette changes what the channels are and those boxes are not read.</para>
/// An ICC profile is counted by the presence of a <c>colr</c> box of method 2 or 3; the profile is
/// not read or checked. Indexed colour spaces are not handled.
/// <para><b>A JP2 file whose <c>bpcc</c> box gives channels of different bit depths or signs, or
/// whose channel count is one above its device colour space (2 beside a greyscale <c>colr</c> box, 5
/// beside CMYK), is passed through.</b> ISO 32000-2, 7.4.9, lets the colour components differ in
/// bits per sample and counts only the ordinary colour channels against the colour space, and ISO
/// 19005-2, 6.2.8.3, allows neither. This loader neither refuses nor reports them. A
/// <c>VellumPdf.Layout</c> save reports each file whose channel count is not 1, 3 or 4, or whose
/// <c>bpcc</c> entries differ, under a PDF/A-2 claim as <c>LayoutDiagnosticCode.JpxImageNotAllowedByPdfA</c>, and
/// strict mode refuses it. A document built on this loader and <c>VellumPdf.Kernel</c> alone has no
/// such report. <b>Do not pass</b> such a file to a PDF/A document: 3.0 will refuse it where the
/// image is created, and #474 tracks the report from the loaders.</para>
/// </summary>
public static class JpxImageLoader
{
    // JP2 signature box: length(4) type(4) magic(4) = 12 bytes total.
    // Type bytes = 6A 50 20 20 ("jP  "), magic = 0D 0A 87 0A.
    private static ReadOnlySpan<byte> Jp2SignatureBoxType => [0x6A, 0x50, 0x20, 0x20];
    private static ReadOnlySpan<byte> Jp2Magic => [0x0D, 0x0A, 0x87, 0x0A];

    // JP2 box type codes (big-endian uint32 = 4 ASCII chars).
    private const uint BoxTypeJp2h = 0x6A703268; // "jp2h"
    private const uint BoxTypeFtyp = 0x66747970; // "ftyp"
    private const uint BoxTypeIhdr = 0x69686472; // "ihdr"
    private const uint BoxTypeColr = 0x636F6C72; // "colr"
    private const uint BoxTypeBpcc = 0x62706363; // "bpcc"
    private const uint BoxTypePclr = 0x70636C72; // "pclr" (palette)
    private const uint BoxTypeCmap = 0x636D6170; // "cmap" (component mapping)
    private const uint BoxTypeJp2c = 0x6A703263; // "jp2c" (contiguous codestream)

    // JPEG 2000 SOC marker (start of codestream).
    private const ushort MarkerSOC = 0xFF4F;
    // JPEG 2000 SIZ marker (image and tile size).
    private const ushort MarkerSIZ = 0xFF51;
    // Bit 15 of the SIZ marker's Rsiz field. That it marks a codestream using capabilities beyond
    // JPEG 2000 Part 1 is a reading of ISO/IEC 15444, which is not held in this repository, so the
    // meaning is not checked against the text. This bit is the only part of Rsiz the loader reads;
    // the other Rsiz values are not examined.
    private const int RsizPart2Bit = 0x8000;

    // colr enumColourspace values (ISO 15444-1 Table I.11).
    private const int ColrEnumSRgb = 16;
    private const int ColrEnumGreyscale = 17;
    private const int ColrEnumCmyk = 12;
    private const int ColrEnumCieJab = 19;

    /// <summary>
    /// Loads JPEG 2000 data using default options (passthrough, no raster decode).
    /// </summary>
    /// <param name="jpx">
    /// The JPEG 2000 data — either a JP2 box file or a raw codestream (<c>.j2k</c>/<c>.j2c</c>).
    /// Must be non-null and non-empty.
    /// </param>
    /// <returns>A <see cref="PdfImageXObject"/> with <c>/Filter /JPXDecode</c>.</returns>
    /// <exception cref="InvalidDataException">
    /// Thrown when the data is malformed, truncated, or its dimensions exceed
    /// <see cref="ImageLimits.MaxPixels"/>, or when the codestream's <c>Rsiz</c> has the Part 2
    /// capabilities bit (0x8000) set. Also for a bare codestream, or a JP2 file with no <c>jp2h</c>
    /// box, with a channel count other than 1, 3 or 4, for a JP2 file with a <c>jp2h</c> box whose
    /// channel count no device colour space fits (see the class summary), and for a JP2 file whose
    /// only colour specifications are enumerated colour space 19 (CIEJab).
    /// </exception>
    /// <remarks>
    /// <b>A channel count that no device colour space has is refused</b> for a bare codestream
    /// and for a JP2 file with no <c>jp2h</c> box, because the loader describes them to PDF with a
    /// <c>colr</c> box it writes, and ISO 32000-2, 7.4.9, says the colour channels shall match the
    /// components of the colour space. <b>A channel count that the device name does not fit is
    /// refused</b> for a JP2 file with a <c>jp2h</c> box too, as the class summary says. <b>A JP2 file whose only colour specification is CIEJab is
    /// refused</b>: neither a device name nor an absent <c>ColorSpace</c> would be valid for it. One
    /// that also has an ICC profile, or another enumerated space, is written with no
    /// <c>ColorSpace</c>. The class summary lists what is written for each colour specification.
    /// <para><b>A codestream that uses JPEG 2000 Part 2 capabilities is refused.</b> The call throws
    /// <see cref="InvalidDataException"/> naming the <c>Rsiz</c> value when bit 15 of the SIZ marker's
    /// <c>Rsiz</c> field is set, because ISO 32000-2, 7.4.9, limits the data of an image XObject to the
    /// JPX baseline set of features, and bit 15 marks capabilities
    /// beyond JPEG 2000 Part 1. That meaning comes from ISO/IEC 15444, which is not held here, so it is not
    /// checked against the text. The bit is read
    /// from a bare codestream and from the <c>jp2c</c> box of a JP2 file whose codestream starts with
    /// SOC and SIZ. This loader checks only that bit: the text that defines the baseline set is
    /// ISO/IEC 15444, which is not checked here, so a codestream that sets no Part 2 bit but still uses
    /// a feature outside the baseline set passes through. <b>Do not pass</b> a codestream you have not
    /// checked against the baseline set; this loader does not decode it.</para>
    /// </remarks>
    public static PdfImageXObject Load(byte[] jpx)
        => Load(jpx, ImageLoadOptions.Default);

    /// <summary>
    /// Loads JPEG 2000 data with explicit options.
    /// </summary>
    /// <param name="jpx">
    /// The JPEG 2000 data — either a JP2 box file or a raw codestream (<c>.j2k</c>/<c>.j2c</c>).
    /// Must be non-null and non-empty.
    /// </param>
    /// <param name="options">
    /// Controls decode behaviour. <see cref="ImageDecodeMode.Passthrough"/> (the default) embeds
    /// the codestream verbatim. <see cref="ImageDecodeMode.DecodeToRaster"/> is not yet implemented
    /// and throws <see cref="NotSupportedException"/>.
    /// </param>
    /// <returns>A <see cref="PdfImageXObject"/> with <c>/Filter /JPXDecode</c>.</returns>
    /// <exception cref="InvalidDataException">
    /// Thrown when the data is malformed, truncated, or its dimensions exceed
    /// <see cref="ImageLimits.MaxPixels"/>, or when the codestream's <c>Rsiz</c> has the Part 2
    /// capabilities bit (0x8000) set. Also for a bare codestream, or a JP2 file with no <c>jp2h</c>
    /// box, with a channel count other than 1, 3 or 4, for a JP2 file with a <c>jp2h</c> box whose
    /// channel count no device colour space fits (see the class summary), and for a JP2 file whose
    /// only colour specifications are enumerated colour space 19 (CIEJab).
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// Thrown when <paramref name="options"/> requests <see cref="ImageDecodeMode.DecodeToRaster"/>.
    /// Full JPEG 2000 decode (DWT + EBCOT + MQ arithmetic) is not yet supported; use
    /// <see cref="ImageDecodeMode.Passthrough"/> instead.
    /// </exception>
    /// <remarks>
    /// A codestream whose <c>Rsiz</c> has the Part 2 bit set is refused, as for
    /// <see cref="Load(byte[])"/>, which also says what is and is not checked.
    /// </remarks>
    public static PdfImageXObject Load(byte[] jpx, ImageLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(jpx);
        if (jpx.Length == 0)
            throw new ArgumentException("JPEG 2000 data must be non-empty.", nameof(jpx));
        ArgumentNullException.ThrowIfNull(options);

        if (options.DecodeMode == ImageDecodeMode.DecodeToRaster)
            throw new NotSupportedException(
                "JPEG 2000 decode-to-raster is not yet supported; use Passthrough.");

        return IsJp2BoxFile(jpx) ? LoadJp2(jpx) : LoadRawCodestream(jpx);
    }

    // ── Format detection ──────────────────────────────────────────────────────

    private static bool IsJp2BoxFile(byte[] data)
    {
        // Minimum: 4 (length) + 4 (type) + 4 (magic) = 12 bytes.
        // Signature box: length=0x0000000C, type="jP  " (6A 50 20 20), magic=0D 0A 87 0A.
        if (data.Length < 12)
            return false;
        // Check box type (bytes 4–7).
        if (!data.AsSpan(4, 4).SequenceEqual(Jp2SignatureBoxType))
            return false;
        // Check magic (bytes 8–11).
        if (!data.AsSpan(8, 4).SequenceEqual(Jp2Magic))
            return false;
        return true;
    }

    // ── Raw codestream path ───────────────────────────────────────────────────

    private static PdfImageXObject LoadRawCodestream(byte[] data)
    {
        if (data.Length < 2 || data[0] != 0xFF || data[1] != 0x4F)
            throw new InvalidDataException(
                "Not a JPEG 2000 file: missing SOC marker (FF4F) and not a JP2 box file.");

        var (width, height, components, bpc) = ParseSizFromCodestream(data, offset: 0);

        ImageLimits.ValidateDimensions("JPEG 2000", width, height);
        RefuseUnmatchableChannelCount(components);

        var enumCs = EnumCsForComponents(components);
        var cs = InferColorSpace(components, enumCs);

        // A bare codestream carries no JP2 boxes, so PDF/A-2 clause 6.2.8.3 — which reads the
        // colour-channel count and bit depth from the JP2 ihdr/colr boxes, not the SIZ marker —
        // would see 0/0. Wrap the codestream verbatim in a minimal JP2 so the image is
        // conformant. The codestream bytes are unchanged: lossless passthrough.
        var jp2 = BuildMinimalJp2(width, height, components, bpc, enumCs, MakeBox(BoxTypeJp2c, data));
        return new PdfImageXObject(width, height, jp2, PdfName.JPXDecode, cs, bpc);
    }

    // ── JP2 box file path ─────────────────────────────────────────────────────

    private static PdfImageXObject LoadJp2(byte[] data)
    {
        int width = 0, height = 0, nc = 0, bpc = 8;
        int? colrEnum = null;
        var colr = new ColrSurvey();
        // Box byte ranges captured for verbatim re-emission. The first occurrence of each
        // wins (a baseline JP2 has exactly one of each; capturing the first is correct for
        // the primary image in the unusual multi-codestream case).
        int jp2cBoxStart = -1, jp2cBoxTotal = -1, jp2cPayloadOffset = -1, jp2cPayloadLength = -1;
        int jp2hBoxStart = -1, jp2hBoxTotal = -1;
        int ftypBoxStart = -1, ftypBoxTotal = -1;

        var pos = 0;
        while (pos < data.Length)
        {
            var (boxType, boxPayloadOffset, boxPayloadLength, boxTotalLength) =
                ReadBox(data, pos);

            if (boxPayloadOffset < 0)
                break; // end-of-file sentinel (length=0 box consumed the rest)

            switch (boxType)
            {
                case BoxTypeFtyp:
                    if (ftypBoxStart < 0)
                    {
                        ftypBoxStart = pos;
                        ftypBoxTotal = boxTotalLength;
                    }
                    break;

                case BoxTypeJp2h:
                    if (jp2hBoxStart < 0)
                    {
                        jp2hBoxStart = pos;
                        jp2hBoxTotal = boxTotalLength;
                        ParseJp2Header(data, boxPayloadOffset, boxPayloadLength,
                            ref width, ref height, ref nc, ref bpc, ref colrEnum, colr);
                    }
                    break;

                case BoxTypeJp2c:
                    if (jp2cBoxStart < 0)
                    {
                        jp2cBoxStart = pos;
                        jp2cBoxTotal = boxTotalLength;
                        jp2cPayloadOffset = boxPayloadOffset;
                        jp2cPayloadLength = boxPayloadLength;
                    }
                    break;
            }

            pos += boxTotalLength;
        }

        if (jp2cBoxStart < 0)
            throw new InvalidDataException("JP2 file contains no contiguous codestream (jp2c) box.");

        // The dimensions normally come from jp2h, so the codestream's SIZ is not parsed. Read its
        // Rsiz where SOC and SIZ stand where they must, and leave a codestream that does not
        // alone: this loader has never examined the codestream behind a usable jp2h.
        if (TryReadRsiz(data, jp2cPayloadOffset, jp2cPayloadLength, out var jp2cRsiz))
            RefuseOutsideBaseline(jp2cRsiz);

        // If jp2h was missing or did not yield dimensions, parse from the codestream's SIZ.
        if (width == 0 || height == 0)
        {
            if (jp2cPayloadLength < 2 || data[jp2cPayloadOffset] != 0xFF || data[jp2cPayloadOffset + 1] != 0x4F)
                throw new InvalidDataException(
                    "jp2c codestream is missing the SOC marker (FF4F).");
            var (w, h, c, b) = ParseSizFromCodestream(data, jp2cPayloadOffset);
            width = w;
            height = h;
            nc = c;
            bpc = b;
        }

        ImageLimits.ValidateDimensions("JPEG 2000 (JP2)", width, height);

        var cs = ColorSpaceOf(nc, colrEnum, colr);
        var jp2cBox = data[jp2cBoxStart..(jp2cBoxStart + jp2cBoxTotal)];

        byte[] jp2;
        if (jp2hBoxStart >= 0)
        {
            // Preserve the colour/geometry-defining jp2h superbox and the codestream verbatim;
            // emit a minimal conformant JP2 (signature + ftyp + jp2h + jp2c), dropping only
            // ancillary top-level metadata boxes (xml/uuid/…). Keeps the image PDF/A-2 conformant
            // (clause 6.2.8.3 reads these boxes) and lossless, while never increasing the embedded
            // size versus the source. Box order is normalised to the JP2-required sequence.
            var ftyp = ftypBoxStart >= 0
                ? data[ftypBoxStart..(ftypBoxStart + ftypBoxTotal)]
                : DefaultFtypBox();
            var jp2h = data[jp2hBoxStart..(jp2hBoxStart + jp2hBoxTotal)];
            jp2 = Concat(Jp2SignatureBoxBytes, ftyp, jp2h, jp2cBox);
        }
        else
        {
            // jp2h absent (malformed source): synthesise one from the SIZ-derived geometry so the
            // result is still conformant. Its colr box names a device space, as for a bare codestream.
            RefuseUnmatchableChannelCount(nc);
            jp2 = BuildMinimalJp2(width, height, nc, bpc, colrEnum ?? EnumCsForComponents(nc), jp2cBox);
        }

        // What the loader passes through but PDF/A-2 6.2.8.3 does not allow is recorded for the Layout
        // package, which reports it under a PDF/A claim; the Kernel writes the image either way.
        return new PdfImageXObject(width, height, jp2, PdfName.JPXDecode, cs, bpc)
        {
            Jp2ChannelCount = nc,
            Jp2DepthsDiffer = colr.DepthsDiffer,
        };
    }

    // ── Box reading ───────────────────────────────────────────────────────────

    /// <summary>
    /// Reads one JP2 box header at <paramref name="pos"/> in <paramref name="data"/>.
    /// Returns (boxType, payloadOffset, payloadLength, totalBoxLength).
    /// When payloadOffset is -1 the caller must stop (EOF box consumed).
    /// </summary>
    private static (uint boxType, int boxPayloadOffset, int boxPayloadLength, int boxTotalLength)
        ReadBox(byte[] data, int pos)
    {
        // Every box: 4-byte length + 4-byte type = 8-byte header minimum.
        if (pos + 8 > data.Length)
            throw new InvalidDataException(
                $"JP2 box at offset {pos} is truncated (need 8 bytes for header).");

        var rawLength = ReadUInt32Be(data, pos);
        var boxType = ReadUInt32Be(data, pos + 4);

        long payloadOffset;
        long totalBoxLength;

        if (rawLength == 1)
        {
            // XLBox: 8-byte extended length follows the 8-byte header.
            if (pos + 16 > data.Length)
                throw new InvalidDataException(
                    $"JP2 box at offset {pos} uses XLBox but is truncated (need 16 bytes for header).");
            var xlBox = ReadUInt64Be(data, pos + 8);
            if (xlBox < 16)
                throw new InvalidDataException(
                    $"JP2 XLBox at offset {pos} contains invalid length {xlBox}.");
            totalBoxLength = (long)xlBox;
            payloadOffset = pos + 16;
        }
        else if (rawLength == 0)
        {
            // Length == 0: this box extends to the end of the file.
            totalBoxLength = data.Length - pos;
            payloadOffset = pos + 8;
        }
        else
        {
            if (rawLength < 8)
                throw new InvalidDataException(
                    $"JP2 box at offset {pos} has invalid length {rawLength} (< 8).");
            totalBoxLength = rawLength;
            payloadOffset = pos + 8;
        }

        var payloadLength = totalBoxLength - (payloadOffset - pos);

        // Bounds-check: box must not extend beyond the buffer.
        if (payloadOffset + payloadLength > data.Length)
            throw new InvalidDataException(
                $"JP2 box at offset {pos} (type 0x{boxType:X8}) claims length {totalBoxLength}" +
                $" which exceeds the buffer ({data.Length} bytes).");

        if (payloadLength < 0)
            throw new InvalidDataException(
                $"JP2 box at offset {pos} has a negative computed payload length.");

        if (rawLength == 0)
        {
            // The box consumed the rest of the file; signal EOF to the caller.
            return (boxType, (int)payloadOffset, (int)payloadLength, (int)totalBoxLength);
        }

        return (boxType, (int)payloadOffset, (int)payloadLength, (int)totalBoxLength);
    }

    // ── JP2 header (jp2h) superbox ────────────────────────────────────────────

    private static void ParseJp2Header(
        byte[] data, int offset, int length,
        ref int width, ref int height, ref int nc, ref int bpc, ref int? colrEnum, ColrSurvey colr)
    {
        var end = offset + length;
        var pos = offset;

        while (pos < end)
        {
            if (pos + 8 > end)
                break; // truncated sub-box — stop gracefully

            var rawLength = ReadUInt32Be(data, pos);
            var subType = ReadUInt32Be(data, pos + 4);

            long subTotal;
            int subPayloadOffset;

            if (rawLength == 1)
            {
                if (pos + 16 > end)
                    throw new InvalidDataException("JP2 jp2h sub-box uses XLBox but is truncated.");
                var xl = ReadUInt64Be(data, pos + 8);
                if (xl < 16)
                    throw new InvalidDataException("JP2 jp2h sub-box XLBox value is invalid.");
                subTotal = (long)xl;
                subPayloadOffset = pos + 16;
            }
            else if (rawLength == 0)
            {
                subTotal = end - pos;
                subPayloadOffset = pos + 8;
            }
            else
            {
                if (rawLength < 8)
                    throw new InvalidDataException(
                        $"JP2 jp2h sub-box at offset {pos} has invalid length {rawLength}.");
                subTotal = rawLength;
                subPayloadOffset = pos + 8;
            }

            var subPayloadLength = (int)(subTotal - (subPayloadOffset - pos));
            if (subPayloadOffset + subPayloadLength > data.Length)
                throw new InvalidDataException(
                    $"JP2 jp2h sub-box at offset {pos} (type 0x{subType:X8}) exceeds buffer.");

            switch (subType)
            {
                case BoxTypeIhdr:
                    ParseIhdr(data, subPayloadOffset, subPayloadLength,
                        ref height, ref width, ref nc, ref bpc);
                    break;

                case BoxTypeColr:
                    TryParseColr(data, subPayloadOffset, subPayloadLength, ref colrEnum, colr);
                    break;

                case BoxTypeBpcc:
                    // One byte per channel: the depth less one, and the sign in the top bit.
                    for (var i = 1; i < subPayloadLength; i++)
                        if (data[subPayloadOffset + i] != data[subPayloadOffset])
                            colr.DepthsDiffer = true;
                    break;

                case BoxTypePclr:
                case BoxTypeCmap:
                    // A palette turns the stored channels into colour channels, so the ihdr channel count
                    // no longer says how many colour channels there are. These boxes are not read.
                    colr.HasPalette = true;
                    break;
            }

            pos += (int)subTotal;
        }
    }

    // ihdr payload: Height(4) Width(4) NC(2) BPC(1) C(1) UnkC(1) IPR(1) = 14 bytes minimum.
    private static void ParseIhdr(
        byte[] data, int offset, int length,
        ref int height, ref int width, ref int nc, ref int bpc)
    {
        if (length < 14)
            throw new InvalidDataException(
                $"JP2 ihdr box payload is too short ({length} bytes; need 14).");

        height = (int)ReadUInt32Be(data, offset);
        width = (int)ReadUInt32Be(data, offset + 4);
        nc = ReadUInt16Be(data, offset + 8);
        var bpcRaw = data[offset + 10];
        // BPC = 0xFF means components have different bit depths; treat as 8.
        bpc = bpcRaw == 0xFF ? 8 : (bpcRaw & 0x7F) + 1;
    }

    // colr payload: METH(1) PREC(1) APPROX(1) [EnumCS(4) if METH=1] [ICCProfile if METH=2].
    private static void TryParseColr(byte[] data, int offset, int length, ref int? colrEnum, ColrSurvey colr)
    {
        colr.Boxes++;
        if (length < 3)
            return; // malformed but non-fatal for colour space purposes

        var meth = data[offset];
        if (meth == 1 && length >= 7)
        {
            // Enumerated colour space method: 4-byte enum value follows METH/PREC/APPROX.
            colrEnum = (int)ReadUInt32Be(data, offset + 3);
            colr.Enumerated.Add(colrEnum.Value);
        }
        else if (meth is 2 or 3)
        {
            // METH 2 and 3 carry an ICC profile. The profile is not read or checked, only its presence.
            colr.HasIccProfile = true;
        }
    }

    // What the jp2h box of a JP2 file holds: the number of colr boxes, every enumerated colour space in
    // file order, whether any box carries an ICC profile, whether there is a palette, and whether the bpcc
    // depths differ. colrEnum above keeps the last enumerated value, as it always has.
    private sealed class ColrSurvey
    {
        public int Boxes { get; set; }
        public List<int> Enumerated { get; } = [];
        public bool HasIccProfile { get; set; }
        public bool HasPalette { get; set; }
        public bool DepthsDiffer { get; set; }
    }

    // ── SIZ marker parsing ────────────────────────────────────────────────────

    /// <summary>
    /// Scans forward from <paramref name="offset"/> (which must point at an SOC marker FF4F)
    /// to find the SIZ marker (FF51) and parses width, height, component count, and bit depth.
    /// </summary>
    private static (int width, int height, int components, int bpc)
        ParseSizFromCodestream(byte[] data, int offset)
    {
        // SIZ must immediately follow SOC in a valid JPEG 2000 main header.
        // We scan the main header markers (allowing optional SOT before SIZ won't occur in
        // well-formed streams but we stop at any tile-part or EOC).
        var pos = offset + 2; // skip SOC
        while (pos + 1 < data.Length)
        {
            if (data[pos] != 0xFF)
                throw new InvalidDataException(
                    $"JPEG 2000 codestream: expected marker (0xFF) at offset {pos}, got 0x{data[pos]:X2}.");

            var marker = (ushort)((data[pos] << 8) | data[pos + 1]);
            pos += 2;

            if (marker == MarkerSIZ)
                return ParseSiz(data, pos);

            // Every main-header marker (except SOC and EOC) carries a 2-byte segment length.
            if (pos + 1 >= data.Length)
                throw new InvalidDataException(
                    "JPEG 2000 codestream is truncated reading marker segment length.");

            var segLen = ReadUInt16Be(data, pos);
            if (segLen < 2)
                throw new InvalidDataException(
                    $"JPEG 2000 codestream: invalid marker segment length {segLen} at offset {pos}.");

            pos += segLen;
        }

        throw new InvalidDataException("JPEG 2000 codestream: SIZ marker not found.");
    }

    private static void RefuseOutsideBaseline(int rsiz)
    {
        if ((rsiz & RsizPart2Bit) != 0)
            throw new InvalidDataException(
                $"JPEG 2000 codestream: Rsiz 0x{rsiz:X4} has the Part 2 capabilities bit (0x8000) set. " +
                "A PDF image XObject is limited to the JPX baseline set of features (ISO 32000-2, 7.4.9).");
    }

    // Reads Rsiz when the codestream at offset is SOC followed at once by a SIZ segment long enough
    // to hold it; false when it is not, so the caller leaves such a codestream unexamined.
    private static bool TryReadRsiz(byte[] data, int offset, int length, out int rsiz)
    {
        rsiz = 0;
        // SOC(2) SIZ(2) Lsiz(2) Rsiz(2)
        if (length < 8 || data[offset] != 0xFF || data[offset + 1] != 0x4F ||
            data[offset + 2] != 0xFF || data[offset + 3] != 0x51)
            return false;
        rsiz = ReadUInt16Be(data, offset + 6);
        return true;
    }

    /// <summary>
    /// Parses the SIZ marker segment payload at <paramref name="pos"/>
    /// (i.e. <paramref name="pos"/> points to the 2-byte Lsiz length field).
    /// </summary>
    private static (int width, int height, int components, int bpc) ParseSiz(byte[] data, int pos)
    {
        // SIZ payload layout (ISO 15444-1 §A.5.1):
        //   Lsiz(2) Rsiz(2) Xsiz(4) Ysiz(4) XOsiz(4) YOsiz(4) XTsiz(4) YTsiz(4)
        //   XTOsiz(4) YTOsiz(4) Csiz(2) [per-component Ssiz(1) XRsiz(1) YRsiz(1)] ...
        // Minimum bytes needed to read through Csiz: 2+2+4+4+4+4+4+4+4+4+2 = 38 bytes.
        const int MinSizLength = 38;

        if (pos + 1 >= data.Length)
            throw new InvalidDataException(
                "JPEG 2000 SIZ marker: truncated (cannot read Lsiz).");

        var lsiz = ReadUInt16Be(data, pos);
        if (lsiz < MinSizLength)
            throw new InvalidDataException(
                $"JPEG 2000 SIZ marker: Lsiz={lsiz} is below the minimum {MinSizLength}.");

        // Bound the segment against the buffer.
        if (pos + lsiz > data.Length)
            throw new InvalidDataException(
                $"JPEG 2000 SIZ marker segment claims Lsiz={lsiz} but only {data.Length - pos} bytes remain.");

        // Field offsets relative to pos (the Lsiz field):
        //   +0 Lsiz(2), +2 Rsiz(2), +4 Xsiz(4), +8 Ysiz(4), +12 XOsiz(4), +16 YOsiz(4)
        //   +20 XTsiz(4), +24 YTsiz(4), +28 XTOsiz(4), +32 YTOsiz(4), +36 Csiz(2)
        RefuseOutsideBaseline(ReadUInt16Be(data, pos + 2));

        var xsiz = (int)ReadUInt32Be(data, pos + 4);
        var ysiz = (int)ReadUInt32Be(data, pos + 8);
        var xosiz = (int)ReadUInt32Be(data, pos + 12);
        var yosiz = (int)ReadUInt32Be(data, pos + 16);
        var csiz = ReadUInt16Be(data, pos + 36);

        var width = xsiz - xosiz;
        var height = ysiz - yosiz;

        if (width <= 0 || height <= 0)
            throw new InvalidDataException(
                $"JPEG 2000 SIZ: computed dimensions {width}×{height} are invalid " +
                $"(Xsiz={xsiz}, XOsiz={xosiz}, Ysiz={ysiz}, YOsiz={yosiz}).");

        if (csiz < 1 || csiz > 16384)
            throw new InvalidDataException(
                $"JPEG 2000 SIZ: Csiz={csiz} is out of range.");

        // Per-component Ssiz: 1 byte each at pos+38, pos+41, … (+3 per component: Ssiz YRsiz YRsiz).
        // We only need the first component's Ssiz for the BitsPerComponent value.
        var ssizOffset = pos + 38;
        if (ssizOffset >= data.Length)
            throw new InvalidDataException(
                "JPEG 2000 SIZ: truncated before first component descriptor.");

        var ssiz0 = data[ssizOffset];
        // Ssiz high bit = 1 indicates signed component; bit depth = (Ssiz & 0x7F) + 1.
        var bpc = (ssiz0 & 0x7F) + 1;

        return (width, height, csiz, bpc);
    }

    // ── Colour space inference ────────────────────────────────────────────────

    // The /ColorSpace of an image from a JP2 file, or null to leave it out so the colour specification
    // in the JPEG 2000 data decides (ISO 32000-2, 7.4.9: a ColorSpace that is present replaces that
    // specification, and its component count has to match the ordinary colour channels).
    //   - A device space among the enumerated ones (12, 16, 17): the name this loader has always chosen,
    //     from the last enumerated value or the channel count.
    //   - Only CIEJab (19) and no ICC profile: refused, since neither a name nor the colr box gives a
    //     colour space a PDF file may use.
    //   - Exactly one colr box, naming no device space (an ICC profile, or an enumerated space such as
    //     sYCC): left out. A device name would make a reader take the samples as device samples.
    //   - Two or more colr boxes and none a device space, or no colr box that can be read: the name this
    //     loader has always chosen, from the channel count. veraPDF 1.30.4 passes such a file under
    //     PDF/A-2b with the name and fails it, on 6.2.8.3-2 and 6.2.8.3-3, without it, because none of
    //     the boxes has an APPROX of 1.
    // A name is written only where the channel count fits it; see FitChannels.
    private static ImageColorSpace? ColorSpaceOf(int components, int? colrEnum, ColrSurvey colr)
    {
        if (colr.Enumerated.Exists(e => e is ColrEnumCmyk or ColrEnumSRgb or ColrEnumGreyscale))
            return FitChannels(InferColorSpace(components, colrEnum), components, colr,
                colr.Enumerated.Contains(ColrEnumCmyk));
        if (colr.Enumerated.Count > 0 && !colr.HasIccProfile && colr.Enumerated.TrueForAll(e => e == ColrEnumCieJab))
            throw new InvalidDataException(
                "JP2 file: its only colour specification is enumerated colour space 19 (CIEJab), which " +
                "a PDF image XObject may not use (ISO 32000-2, 7.4.9), and it has no ICC profile.");
        if (colr.Boxes == 1 && (colr.HasIccProfile || colr.Enumerated.Count == 1))
            return null;
        return FitChannels(InferColorSpace(components, colrEnum), components, colr, false);
    }

    // The number of ordinary colour channels a device space takes (ISO 32000-2, 7.4.9), plus the one
    // opacity channel a file may add. A name that does not fit is replaced by DeviceCMYK where a colr box
    // names CMYK and the count fits that; otherwise the file is refused, because the dictionary would
    // describe samples the data does not have. A palette (pclr or cmap box) changes what the channels
    // are, and those boxes are not read, so a file that has one keeps the name.
    private static ImageColorSpace FitChannels(ImageColorSpace named, int components, ColrSurvey colr, bool cmykBox)
    {
        if (colr.HasPalette || Fits(named, components))
            return named;
        if (cmykBox && Fits(ImageColorSpace.DeviceCmyk, components))
            return ImageColorSpace.DeviceCmyk;
        throw new InvalidDataException(
            $"JP2 file: its ihdr box has {components} channels, which {named} does not take. A device colour " +
            "space takes its own component count, or one more for an opacity channel, and the colour channels " +
            "shall match the components of the colour space (ISO 32000-2, 7.4.9).");
    }

    private static bool Fits(ImageColorSpace cs, int channels)
    {
        var own = cs switch { ImageColorSpace.DeviceGray => 1, ImageColorSpace.DeviceCmyk => 4, _ => 3 };
        return channels == own || channels == own + 1;
    }

    // A bare codestream, or a JP2 file with no jp2h box, is described to PDF by a colr box this loader
    // writes, which names sRGB, greyscale or CMYK from the channel count. Two channels, or five or
    // more, have no such space.
    private static void RefuseUnmatchableChannelCount(int components)
    {
        if (components is not (1 or 3 or 4))
            throw new InvalidDataException(
                $"JPEG 2000 data has {components} channels and no colour specification of its own: " +
                "only 1 (greyscale), 3 (sRGB) or 4 (CMYK) channels can be described as a PDF colour " +
                "space (ISO 32000-2, 7.4.9).");
    }

    private static ImageColorSpace InferColorSpace(int components, int? colrEnum)
    {
        // Prefer enumerated colour space from the colr box when available.
        if (colrEnum.HasValue)
        {
            return colrEnum.Value switch
            {
                ColrEnumSRgb => ImageColorSpace.DeviceRgb,
                ColrEnumGreyscale => ImageColorSpace.DeviceGray,
                _ => FallbackFromComponents(components),
            };
        }

        return FallbackFromComponents(components);
    }

    private static ImageColorSpace FallbackFromComponents(int components) => components switch
    {
        1 => ImageColorSpace.DeviceGray,
        4 => ImageColorSpace.DeviceCmyk,
        _ => ImageColorSpace.DeviceRgb,
    };

    // ── Minimal JP2 construction (PDF/A-2 clause 6.2.8.3 conformance) ──────────

    // The fixed 12-byte JP2 signature box: LBox=0x0000000C, TBox="jP  ", magic 0D 0A 87 0A.
    private static readonly byte[] Jp2SignatureBoxBytes =
        [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    /// <summary>
    /// Builds a complete minimal JP2 file (signature + ftyp + jp2h{ihdr,colr} + the supplied
    /// jp2c box) from synthesised geometry/colour. Used for raw codestreams and for JP2 sources
    /// that lack a usable jp2h box. The jp2c box (and the codestream it carries) is verbatim.
    /// </summary>
    private static byte[] BuildMinimalJp2(int width, int height, int nc, int bpc, int enumCs, byte[] jp2cBox)
    {
        var jp2h = MakeBox(BoxTypeJp2h, Concat(MakeIhdrBox(width, height, nc, bpc), MakeColrBox(enumCs)));
        return Concat(Jp2SignatureBoxBytes, DefaultFtypBox(), jp2h, jp2cBox);
    }

    // ftyp box with brand "jp2 ", minor version 0, and a single compatible brand "jp2 ".
    private static byte[] DefaultFtypBox()
    {
        ReadOnlySpan<byte> payload =
        [
            0x6A, 0x70, 0x32, 0x20, // brand "jp2 "
            0x00, 0x00, 0x00, 0x00, // minor version
            0x6A, 0x70, 0x32, 0x20, // compatible brand "jp2 "
        ];
        return MakeBox(BoxTypeFtyp, payload);
    }

    // ihdr payload (ISO 15444-1): Height(4) Width(4) NC(2) BPC(1) C(1) UnkC(1) IPR(1) = 14 bytes.
    private static byte[] MakeIhdrBox(int width, int height, int nc, int bpc)
    {
        Span<byte> payload = stackalloc byte[14];
        WriteUInt32Be(payload, 0, (uint)height);
        WriteUInt32Be(payload, 4, (uint)width);
        WriteUInt16Be(payload, 8, (ushort)nc);
        payload[10] = (byte)((bpc - 1) & 0x7F); // BPC: unsigned, uniform bit depth across channels
        payload[11] = 0x07;                     // C: wavelet (JPEG 2000) compression
        payload[12] = 0x00;                     // UnkC: colourspace is known
        payload[13] = 0x00;                     // IPR: no intellectual-property rights box
        return MakeBox(BoxTypeIhdr, payload);
    }

    // colr payload (METH=1 enumerated): METH(1) PREC(1) APPROX(1) EnumCS(4) = 7 bytes.
    private static byte[] MakeColrBox(int enumCs)
    {
        Span<byte> payload = stackalloc byte[7];
        payload[0] = 0x01; // METH = enumerated colour space (valid per clause 6.2.8.3-3)
        payload[1] = 0x00; // PREC
        payload[2] = 0x00; // APPROX
        WriteUInt32Be(payload, 3, (uint)enumCs);
        return MakeBox(BoxTypeColr, payload);
    }

    // Maps a component count to a JP2 enumerated colour space (ISO 15444-1 Table I.11;
    // CMYK=12 is permitted in PDF per ISO 32000 §7.4.9). CIEJab (19) is never produced.
    private static int EnumCsForComponents(int nc) => nc switch
    {
        1 => ColrEnumGreyscale, // 17
        4 => 12,                // CMYK
        _ => ColrEnumSRgb,      // 16 (sRGB); also the safe default for 3 components
    };

    // Builds a JP2 box: LBox(4) TBox(4) payload.
    private static byte[] MakeBox(uint type, ReadOnlySpan<byte> payload)
    {
        var box = new byte[8 + payload.Length];
        WriteUInt32Be(box, 0, (uint)box.Length);
        WriteUInt32Be(box, 4, type);
        payload.CopyTo(box.AsSpan(8));
        return box;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var total = 0;
        foreach (var p in parts)
            total += p.Length;
        var result = new byte[total];
        var offset = 0;
        foreach (var p in parts)
        {
            p.CopyTo(result.AsSpan(offset));
            offset += p.Length;
        }
        return result;
    }

    private static void WriteUInt32Be(Span<byte> buf, int offset, uint v)
    {
        buf[offset] = (byte)(v >> 24);
        buf[offset + 1] = (byte)(v >> 16);
        buf[offset + 2] = (byte)(v >> 8);
        buf[offset + 3] = (byte)v;
    }

    private static void WriteUInt16Be(Span<byte> buf, int offset, ushort v)
    {
        buf[offset] = (byte)(v >> 8);
        buf[offset + 1] = (byte)v;
    }

    // ── Binary helpers ────────────────────────────────────────────────────────

    private static uint ReadUInt32Be(byte[] data, int offset)
        => ((uint)data[offset] << 24) |
           ((uint)data[offset + 1] << 16) |
           ((uint)data[offset + 2] << 8) |
           data[offset + 3];

    private static ulong ReadUInt64Be(byte[] data, int offset)
        => ((ulong)data[offset] << 56) |
           ((ulong)data[offset + 1] << 48) |
           ((ulong)data[offset + 2] << 40) |
           ((ulong)data[offset + 3] << 32) |
           ((ulong)data[offset + 4] << 24) |
           ((ulong)data[offset + 5] << 16) |
           ((ulong)data[offset + 6] << 8) |
           data[offset + 7];

    private static ushort ReadUInt16Be(byte[] data, int offset)
        => (ushort)((data[offset] << 8) | data[offset + 1]);
}
