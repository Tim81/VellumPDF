// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Images;

/// <summary>
/// Decodes a baseline TIFF 6.0 file and produces an Image XObject.
///
/// Supported:
///   • Byte order: II (little-endian) and MM (big-endian).
///   • Compression: 1 (None/Uncompressed), 2 (CCITT Modified Huffman 1D — single strip,
///     CCITTFaxDecode passthrough or raster decode), 3 (CCITT Group 3 T.4 — single strip,
///     CCITTFaxDecode passthrough or raster decode), 4 (CCITT Group 4 / T.6 — single strip,
///     CCITTFaxDecode passthrough), 5 (LZW), 7 (new-style JPEG — single strip,
///     DCTDecode passthrough for any photometric including YCbCr (6)), and 32773 (PackBits RLE).
///   • Photometric: 0 (WhiteIsZero greyscale — inverted), 1 (BlackIsZero greyscale),
///     2 (RGB), 3 (Palette/Indexed — ColorMap expanded to DeviceRGB).
///     Compression=7 (new-style JPEG) additionally accepts photometric 6 (YCbCr) and
///     any other value — the TIFF photometric is not consulted for that path because the
///     JPEG datastream is embedded verbatim as DCTDecode and the PDF viewer handles
///     colour-space interpretation via the JPEG SOF component count.
///   • BitsPerSample: 8 (all photometrics) and 16 (greyscale and RGB only).
///     CCITT Group 4 uses BitsPerSample=1 (bilevel), handled before the 8/16 gate.
///     CCITT Group 3 (Compression 2 and 3) also uses BitsPerSample=1, handled before the gate.
///     Compression=7 (new-style JPEG) is also dispatched before the 8/16 gate.
///   • SamplesPerPixel: 1 (grey/palette), 3 (RGB), 4 (RGB+alpha → /SMask).
///   • PlanarConfiguration: 1 (chunky) and 2 (planar — reassembled to chunky).
///   • Multiple strips (StripOffsets / StripByteCounts / RowsPerStrip).
///   • Horizontal differencing predictor (Predictor=2) for 8-bit and 16-bit samples.
///   • 16-bit bit-depth: honour ImageLoadOptions.BitDepth (Preserve=16bpc; ReduceToEight=8bpc).
///   • FillOrder tag (266): FillOrder=2 (LSB-first) bytes are bit-reversed to MSB-first
///     before passthrough so the CCITTFaxDecode filter receives standard bit order.
///
/// Rejected (throws NotSupportedException):
///   • Compression 2 and 3 (CCITT Group 3) with more than one strip.
///   • Compression 6 (old-style JPEG) — not implemented.
///   • Compression 4 (CCITT Group 4) with more than one strip.
///   • BitsPerSample other than 8 or 16 (for non-CCITT, non-JPEG images); BitsPerSample=16 with palette photometric.
///   • Compression 7 (new-style JPEG) with more than one strip.
///   • Predictor=2 + BitsPerSample=16 is supported; other Predictor values are rejected.
///   • Unsupported photometric values (for raw-pixel decode paths: None, PackBits, LZW).
///
/// Throws InvalidDataException on truncated or structurally invalid data.
/// </summary>
public static class TiffImageLoader
{
    // IFD entry type sizes in bytes
    private static readonly int[] TypeSizes = [0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8];

    // Well-known TIFF tags
    private const ushort TagImageWidth = 256;
    private const ushort TagImageLength = 257;
    private const ushort TagBitsPerSample = 258;
    private const ushort TagCompression = 259;
    private const ushort TagPhotometricInterpretation = 262;
    private const ushort TagStripOffsets = 273;
    private const ushort TagSamplesPerPixel = 277;
    private const ushort TagRowsPerStrip = 278;
    private const ushort TagStripByteCounts = 279;
    private const ushort TagPlanarConfiguration = 284;
    private const ushort TagPredictor = 317;
    private const ushort TagColorMap = 320;
    private const ushort TagFillOrder = 266;
    private const ushort TagT4Options = 292;
    private const ushort TagExtraSamples = 338;

    // Compression constants
    private const int CompressionNone = 1;
    private const int CompressionCcittG3Variants1D = 2;
    private const int CompressionCcittG3Mixed = 3;
    private const int CompressionCcittG4 = 4;
    private const int CompressionLzw = 5;
    private const int CompressionJpegOldStyle = 6;
    private const int CompressionJpegNewStyle = 7;
    private const int CompressionPackBits = 32773;

    // 256-entry bit-reversal lookup: BitReverse[b] gives the byte with all bits of b reversed.
    // Built once via a static initializer; MSB→LSB order reversal (FillOrder 2 → FillOrder 1).
    private static readonly byte[] BitReverse = BuildBitReverseLookup();

    private static byte[] BuildBitReverseLookup()
    {
        var table = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            var b = (byte)i;
            b = (byte)(((b & 0xF0) >> 4) | ((b & 0x0F) << 4));
            b = (byte)(((b & 0xCC) >> 2) | ((b & 0x33) << 2));
            b = (byte)(((b & 0xAA) >> 1) | ((b & 0x55) << 1));
            table[i] = b;
        }
        return table;
    }

    /// <summary>Decodes baseline TIFF file bytes into a FlateDecode Image XObject.</summary>
    /// <exception cref="InvalidDataException">
    /// The bytes are not a TIFF file, or the directory they carry does not describe an image this
    /// loader will read: truncated, a pixel count above the safety limit, a required tag missing,
    /// a <c>ColorMap</c> it cannot use, or tags that disagree with each other.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The file is a well-formed TIFF using a baseline or extension feature this loader does not
    /// read, such as old-style JPEG compression, a bit depth other than 8 or 16, or an
    /// unsupported photometric interpretation.
    /// </exception>
    /// <remarks>
    /// Treat the input as untrusted. A malformed file raises
    /// <see cref="InvalidDataException"/>. A well-formed file whose compression, bit depth
    /// or photometric interpretation this loader does not read raises
    /// <see cref="NotSupportedException"/>. Neither type derives from the other. TIFF admits
    /// far more variants than this loader reads, so expect it to refuse files other software
    /// opens.
    /// <para>Attention: refusal is not the only outcome, and the quiet one is worse. A tag
    /// this loader does not read is neither honoured nor refused, so the file loads and what
    /// comes back is a different image, with nothing reported. <c>Orientation</c> is ignored,
    /// so a rotated or flipped source arrives in storage order. Only the first IFD is walked,
    /// so later pages are absent. Read the directory yourself if you did not produce the
    /// file.</para>
    /// <para><c>ExtraSamples</c> is read for one decision: the value 1 (associated alpha, colour
    /// samples already multiplied by alpha) writes <c>/Matte [0 0 0]</c> on the soft mask, the
    /// black matte that formula implies, and leaves the samples as they are. Any other value, or
    /// none, writes the soft mask with no <c>Matte</c>, as a straight alpha. A 4-sample RGB file
    /// whose alpha is 255 everywhere has no soft mask and so no <c>Matte</c>. <b>Do not pass</b> a file
    /// whose <c>ExtraSamples</c> is 1 and whose colour sample exceeds its alpha, such as 200 beside 100:
    /// TIFF 6.0 stores the colour multiplied by alpha, so no colour exceeds it. The loader writes such
    /// samples as they are, without clamping them, so the matte formula gives a colour above its range
    /// and a reader clamps or not as it chooses; 3.0 will refuse the file.</para>
    /// <para>A <c>ColorMap</c> the loader cannot use is refused with
    /// <see cref="InvalidDataException"/>. The tag is read whenever the directory carries it, under
    /// every compression, so a negative offset on a tag with a nonzero count and an offset that
    /// puts the map past the end of the file are refused under all of them. The map is expanded
    /// only under Compression 1, 5 and 32773, the three that expand a palette, so an empty map on
    /// a palette photometric is refused only there; under Compression 2, 3, 4 and 7 the same file
    /// loads. A tag with a count of zero and a negative offset loads unless the empty map is
    /// refused as above (#512, #534). A directory offset or a scalar tag's value offset within a
    /// few bytes of <see cref="int.MaxValue"/> is refused with
    /// <see cref="InvalidDataException"/>.</para>
    /// <para><see langword="null"/> is not checked. It raises
    /// <see cref="NullReferenceException"/>, not <see cref="ArgumentNullException"/>, so a caller
    /// guarding on the documented type will not catch it. You have to reject null yourself. A
    /// later major version will check it.</para>
    /// <para>One size limit applies: a declared pixel count above <b>100,000,000</b> is refused.
    /// Neither edge is limited on its own, so 2,000,000 by 1 is accepted and 10,001 by 10,001 is
    /// not. The limit is internal and has no public setting. For uncompressed strips the strip
    /// list is checked against the file before the raster is allocated, so a header cannot cost
    /// more than the file carries. Compressed strips are not pre-checked, because a PackBits or
    /// LZW stream decodes to more bytes than it occupies: a short LZW strip under a large header
    /// allocates memory sized from the header before it is refused, and a PackBits strip that
    /// decodes to less than the image needs loads with the rest zero-filled (#536).</para>
    /// <para>A strip compressed with new-style JPEG (Compression 7) is read by
    /// <see cref="JpegImageLoader"/>, so it is refused with <see cref="InvalidDataException"/> for
    /// the frame type, precision or component count that loader refuses.</para>
    /// <para>The limit is not checked for a JPEG strip. A strip compressed with new-style JPEG
    /// (Compression 7) is handed to <see cref="JpegImageLoader.Load(byte[])"/> and passed through
    /// as DCTDecode data, so the returned size is the one in the JPEG frame header. It is checked
    /// neither against the limit nor against the directory's <c>ImageWidth</c> and
    /// <c>ImageLength</c>: an 8 by 8 directory over a strip declaring 65535 by 65535 returns
    /// 65535 by 65535, and over a 16 by 16 strip it returns 16 by 16, with the directory's size
    /// dropped and nothing reported. No raster is allocated.</para>
    /// <para>Do not pass a JPEG-compressed TIFF whose strip is larger than 100,000,000 pixels, or
    /// whose size disagrees with its <c>ImageWidth</c> and <c>ImageLength</c>. Both are accepted
    /// today and 3.0 will refuse them. If the input is untrusted, check the result's <c>Width</c>
    /// and <c>Height</c> yourself (#505).</para>
    /// </remarks>
    public static PdfImageXObject Load(byte[] tiff) => Load(tiff, ImageLoadOptions.Default);

    /// <summary>Decodes baseline TIFF file bytes into a FlateDecode Image XObject with the specified load options.</summary>
    /// <exception cref="InvalidDataException">
    /// The bytes are not a TIFF file, or the directory they carry does not describe an image this
    /// loader will read: truncated, a pixel count above the safety limit, a required tag missing,
    /// a <c>ColorMap</c> it cannot use, or tags that disagree with each other. Also thrown under
    /// <see cref="ImageDecodeMode.DecodeToRaster"/> for a Group 3 strip that does not decode.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The file is a well-formed TIFF using a feature this loader does not read. Also thrown under
    /// <see cref="ImageDecodeMode.DecodeToRaster"/> for a Group 3 strip with a two-dimensional row,
    /// which loads under <see cref="ImageDecodeMode.Passthrough"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="options"/> is <see langword="null"/> and the file reaches a read of it: a
    /// Group 3 CCITT strip, or a 16-bit greyscale, RGB or RGBA image. A null changes the outcome
    /// of no other file.
    /// </exception>
    /// <remarks>
    /// This overload carries the implementation. The single-argument overload delegates here.
    /// A malformed file raises <see cref="InvalidDataException"/>, a <c>ColorMap</c> it cannot
    /// use included. A well-formed file this loader does not read raises
    /// <see cref="NotSupportedException"/>. Neither type derives from the other. A null array
    /// raises <see cref="NullReferenceException"/>, not <see cref="ArgumentNullException"/>.
    /// <para>A Compression 7 strip is passed through without a size check, exactly as the other
    /// overload documents, and the same "Do not pass" applies (#505).</para>
    /// <para><b>A null <paramref name="options"/> is refused only where it is read.</b>
    /// <see cref="ArgumentNullException"/> is thrown for a Group 3 CCITT strip (Compression 2 or
    /// 3) and for 16-bit greyscale, RGB and RGBA files, the three places the argument is
    /// dereferenced. A null changes the outcome of no other file: 8-bit images, palette images and
    /// Group 4 and JPEG strips load with it as they do without, so whether a null is refused
    /// depends on the image and not on the call (#534).</para>
    /// <para>Do not pass <see langword="null"/>. The parameter is not annotated nullable, and
    /// 3.0 will refuse a null for every file. Pass <see cref="ImageLoadOptions.Default"/> or call
    /// the single-argument overload.</para>
    /// <para><paramref name="options"/> reaches
    /// <see cref="ImageLoadOptions.DecodeMode"/> on one path only, a Group 3 CCITT strip
    /// (Compression 2 or 3), which you can ask to be decoded to a raster instead of passed
    /// through.
    /// A Group 4 strip is CCITT too and does <b>not</b> read it: asking that one for a raster is
    /// ignored rather than refused, and you get the passthrough, where
    /// <see cref="CcittImageLoader.Load"/> given the same request raises
    /// <see cref="NotSupportedException"/>.</para>
    /// <para><see cref="ImageLoadOptions.BitDepth"/> is read for 16-bit greyscale, RGB and RGBA
    /// images only, which <see cref="ImageBitDepth.ReduceToEight"/> writes at 8 bits. An 8-bit or
    /// palette image is written at 8 bits, a CCITT strip at 1, and a JPEG strip is passed
    /// through.</para>
    /// </remarks>
    public static PdfImageXObject Load(byte[] tiff, ImageLoadOptions options)
    {
        if (tiff.Length < 8)
            throw new InvalidDataException("TIFF file too small to contain a valid header.");

        // Determine byte order
        bool littleEndian;
        if (tiff[0] == 0x49 && tiff[1] == 0x49)
            littleEndian = true;
        else if (tiff[0] == 0x4D && tiff[1] == 0x4D)
            littleEndian = false;
        else
            throw new InvalidDataException("TIFF byte-order mark must be 'II' or 'MM'.");

        // Magic number: 42
        var magic = ReadU16(tiff, 2, littleEndian);
        if (magic != 42)
            throw new InvalidDataException($"TIFF magic number must be 42; found {magic}.");

        // Offset to first IFD
        var ifdOffset = (int)ReadU32(tiff, 4, littleEndian);
        if (ifdOffset < 8 || (long)ifdOffset + 2 > tiff.Length)
            throw new InvalidDataException($"TIFF IFD offset {ifdOffset} is out of bounds.");

        // Read IFD entry count
        var entryCount = ReadU16(tiff, ifdOffset, littleEndian);
        var ifdEnd = ifdOffset + 2 + entryCount * 12;
        if (ifdEnd > tiff.Length)
            throw new InvalidDataException("TIFF IFD extends beyond end of file.");

        // ── Parse IFD tags ────────────────────────────────────────────────────
        int width = 0, height = 0;
        int bitsPerSample = 1;
        int compression = CompressionNone;
        int photometric = -1;
        long[]? stripOffsets = null;
        int samplesPerPixel = 1;
        long rowsPerStrip = int.MaxValue;
        long[]? stripByteCounts = null;
        int planarConfiguration = 1;
        int predictor = 1;
        int fillOrder = 1; // 1=MSB-first (default), 2=LSB-first
        long t4Options = 0; // Tag 292: T4Options (LONG, default 0)
        ushort[]? colorMap = null;
        int extraSamples = 0; // 0=unspecified, 1=pre-multiplied alpha, 2=unassociated alpha

        for (var i = 0; i < entryCount; i++)
        {
            var entryBase = ifdOffset + 2 + i * 12;
            var tag = ReadU16(tiff, entryBase, littleEndian);
            var type = ReadU16(tiff, entryBase + 2, littleEndian);
            var count = (long)ReadU32(tiff, entryBase + 4, littleEndian);

            switch (tag)
            {
                case TagImageWidth:
                    width = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagImageLength:
                    height = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagBitsPerSample:
                    bitsPerSample = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagCompression:
                    compression = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagPhotometricInterpretation:
                    photometric = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagSamplesPerPixel:
                    samplesPerPixel = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagRowsPerStrip:
                    rowsPerStrip = (long)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagPlanarConfiguration:
                    planarConfiguration = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagFillOrder:
                    fillOrder = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagT4Options:
                    t4Options = (long)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagPredictor:
                    predictor = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagExtraSamples:
                    extraSamples = (int)ReadTagValue(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagStripOffsets:
                    stripOffsets = ReadTagArray(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagStripByteCounts:
                    stripByteCounts = ReadTagArray(tiff, entryBase, type, count, littleEndian);
                    break;
                case TagColorMap:
                    colorMap = ReadColorMap(tiff, entryBase, count, littleEndian);
                    break;
            }
        }

        // ── Validate required tags ────────────────────────────────────────────
        if (width <= 0)
            throw new InvalidDataException("TIFF ImageWidth is missing or zero.");
        if (height <= 0)
            throw new InvalidDataException("TIFF ImageLength is missing or zero.");
        if (photometric < 0)
            throw new InvalidDataException("TIFF PhotometricInterpretation tag is missing.");

        ImageLimits.ValidateDimensions("TIFF", width, height);

        // ── CCITT Group 4 (Compression=4): dispatch early before the 8/16 bitsPerSample gate.
        // Group 4 is bilevel (1-bit), so BitsPerSample=1 (or defaulted to 1) is correct.
        if (compression == CompressionCcittG4)
        {
            if (samplesPerPixel != 1)
                throw new NotSupportedException(
                    $"TIFF CCITT Group 4 requires SamplesPerPixel=1; found {samplesPerPixel}.");

            if (stripOffsets is null || stripOffsets.Length == 0)
                throw new InvalidDataException("TIFF is missing StripOffsets.");
            if (stripByteCounts is null || stripByteCounts.Length == 0)
                throw new InvalidDataException("TIFF is missing StripByteCounts.");

            if (stripOffsets.Length != 1)
                throw new NotSupportedException(
                    "Multi-strip CCITT Group 4 TIFF is not supported.");

            var g4Offset = ValidateTiffLong(stripOffsets[0], "CCITT G4 strip offset");
            var g4Length = ValidateTiffLong(stripByteCounts[0], "CCITT G4 strip byte count");
            if (g4Offset < 0 || (long)g4Offset + g4Length > tiff.Length)
                throw new InvalidDataException(
                    $"TIFF CCITT G4 strip (offset={g4Offset}, length={g4Length}) extends beyond end of file.");

            var stripBytes = tiff[g4Offset..(g4Offset + g4Length)];

            // FillOrder 2 (LSB-first) requires bit-reversal to produce MSB-first bytes
            // expected by the CCITTFaxDecode filter. FillOrder 1 (or absent) — no change.
            if (fillOrder == 2)
            {
                var reversed = new byte[stripBytes.Length];
                for (var bi = 0; bi < stripBytes.Length; bi++)
                    reversed[bi] = BitReverse[stripBytes[bi]];
                stripBytes = reversed;
            }

            // Polarity: PDF CCITTFaxDecode default (BlackIs1=false) renders bit-0 as black.
            // TIFF photometric 0 = WhiteIsZero (bit 0 = white, i.e. PDF default) → blackIs1=false.
            // TIFF photometric 1 = BlackIsZero/MinIsBlack (bit 0 = black) → blackIs1=true.
            bool blackIs1 = photometric == 1;

            return CcittImageLoader.Build(
                stripBytes,
                columns: width,
                rows: height,
                k: -1,
                blackIs1: blackIs1,
                encodedByteAlign: false);
        }

        // ── CCITT Group 3 (Compression=2 Modified Huffman, Compression=3 T.4/G3):
        //    dispatch early before the 8/16-bit gate, like Group 4.
        if (compression == CompressionCcittG3Variants1D || compression == CompressionCcittG3Mixed)
        {
            if (samplesPerPixel != 1)
                throw new NotSupportedException(
                    $"TIFF CCITT Group 3 requires SamplesPerPixel=1; found {samplesPerPixel}.");

            if (stripOffsets is null || stripOffsets.Length == 0)
                throw new InvalidDataException("TIFF is missing StripOffsets.");
            if (stripByteCounts is null || stripByteCounts.Length == 0)
                throw new InvalidDataException("TIFF is missing StripByteCounts.");

            if (stripOffsets.Length != 1)
                throw new NotSupportedException(
                    "Multi-strip CCITT Group 3 TIFF is not supported.");

            var g3Offset = ValidateTiffLong(stripOffsets[0], "CCITT G3 strip offset");
            var g3Length = ValidateTiffLong(stripByteCounts[0], "CCITT G3 strip byte count");
            if (g3Offset < 0 || (long)g3Offset + g3Length > tiff.Length)
                throw new InvalidDataException(
                    $"TIFF CCITT G3 strip (offset={g3Offset}, length={g3Length}) extends beyond end of file.");

            var g3Bytes = tiff[g3Offset..(g3Offset + g3Length)];

            // FillOrder 2 (LSB-first) requires bit-reversal to MSB-first.
            if (fillOrder == 2)
            {
                var reversed = new byte[g3Bytes.Length];
                for (var bi = 0; bi < g3Bytes.Length; bi++)
                    reversed[bi] = BitReverse[g3Bytes[bi]];
                g3Bytes = reversed;
            }

            // Polarity: photometric 1 (BlackIsZero) → bit 0 = black → blackIs1 = true.
            bool g3BlackIs1 = photometric == 1;

            // Map TIFF compression/T4Options to CCITTFaxDecode DecodeParms.
            // Compression 2: Modified Huffman, 1D, byte-aligned rows.
            //   K=0, EncodedByteAlign=true, EndOfLine=false.
            // Compression 3, T4Options bit0=0: T.4 1D.
            //   K=0, EncodedByteAlign=(T4Options & 0x4)!=0, EndOfLine=true.
            // Compression 3, T4Options bit0=1: T.4 mixed 1D/2D.
            //   K=height (positive), EncodedByteAlign=(T4Options & 0x4)!=0, EndOfLine=true.
            int g3K;
            bool g3EncodedByteAlign;
            bool g3EndOfLine;

            if (compression == CompressionCcittG3Variants1D)
            {
                g3K = 0;
                g3EncodedByteAlign = true;
                g3EndOfLine = false;
            }
            else
            {
                // Compression 3 (T.4 / G3)
                bool is2D = (t4Options & 0x1) != 0;
                g3K = is2D ? height : 0;
                g3EncodedByteAlign = (t4Options & 0x4) != 0;
                g3EndOfLine = true;
            }

            // options is read from here on, and from nowhere earlier on this path. Null is refused
            // at the read, as it was (as NullReferenceException) before #534, so a null still loads
            // every file that never reaches one of the three reads: 2.3.3 loaded those.
            ArgumentNullException.ThrowIfNull(options);
            if (options.DecodeMode == ImageDecodeMode.DecodeToRaster)
            {
                var raster = CcittImageLoader.DecodeCcittToRaster(
                    g3Bytes, width, height, g3K, g3BlackIs1, g3EncodedByteAlign);
                return new PdfImageXObject(width, height, raster, PdfName.FlateDecode,
                    ImageColorSpace.DeviceGray, bitsPerComponent: 1);
            }

            return CcittImageLoader.Build(
                g3Bytes,
                columns: width,
                rows: height,
                k: g3K,
                blackIs1: g3BlackIs1,
                encodedByteAlign: g3EncodedByteAlign,
                endOfLine: g3EndOfLine);
        }

        // ── New-style JPEG (Compression=7): single-strip DCTDecode passthrough ──
        // Dispatched early, before the bitsPerSample/photometric/samplesPerPixel gates,
        // because the TIFF strip is a self-contained JPEG datastream. The TIFF tags for
        // photometric, bitsPerSample, samplesPerPixel, and planarConfiguration are
        // irrelevant — JpegImageLoader.Load infers colour space from the JPEG SOF
        // component count. This path therefore accepts any photometric, including
        // YCbCr (6), which is common for colour JPEG-in-TIFF.
        if (compression == CompressionJpegNewStyle)
        {
            if (stripOffsets is null || stripOffsets.Length == 0)
                throw new InvalidDataException("TIFF is missing StripOffsets.");
            if (stripByteCounts is null || stripByteCounts.Length == 0)
                throw new InvalidDataException("TIFF is missing StripByteCounts.");

            if (stripOffsets.Length != 1)
                throw new NotSupportedException(
                    "TIFF Compression=7 (new-style JPEG) is only supported for single-strip images.");

            var jpegOffset = ValidateTiffLong(stripOffsets[0], "JPEG strip offset");
            var jpegLength = ValidateTiffLong(stripByteCounts[0], "JPEG strip byte count");
            if (jpegOffset < 0 || (long)jpegOffset + jpegLength > tiff.Length)
                throw new InvalidDataException(
                    $"TIFF JPEG strip (offset={jpegOffset}, length={jpegLength}) extends beyond end of file.");
            var jpegBytes = tiff[jpegOffset..(jpegOffset + jpegLength)];
            return JpegImageLoader.Load(jpegBytes);
        }

        if (bitsPerSample != 8 && bitsPerSample != 16)
            throw new NotSupportedException(
                $"Only 8-bit and 16-bit TIFF are supported; found BitsPerSample={bitsPerSample}.");

        if (planarConfiguration != 1 && planarConfiguration != 2)
            throw new NotSupportedException(
                $"Only PlanarConfiguration 1 (chunky) or 2 (planar) TIFF is supported; found {planarConfiguration}.");

        // Validate SamplesPerPixel: only 1, 3, 4 are supported.
        if (samplesPerPixel is not (1 or 3 or 4))
            throw new NotSupportedException(
                $"TIFF SamplesPerPixel={samplesPerPixel} is not supported.");

        // Validate SamplesPerPixel consistency with photometric.
        if (photometric == 2 && samplesPerPixel is not (3 or 4))
            throw new NotSupportedException(
                $"TIFF PhotometricInterpretation=2 (RGB) requires SamplesPerPixel 3 or 4; found {samplesPerPixel}.");
        if (photometric is 0 or 1 or 3 && samplesPerPixel != 1)
            throw new NotSupportedException(
                $"TIFF PhotometricInterpretation={photometric} requires SamplesPerPixel=1; found {samplesPerPixel}.");

        if (compression == CompressionJpegOldStyle)
            throw new NotSupportedException(
                "TIFF Compression=6 (old-style JPEG) is not supported.");

        if (compression != CompressionNone && compression != CompressionPackBits &&
            compression != CompressionLzw)
            throw new NotSupportedException(
                $"TIFF Compression={compression} is not supported. " +
                $"Supported: 1 (None), 4 (CCITT Group 4), 5 (LZW), 7 (new-style JPEG), 32773 (PackBits).");

        if (photometric is not (0 or 1 or 2 or 3))
            throw new NotSupportedException(
                $"TIFF PhotometricInterpretation={photometric} is not supported.");

        if (photometric == 3 && colorMap is null)
            throw new InvalidDataException("TIFF Palette photometric requires a ColorMap tag.");

        if (bitsPerSample == 16 && photometric == 3)
            throw new NotSupportedException(
                "TIFF palette (photometric=3) with BitsPerSample=16 is not supported.");

        if (stripOffsets is null || stripOffsets.Length == 0)
            throw new InvalidDataException("TIFF is missing StripOffsets.");
        if (stripByteCounts is null || stripByteCounts.Length == 0)
            throw new InvalidDataException("TIFF is missing StripByteCounts.");

        // Clamp rowsPerStrip to avoid very large allocation
        if (rowsPerStrip <= 0)
            throw new InvalidDataException("TIFF RowsPerStrip must be positive.");
        if (rowsPerStrip > height)
            rowsPerStrip = height;

        // Validate strip count consistency.
        if (stripOffsets.Length != stripByteCounts.Length)
            throw new InvalidDataException(
                $"TIFF StripOffsets count ({stripOffsets.Length}) != StripByteCounts count ({stripByteCounts.Length}).");

        // Determine colour samples per pixel (excluding extra alpha sample)
        int colorSamples = samplesPerPixel;
        bool hasAlpha = false;
        if (samplesPerPixel == 4 && photometric == 2)
        {
            hasAlpha = true;
            colorSamples = 3;
        }

        // Bytes per sample (1 for 8-bit, 2 for 16-bit)
        int bytesPerSample = bitsPerSample == 16 ? 2 : 1;

        // ── Decode strips into a top-to-bottom pixel buffer ───────────────────
        // For chunky (planar=1): strips contain all samples interleaved.
        // For planar (planar=2): strips are organized as N planes, each plane
        // containing all rows for one sample channel.
        //
        // rawRowBytes: bytes per row in the final chunky buffer.
        // Compute in long to detect overflow before casting to int.
        var rawRowBytesLong = (long)width * samplesPerPixel * bytesPerSample;
        if (rawRowBytesLong > int.MaxValue)
            throw new InvalidDataException(
                $"TIFF row byte count {rawRowBytesLong} exceeds int.MaxValue.");
        var rawRowBytes = (int)rawRowBytesLong;

        // Uncompressed strips hold exactly the bytes they decode to, so a file that lacks them can
        // be refused before a raster sized from the header is allocated: a 114-byte file declaring
        // a 10,000 by 10,000 four-sample 16-bit image otherwise allocates about 800 MB (#536). The
        // dry run walks the same checks, in the same order, as the decode below. PackBits and LZW
        // are not pre-checked: their output size is not bounded by their input, and 2.3.3 loaded a
        // PackBits strip that decodes to less than the image needs, zero-filling the rest.
        if (compression == CompressionNone)
        {
            if (planarConfiguration == 1)
                DecodeChunkyStrips(tiff, stripOffsets, stripByteCounts, compression, predictor,
                    width, height, samplesPerPixel, bytesPerSample, rawRowBytes,
                    (int)rowsPerStrip, rawBuffer: null);
            else
                DecodePlanarStrips(tiff, stripOffsets, stripByteCounts, compression, predictor,
                    width, height, samplesPerPixel, bytesPerSample, rawRowBytes,
                    (int)rowsPerStrip, rawBuffer: null);
        }

        var rawBuffer = new byte[(long)height * rawRowBytes];

        if (planarConfiguration == 1)
        {
            // Chunky: standard strip-by-strip decode.
            DecodeChunkyStrips(tiff, stripOffsets, stripByteCounts, compression, predictor,
                width, height, samplesPerPixel, bytesPerSample, rawRowBytes,
                (int)rowsPerStrip, rawBuffer);
        }
        else
        {
            // Planar (PlanarConfiguration=2): strips are arranged as N blocks of
            // (stripsPerImage) strips, one block per sample plane.
            // StripOffsets has (stripsPerImage * samplesPerPixel) entries:
            //   plane 0 strips: indices 0..stripsPerImage-1
            //   plane 1 strips: indices stripsPerImage..2*stripsPerImage-1
            //   etc.
            DecodePlanarStrips(tiff, stripOffsets, stripByteCounts, compression, predictor,
                width, height, samplesPerPixel, bytesPerSample, rawRowBytes,
                (int)rowsPerStrip, rawBuffer);
        }

        // ── Endian-normalize 16-bit samples ───────────────────────────────────
        // PDF expects 16-bit samples big-endian. TIFF II stores them little-endian.
        // When little-endian, byte-swap each 16-bit sample in rawBuffer.
        if (bitsPerSample == 16 && littleEndian)
            ByteSwap16Samples(rawBuffer);

        // ── Build colour (and optional alpha) output ──────────────────────────
        return photometric switch
        {
            0 or 1 => BuildGreyscale(rawBuffer, width, height, photometric == 0, bitsPerSample, options),
            2 => BuildRgb(rawBuffer, width, height, hasAlpha, extraSamples == 1, bitsPerSample, options),
            3 => BuildPalette(rawBuffer, width, height, colorMap!),
            _ => throw new NotSupportedException(
                $"TIFF PhotometricInterpretation={photometric} is not supported.")
        };
    }

    // ── Strip decode helpers ──────────────────────────────────────────────────

    private static void DecodeChunkyStrips(
        byte[] tiff,
        long[] stripOffsets, long[] stripByteCounts,
        int compression, int predictor,
        int width, int height, int samplesPerPixel, int bytesPerSample, int rawRowBytes,
        int rowsPerStrip, byte[]? rawBuffer)
    {
        // A null rawBuffer is the dry run: every check below runs, nothing is decoded or copied.
        var stripIndex = 0;
        var rowsDone = 0;
        while (rowsDone < height && stripIndex < stripOffsets.Length)
        {
            var stripOffset = ValidateTiffLong(stripOffsets[stripIndex],
                $"TIFF strip {stripIndex} offset");
            var stripByteCount = ValidateTiffLong(stripByteCounts[stripIndex],
                $"TIFF strip {stripIndex} byte count");
            var stripRowCount = Math.Min(rowsPerStrip, height - rowsDone);
            var expectedStripBytesLong = (long)stripRowCount * rawRowBytes;
            if (expectedStripBytesLong > int.MaxValue)
                throw new InvalidDataException(
                    $"TIFF strip {stripIndex} expected byte count {expectedStripBytesLong} exceeds int.MaxValue.");
            var expectedStripBytes = (int)expectedStripBytesLong;

            if (stripOffset < 0 || (long)stripOffset + stripByteCount > tiff.Length)
                throw new InvalidDataException(
                    $"TIFF strip {stripIndex} data (offset={stripOffset}, length={stripByteCount}) extends beyond end of file.");

            byte[]? stripData = null;
            if (rawBuffer is null)
                RequireUncompressedStripLength(stripByteCount, expectedStripBytes);
            else
                stripData = DecodeStrip(tiff, stripOffset, stripByteCount, compression, expectedStripBytes);

            if (predictor == 2)
            {
                if (stripData is not null)
                    ApplyHorizontalPredictor(
                        stripData, stripRowCount, width, samplesPerPixel, bytesPerSample, littleEndian: tiff[0] == 'I');
            }
            else if (predictor != 1)
                throw new NotSupportedException(
                    $"TIFF Predictor={predictor} is not supported. Supported: 1 (None), 2 (Horizontal Differencing).");

            if (stripData is not null && rawBuffer is not null)
                Buffer.BlockCopy(stripData, 0, rawBuffer, rowsDone * rawRowBytes, expectedStripBytes);
            rowsDone += stripRowCount;
            stripIndex++;
        }

        if (rowsDone < height)
            throw new InvalidDataException(
                $"TIFF has only {rowsDone} decoded rows but ImageLength={height}.");
    }

    private static void DecodePlanarStrips(
        byte[] tiff,
        long[] stripOffsets, long[] stripByteCounts,
        int compression, int predictor,
        int width, int height, int samplesPerPixel, int bytesPerSample, int rawRowBytes,
        int rowsPerStrip, byte[]? rawBuffer)
    {
        // A null rawBuffer is the dry run: every check below runs, nothing is decoded or copied.
        // Number of strips per plane.
        var stripsPerImage = (height + rowsPerStrip - 1) / rowsPerStrip;

        if (stripOffsets.Length != stripsPerImage * samplesPerPixel)
            throw new InvalidDataException(
                $"TIFF PlanarConfiguration=2: expected {stripsPerImage * samplesPerPixel} strips " +
                $"({stripsPerImage} per plane × {samplesPerPixel} planes), " +
                $"but StripOffsets has {stripOffsets.Length} entries.");

        // Row bytes for a single sample plane.
        var planeRowBytesLong = (long)width * bytesPerSample;
        if (planeRowBytesLong > int.MaxValue)
            throw new InvalidDataException(
                $"TIFF planar row byte count {planeRowBytesLong} exceeds int.MaxValue.");
        var planeRowBytes = (int)planeRowBytesLong;

        // Plane buffer: decoded rows for a single sample across all height rows.
        var planeBuffer = rawBuffer is null ? null : new byte[(long)height * planeRowBytes];

        for (var plane = 0; plane < samplesPerPixel; plane++)
        {
            var rowsDone = 0;
            for (var s = 0; s < stripsPerImage; s++)
            {
                var stripIndex = plane * stripsPerImage + s;
                var stripOffset = ValidateTiffLong(stripOffsets[stripIndex],
                    $"TIFF planar strip {stripIndex} offset");
                var stripByteCount = ValidateTiffLong(stripByteCounts[stripIndex],
                    $"TIFF planar strip {stripIndex} byte count");
                var stripRowCount = Math.Min(rowsPerStrip, height - rowsDone);
                var expectedStripBytesLong = (long)stripRowCount * planeRowBytes;
                if (expectedStripBytesLong > int.MaxValue)
                    throw new InvalidDataException(
                        $"TIFF planar strip {stripIndex} expected byte count {expectedStripBytesLong} exceeds int.MaxValue.");
                var expectedStripBytes = (int)expectedStripBytesLong;

                if (stripOffset < 0 || (long)stripOffset + stripByteCount > tiff.Length)
                    throw new InvalidDataException(
                        $"TIFF planar strip {stripIndex} data (offset={stripOffset}, length={stripByteCount}) extends beyond end of file.");

                byte[]? stripData = null;
                if (planeBuffer is null)
                    RequireUncompressedStripLength(stripByteCount, expectedStripBytes);
                else
                    stripData = DecodeStrip(tiff, stripOffset, stripByteCount, compression, expectedStripBytes);

                if (predictor == 2)
                {
                    if (stripData is not null)
                        ApplyHorizontalPredictor(
                            stripData, stripRowCount, width, 1, bytesPerSample, littleEndian: tiff[0] == 'I');
                }
                else if (predictor != 1)
                    throw new NotSupportedException(
                        $"TIFF Predictor={predictor} is not supported. Supported: 1 (None), 2 (Horizontal Differencing).");

                if (stripData is not null && planeBuffer is not null)
                    Buffer.BlockCopy(stripData, 0, planeBuffer, rowsDone * planeRowBytes, expectedStripBytes);
                rowsDone += stripRowCount;
            }

            if (rowsDone < height)
                throw new InvalidDataException(
                    $"TIFF plane {plane} has only {rowsDone} decoded rows but ImageLength={height}.");

            if (planeBuffer is null || rawBuffer is null)
                continue;

            // Interleave plane bytes into rawBuffer (chunky layout).
            // For each pixel, the plane byte(s) sit at position: pixelIndex * samplesPerPixel * bytesPerSample + plane * bytesPerSample
            for (var row = 0; row < height; row++)
            {
                for (var col = 0; col < width; col++)
                {
                    var srcBase = row * planeRowBytes + col * bytesPerSample;
                    var dstBase = row * rawRowBytes + (col * samplesPerPixel + plane) * bytesPerSample;
                    for (var b = 0; b < bytesPerSample; b++)
                        rawBuffer[dstBase + b] = planeBuffer[srcBase + b];
                }
            }
        }
    }

    private static byte[] DecodeStrip(byte[] tiff, int stripOffset, int stripByteCount, int compression, int expectedBytes)
    {
        return compression switch
        {
            CompressionNone => DecodeStripNone(tiff, stripOffset, stripByteCount, expectedBytes),
            CompressionPackBits => DecodePackBits(tiff, stripOffset, stripByteCount, expectedBytes),
            CompressionLzw => TiffLzwDecoder.Decode(tiff, stripOffset, stripByteCount, expectedBytes),
            _ => throw new NotSupportedException($"TIFF Compression={compression} is not supported.")
        };
    }

    private static byte[] DecodeStripNone(byte[] tiff, int stripOffset, int stripByteCount, int expectedBytes)
    {
        RequireUncompressedStripLength(stripByteCount, expectedBytes);
        return tiff[stripOffset..(stripOffset + expectedBytes)];
    }

    private static void RequireUncompressedStripLength(int stripByteCount, int expectedBytes)
    {
        if (stripByteCount < expectedBytes)
            throw new InvalidDataException(
                $"TIFF uncompressed strip is too small ({stripByteCount} bytes; expected {expectedBytes}).");
    }

    // ── Endian swap for 16-bit little-endian samples ─────────────────────────

    private static void ByteSwap16Samples(byte[] data)
    {
        for (var i = 0; i < data.Length - 1; i += 2)
        {
            var tmp = data[i];
            data[i] = data[i + 1];
            data[i + 1] = tmp;
        }
    }

    // ── Photometric output builders ───────────────────────────────────────────

    private static PdfImageXObject BuildGreyscale(
        byte[] raw, int width, int height, bool invertWhiteIsZero,
        int bitsPerSample, ImageLoadOptions options)
    {
        if (bitsPerSample == 16)
        {
            // 16-bit greyscale.
            byte[] grey16;
            if (invertWhiteIsZero)
            {
                grey16 = new byte[raw.Length];
                // Each sample is 2 bytes big-endian (after endian normalization).
                // Inversion: 0xFFFF - sample.
                for (var i = 0; i < raw.Length; i += 2)
                {
                    int sample = (raw[i] << 8) | raw[i + 1];
                    int inverted = 0xFFFF - sample;
                    grey16[i] = (byte)(inverted >> 8);
                    grey16[i + 1] = (byte)inverted;
                }
            }
            else
            {
                grey16 = raw;
            }

            ArgumentNullException.ThrowIfNull(options);
            if (options.BitDepth == ImageBitDepth.ReduceToEight)
            {
                var grey8 = Downsample16(grey16);
                return new PdfImageXObject(width, height, grey8, PdfName.FlateDecode, ImageColorSpace.DeviceGray, 8);
            }
            return new PdfImageXObject(width, height, grey16, PdfName.FlateDecode, ImageColorSpace.DeviceGray, 16);
        }

        // 8-bit greyscale (original path — unchanged).
        var grey = invertWhiteIsZero ? new byte[raw.Length] : raw;
        if (invertWhiteIsZero)
            for (var i = 0; i < raw.Length; i++)
                grey[i] = (byte)(255 - raw[i]);
        return new PdfImageXObject(width, height, grey, PdfName.FlateDecode, ImageColorSpace.DeviceGray, 8);
    }

    private static PdfImageXObject BuildRgb(
        byte[] raw, int width, int height, bool hasAlpha, bool associatedAlpha,
        int bitsPerSample, ImageLoadOptions options)
    {
        var pixelCount = width * height;

        if (bitsPerSample == 16)
        {
            // 16-bit RGB or RGBA.
            int colorSampleBytes = 3 * 2; // 3 channels × 2 bytes
            int alphaSampleBytes = 2;
            int totalSampleBytes = (hasAlpha ? 4 : 3) * 2;

            byte[] rgb16;
            byte[]? alpha16 = null;
            bool hasNonOpaqueAlpha = false;

            if (hasAlpha)
            {
                rgb16 = new byte[pixelCount * colorSampleBytes];
                alpha16 = new byte[pixelCount * alphaSampleBytes];
                for (var i = 0; i < pixelCount; i++)
                {
                    // Copy RGB (3 channels × 2 bytes each)
                    for (var c = 0; c < 3; c++)
                    {
                        rgb16[i * colorSampleBytes + c * 2] = raw[i * totalSampleBytes + c * 2];
                        rgb16[i * colorSampleBytes + c * 2 + 1] = raw[i * totalSampleBytes + c * 2 + 1];
                    }
                    // Copy alpha (2 bytes)
                    alpha16[i * 2] = raw[i * totalSampleBytes + 6];
                    alpha16[i * 2 + 1] = raw[i * totalSampleBytes + 7];
                    // "Fully opaque" check: big-endian 0xFFFF = bytes FF FF
                    if (alpha16[i * 2] != 0xFF || alpha16[i * 2 + 1] != 0xFF)
                        hasNonOpaqueAlpha = true;
                }
            }
            else
            {
                rgb16 = raw;
            }

            ArgumentNullException.ThrowIfNull(options);
            if (options.BitDepth == ImageBitDepth.ReduceToEight)
            {
                var rgb8 = Downsample16(rgb16);
                PdfStream? sMask8 = null;
                if (hasAlpha && hasNonOpaqueAlpha)
                    sMask8 = WithBlackMatte(new PdfStream(Downsample16(alpha16!)), associatedAlpha);
                else if (hasAlpha && !hasNonOpaqueAlpha)
                    sMask8 = null;
                return new PdfImageXObject(width, height, rgb8, PdfName.FlateDecode, ImageColorSpace.DeviceRgb, 8, sMask8, 8);
            }
            else
            {
                PdfStream? sMask16 = null;
                if (hasAlpha && hasNonOpaqueAlpha)
                    sMask16 = WithBlackMatte(new PdfStream(alpha16!), associatedAlpha);
                return new PdfImageXObject(width, height, rgb16, PdfName.FlateDecode, ImageColorSpace.DeviceRgb, 16, sMask16, 16);
            }
        }

        // 8-bit RGB (original path — unchanged).
        if (!hasAlpha)
            return new PdfImageXObject(width, height, raw, PdfName.FlateDecode, ImageColorSpace.DeviceRgb, 8);

        var rgbOut = new byte[pixelCount * 3];
        var alphaOut = new byte[pixelCount];
        var hasNonOpaque = false;
        for (var i = 0; i < pixelCount; i++)
        {
            rgbOut[i * 3] = raw[i * 4];
            rgbOut[i * 3 + 1] = raw[i * 4 + 1];
            rgbOut[i * 3 + 2] = raw[i * 4 + 2];
            var a = raw[i * 4 + 3];
            alphaOut[i] = a;
            if (a != 255) hasNonOpaque = true;
        }
        PdfStream? sMask = hasNonOpaque ? WithBlackMatte(new PdfStream(alphaOut), associatedAlpha) : null;
        return new PdfImageXObject(width, height, rgbOut, PdfName.FlateDecode, ImageColorSpace.DeviceRgb, 8, sMask);
    }

    /// <summary>
    /// Marks a soft mask as the alpha of colour samples already multiplied by it. TIFF 6.0 says
    /// ExtraSamples 1 holds pre-multiplied colour, which is the pre-blending formula of ISO 32000-2,
    /// 11.6.5.2, with a black matte; without <c>Matte</c> (Table 144) the data are not pre-blended,
    /// so a reader would composite the multiplied samples a second time. The matte is three zeros,
    /// one per component of DeviceRGB.
    /// </summary>
    private static PdfStream WithBlackMatte(PdfStream sMask, bool associatedAlpha)
    {
        if (associatedAlpha)
            sMask.Dictionary.Set(new PdfName("Matte"), new PdfArray([new PdfInteger(0), new PdfInteger(0), new PdfInteger(0)]));
        return sMask;
    }

    private static PdfImageXObject BuildPalette(
        byte[] raw, int width, int height, ushort[] colorMap)
    {
        // ColorMap layout: 3 * 2^bps entries of 16-bit values (range 0–65535).
        // First 2^bps entries are red, next 2^bps are green, last 2^bps are blue.
        // Scale 0–65535 → 0–255 by taking the high byte.
        // Reached only under Compression 1, 5 and 32773. An empty map has nothing for index 0 to
        // read, and the out-of-range clamp below maps to index 0, so it would throw
        // IndexOutOfRangeException from the indexer (#512, #534). One or
        // two entries do not reach that: paletteSize is then 0 as well, but colorMap[0] exists, so
        // those files keep loading as they did, every pixel reading entry 0 for all three channels.
        if (colorMap.Length == 0)
            throw new InvalidDataException("TIFF palette photometric has an empty ColorMap.");

        var paletteSize = colorMap.Length / 3;
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < width * height; i++)
        {
            var idx = raw[i];
            if (idx >= paletteSize) idx = 0; // out-of-range index — map to first entry
            rgb[i * 3] = (byte)(colorMap[idx] >> 8);                        // R
            rgb[i * 3 + 1] = (byte)(colorMap[idx + paletteSize] >> 8);      // G
            rgb[i * 3 + 2] = (byte)(colorMap[idx + 2 * paletteSize] >> 8);  // B
        }
        return new PdfImageXObject(width, height, rgb, PdfName.FlateDecode, ImageColorSpace.DeviceRgb, 8);
    }

    // ── Horizontal differencing predictor (TIFF Predictor=2) ─────────────────

    /// <summary>
    /// Applies the TIFF horizontal differencing predictor to decode a strip.
    /// Works for both 8-bit (bytesPerSample=1) and 16-bit (bytesPerSample=2) samples.
    /// Differencing is applied per sample (not per byte) for 16-bit: the sum is of sample values
    /// (TIFF 6.0, section 14), read and written back in the file's byte order (section 2).
    /// </summary>
    private static void ApplyHorizontalPredictor(
        byte[] data, int rows, int width, int samplesPerPixel, int bytesPerSample, bool littleEndian)
    {
        // Where the two bytes of a 16-bit sample sit in the strip.
        var high = littleEndian ? 1 : 0;
        var low = 1 - high;
        var sampleStride = samplesPerPixel * bytesPerSample;
        var rowBytes = width * sampleStride;

        for (var row = 0; row < rows; row++)
        {
            var rowBase = row * rowBytes;
            // Start from the second pixel (skip the first pixel which is stored as-is).
            for (var x = sampleStride; x < rowBytes; x += bytesPerSample)
            {
                if (bytesPerSample == 1)
                {
                    data[rowBase + x] = (byte)(data[rowBase + x] + data[rowBase + x - sampleStride]);
                }
                else
                {
                    var at = rowBase + x;
                    int cur = (data[at + high] << 8) | data[at + low];
                    int prev = (data[at - sampleStride + high] << 8) | data[at - sampleStride + low];
                    int sum = (cur + prev) & 0xFFFF;
                    data[at + high] = (byte)(sum >> 8);
                    data[at + low] = (byte)sum;
                }
            }
        }
    }

    // ── PackBits (Compression=32773) ──────────────────────────────────────────

    private static byte[] DecodePackBits(byte[] src, int offset, int compressedLength, int expectedOutput)
    {
        var result = new byte[expectedOutput];
        var outPos = 0;
        var end = offset + compressedLength;
        var pos = offset;

        while (pos < end && outPos < expectedOutput)
        {
            var header = (sbyte)src[pos++];

            if (header >= 0)
            {
                // Literal run: copy (header + 1) bytes literally
                var count = header + 1;
                if (pos + count > end)
                    throw new InvalidDataException("PackBits literal run extends beyond compressed data.");
                for (var i = 0; i < count && outPos < expectedOutput; i++)
                    result[outPos++] = src[pos++];
            }
            else if (header != -128)
            {
                // Replicate run: repeat next byte (-header + 1) times
                var count = -header + 1;
                if (pos >= end)
                    throw new InvalidDataException("PackBits replicate run is missing the byte to repeat.");
                var value = src[pos++];
                for (var i = 0; i < count && outPos < expectedOutput; i++)
                    result[outPos++] = value;
            }
            // header == -128 (0x80): NOP — skip
        }

        return result;
    }

    // ── 16-bit → 8-bit downsampling ───────────────────────────────────────────

    private static byte[] Downsample16(byte[] data)
    {
        // After big-endian normalization: high byte is data[i*2], low byte is data[i*2+1].
        // ReduceToEight takes the high byte (MSB).
        var result = new byte[data.Length / 2];
        for (var i = 0; i < result.Length; i++)
            result[i] = data[i * 2];
        return result;
    }

    // ── IFD value readers ─────────────────────────────────────────────────────

    /// <summary>
    /// Reads a single scalar value from an IFD entry (tag type SHORT or LONG, count=1).
    /// If the value fits in 4 bytes it is in the value/offset field directly;
    /// otherwise it is at the offset stored in that field.
    /// </summary>
    private static long ReadTagValue(byte[] data, int entryBase, ushort type, long count, bool le)
    {
        // type: 3=SHORT(2), 4=LONG(4), 1=BYTE(1), 2=ASCII(1), 5=RATIONAL(8), etc.
        var typeSize = type < TypeSizes.Length ? TypeSizes[type] : 1;
        var totalBytes = typeSize * count;

        if (totalBytes <= 4)
        {
            // Value is packed directly into the value/offset field (bytes 8–11 of entry)
            var valueField = entryBase + 8;
            return type switch
            {
                1 => data[valueField],           // BYTE
                3 => ReadU16(data, valueField, le), // SHORT
                4 => ReadU32(data, valueField, le), // LONG
                _ => data[valueField]
            };
        }
        else
        {
            // Value is at the offset stored in the value/offset field
            var offset = (int)ReadU32(data, entryBase + 8, le);
            if (offset < 0 || (long)offset + typeSize > data.Length)
                throw new InvalidDataException(
                    $"TIFF IFD value offset {offset} for type {type} is out of bounds.");
            return type switch
            {
                1 => data[offset],
                3 => ReadU16(data, offset, le),
                4 => ReadU32(data, offset, le),
                _ => data[offset]
            };
        }
    }

    /// <summary>
    /// Reads an array of values (for StripOffsets, StripByteCounts which may have count > 1).
    /// </summary>
    private static long[] ReadTagArray(byte[] data, int entryBase, ushort type, long count, bool le)
    {
        // Reject implausibly large counts before allocating — an array cannot have more
        // elements than the source file has bytes.
        if (count < 0 || count > data.Length)
            throw new InvalidDataException(
                $"TIFF tag array element count {count} is implausible.");

        var typeSize = type < TypeSizes.Length ? TypeSizes[type] : 1;
        var totalBytes = typeSize * count;
        var result = new long[count];

        int baseOffset;
        if (totalBytes <= 4)
        {
            // Packed directly in value/offset field
            baseOffset = entryBase + 8;
        }
        else
        {
            baseOffset = (int)ReadU32(data, entryBase + 8, le);
            if (baseOffset < 0 || (long)baseOffset + totalBytes > data.Length)
                throw new InvalidDataException(
                    $"TIFF tag array at offset {baseOffset} (length {totalBytes}) extends beyond end of file.");
        }

        for (var i = 0; i < count; i++)
        {
            var elemOffset = baseOffset + i * typeSize;
            result[i] = type switch
            {
                1 => data[elemOffset],
                3 => ReadU16(data, elemOffset, le),
                4 => ReadU32(data, elemOffset, le),
                _ => data[elemOffset]
            };
        }
        return result;
    }

    /// <summary>
    /// Reads the ColorMap tag as an array of ushort values.
    /// ColorMap for 8-bit palette has 3 * 256 = 768 ushort entries.
    /// </summary>
    private static ushort[] ReadColorMap(byte[] data, int entryBase, long count, bool le)
    {
        var typeSize = 2; // SHORT
        var totalBytes = typeSize * count;
        var offset = (int)ReadU32(data, entryBase + 8, le);

        // A value field of 0x80000000 or more reads as a negative int, and a negative offset plus
        // the map's length passes the upper-bound test below whenever the sum stays inside the file.
        // ReadTagValue and ReadTagArray refuse a negative offset; this reader did not, and the first
        // array read then threw IndexOutOfRangeException after `new ushort[count]` had been sized
        // from the tag (#512, #534). A negative offset whose sum ran past the end was already
        // refused by the bound below. A count of zero never reads an element, so a negative offset
        // with it keeps loading when nothing reads the map; a positive offset past the end is still
        // refused by the bound below. Where the map is read, BuildPalette refuses an empty one.
        if (count > 0 && offset < 0)
            throw new InvalidDataException(
                $"TIFF ColorMap offset {offset} is negative.");

        if ((long)offset + totalBytes > data.Length)
            throw new InvalidDataException(
                $"TIFF ColorMap at offset {offset} (length {totalBytes}) extends beyond end of file.");

        var result = new ushort[count];
        for (var i = 0; i < count; i++)
            result[i] = ReadU16(data, offset + i * 2, le);
        return result;
    }

    // ── Strip-value cast helper ───────────────────────────────────────────────

    /// <summary>
    /// Validates that a long value from a StripOffsets or StripByteCounts array can safely
    /// be cast to int (i.e. it is in [0, int.MaxValue]). Throws InvalidDataException otherwise.
    /// </summary>
    private static int ValidateTiffLong(long value, string label)
    {
        if (value < 0 || value > int.MaxValue)
            throw new InvalidDataException(
                $"TIFF {label} value {value} is out of range [0, {int.MaxValue}].");
        return (int)value;
    }

    // ── Endian-aware primitive readers ───────────────────────────────────────

    private static ushort ReadU16(byte[] data, int offset, bool le)
    {
        // Both bounds, in long: a negative offset, or one near int.MaxValue whose sum wraps, passes
        // a plain `offset + 2 > length` and then fails in the array indexer.
        if (offset < 0 || (long)offset + 2 > data.Length)
            throw new InvalidDataException($"TIFF read U16 at offset {offset} is out of bounds.");
        return le
            ? (ushort)(data[offset] | (data[offset + 1] << 8))
            : (ushort)((data[offset] << 8) | data[offset + 1]);
    }

    private static uint ReadU32(byte[] data, int offset, bool le)
    {
        if (offset < 0 || (long)offset + 4 > data.Length)
            throw new InvalidDataException($"TIFF read U32 at offset {offset} is out of bounds.");
        return le
            ? (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24))
            : (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);
    }
}
