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
/// <para><b>Colour space</b> (<c>/ColorSpace</c> of the image dictionary). ISO 32000-2, 7.4.9, says a
/// <c>ColorSpace</c> that is present replaces the colour specification in the JPEG 2000 data, and that the
/// number of "ordinary colour channels" in the data shall match the number of components in the colour
/// space. What is written for each kind of file:</para>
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
///   <item><term>A JP2 file with exactly one <c>colr</c> box, which holds an ICC profile (method 2 or 3)
///   or an enumerated colour space other than 12, 16 and 17, such as sYCC (18)</term><description>
///   <c>ColorSpace</c> is left out, so the colour specification in the file decides, when the
///   colour channels have as many components as that space, when the space has no component count
///   here, or when a palette or a JPX <c>cmap</c> box remaps the channels (see below), and, for an ICC
///   profile, only when the library can read the profile as valid (see below); a profile it cannot read as
///   valid keeps the name, where the name fits. When none of those holds, the file is written with the name
///   the channel count chooses, as above, if that
///   name has as many components as there are colour channels, and refused otherwise. An enumerated
///   space outside the JPX baseline set, other than CMYK, is refused whatever the channels
///   are (see below). A box whose contents are under 4 bytes counts as a box and names no space (see below).</description></item>
///   <item><term>A JP2 file with two or more <c>colr</c> boxes, none naming a device space and at least one an
///   allowed space (see below)</term><description>the channel count chooses, as above. veraPDF 1.30.4 passes such
///   a file of one or three channels under PDF/A-2b with the name and fails it without; at four channels it
///   fails the file with the name too, on 6.2.4.3-3.</description></item>
///   <item><term>A JP2 file none of whose readable <c>colr</c> boxes is an allowed space (see
///   below)</term><description>refused.</description></item>
/// </list>
/// <para><b>A colour space is used only for colour channels it has the components for.</b> ISO 32000-2, 7.4.9,
/// says the number of "ordinary colour channels" shall match the number of components in the colour
/// space. ISO/IEC 15444-1, I.5.3.6, says a codestream that holds only colour channels in colour order has
/// no <c>cdef</c> box and that any other channel (an opacity channel, say) needs one with a complete list. This is
/// how the loader counts the colour channels, here and wherever another text of this library refers to them:
/// they are the channels that the image has and that a type 0 entry of its <c>cdef</c> box names, a channel named
/// twice counting once, and an entry that names no channel the image has describes nothing and is ignored
/// (I.5.3.6 bounds the channel number of an entry by no sentence). Opacity, premultiplied opacity and unspecified
/// entries are not counted. When there is no readable <c>cdef</c> box, every channel is a colour channel. A
/// <c>cdef</c> box that leaves a channel undescribed is not a complete list, which I.5.3.6 asks for. That clause
/// does not define "complete", so the loader reads such a box both ways and the file has two readings: the channels
/// that the box names with a type 0 entry, and every channel. This is a reading and not a quoted requirement, and
/// the loader creates no refusal from the incompleteness itself.
/// <b>A reading of an incomplete <c>cdef</c> box keeps the file only if the whole file is valid
/// under that same reading: the colour space of the file has that reading's colour-channel count,
/// and every colour channel of that reading is 1 to 38 bits deep (ISO 32000-2, 7.4.9).</b> The
/// loader tries the colour spaces it could use in turn, each over the readings with every channel
/// first, and keeps the first reading that passes both checks: the name chosen above and then,
/// where an enumerated <c>colr</c> box names CMYK (12), <c>DeviceCMYK</c>; or, for one <c>colr</c>
/// box that is not a device space, that box's space and then the name. The file is refused with
/// <see cref="InvalidDataException"/> when no reading passes, the message naming for each reading
/// only the checks it fails, and the ISO 19005-2 findings below are judged under the kept reading.
/// A box that describes every channel, and a file with no box, have one reading, judged the same
/// way, except that one reading which fails the name check is refused for the name alone, though its depth is
/// outside 1 to 38 too (the depth is judged once the name fits). A reading with no colour channel fails the name
/// check under every colour specification,
/// because a colour space has at least one component (ICC.1, Table 19, whose smallest, GRAY, has
/// one). The channels come from the <c>ihdr</c> box (from the codestream, when the <c>jp2h</c> box
/// has no usable <c>ihdr</c> box), and the space has to have exactly that many components.</para>
/// <para><b>A file with no allowed colour specification is refused</b> with <see cref="InvalidDataException"/>,
/// whatever the channels and the <c>ColorSpace</c> are. ISO 32000-2, 7.4.9, limits the image data to the JPX
/// baseline set of features except enumerated colour space 19, and ISO/IEC 15444-2:2004, M.9.2.4, asks of that set
/// at least one colour specification from a list. A colour specification is allowed when it is an ICC profile
/// (method 2 or 3) or an enumerated space of the baseline list other than 19 (sRGB 16, sRGB-grey 17, ROMM-RGB 21,
/// sYCC 18, e-sRGB 20, e-sYCC 24, CIELab 14), or CMYK (12), which 7.4.9 adds. The file is refused when it has
/// readable <c>colr</c> boxes and none is allowed: a lone enumerated space outside that set (the values 0 to 11,
/// 13, 15, 22, 23 and every value above 24, reserved ones included, and 19), a vendor or reserved method (any
/// METH other than 1, 2 and 3), or several boxes of those kinds. A box beside an allowed one does not matter. A
/// box whose contents are under 4 bytes (no METHDAT) counts toward the number of boxes and names no space, so
/// beside one non-device box it is the second box. The loader reads no METH from a box under 3 bytes. A box of exactly 3 bytes
/// holds METH, PREC and APPROX: its APPROX counts, and METH 1, 2 or 3 makes it an allowed colour specification, so a
/// vendor or CIEJab box beside it does not leave the file without one. A vendor method is read from a box of 4 bytes
/// or more (a lone 3-byte METH 9 box keeps its device name). The Conformance rule for ISO 19005-2, 6.2.8.3, does not
/// count a box under 4 bytes, so it and this loader differ on how many colour specifications such a file has. A METH 1 box of 4 to 6 bytes counts as a box and names no space, so it is a
/// colour specification of neither kind. A file with only boxes that name no space is not refused for them, and a
/// file with no <c>colr</c> box is not refused for the absence; the channel count chooses.</para>
/// <para><b>One <c>colr</c> box that is not a device space.</b> Where <c>ColorSpace</c> is left out, it is the lone
/// <c>colr</c> box that the colour channels are compared with: an enumerated space has the components that
/// ISO/IEC 15444-2:2004, Table M.25, gives its colour model, or ISO/IEC 15444-1, Table I.10, for 16, 17 and 18 (three
/// for sYCC, e-sRGB, ROMM-RGB, e-sYCC and CIELab, one for bi-level and greyscale, and so on), and an ICC profile has
/// the components of the data colour space in its header (ICC.1, Table 19). Table M.25 names the colour models of
/// sYCC, e-sRGB, ROMM-RGB and e-sYCC by reference to the documents that define them and does not state a count, so
/// those four counts rest on the models. When the channels do not fit the space, ISO 32000-2, 7.4.9, still allows
/// a name: a present <c>ColorSpace</c> replaces the colour specification in the data, and its components only have to
/// match the ordinary colour channels. So the file is written with the name the channel count chooses when that name
/// has as many components as there are colour channels, the bytes written before, and refused when it has not.
/// ISO/IEC 15444-1, I.5.3.6, ties the channels to the colours of the colour specification only inside its
/// <c>cdef</c> box, so a file with no such box is not refused for a count that differs from its space. An ICC
/// profile whose header is cut short, or names a colour space that Table 19 does not list, has no
/// component count here, so that space fits every reading that has a colour channel. A <c>cdef</c>
/// box too short for its own entry count is skipped, and the first one long enough is read. The
/// check looks at the <c>jp2h</c> box only: a JPX file's <c>jplh</c> box, which may define opacity
/// channels, is not read and is not written with the file. A file with a <c>pclr</c> box is not
/// checked against its channel count, because a palette changes what the channels are and the box
/// is not read: it keeps the name chosen above, or has no <c>ColorSpace</c> where it has one
/// <c>colr</c> box that is not a device space. So does a file with a <c>cmap</c> box and no
/// <c>pclr</c> box whose <c>ftyp</c> box names the JPX brand (<c>jpx </c> or <c>jpxb</c>): ISO/IEC
/// 15444-2:2004, M.5.1.2, numbers the channels by the <c>cmap</c> entries and no sentence there
/// ties the box to a palette. In a JP2 file such a <c>cmap</c> box is not allowed (ISO/IEC 15444-1,
/// I.5.3.4), and the file is judged by its channel count. An ICC profile is recognised by a
/// <c>colr</c> box of method 2 or 3; only the version, the device class and the colour space of its header are read.
/// Indexed colour spaces are not handled.</para>
/// <para><b>An ICC profile the library can read as valid</b> is one whose header holds a major version below 5 (byte 8),
/// a device class of <c>prtr</c>, <c>mntr</c>, <c>scnr</c> or <c>spac</c> (bytes 12 to 15) and a data colour space of
/// RGB, CMYK, GRAY or Lab (bytes 16 to 19); a profile that ends before byte 20 is not. The Conformance package's
/// <c>IccProfileRule</c> applies the same three tests, and veraPDF can fail a file on them (rule 6.2.4.2, test 1). A
/// lone ICC profile that passes is left to decide the colour space, as above. One that does not is written with the
/// name the channel count chooses, where that name has as many components as the colour channels, as at 2.3.3; where
/// it has not, the profile is treated as above, by its colour space. The library does not read the rest of the
/// profile.</para>
/// <para><b>DeviceCMYK needs a CMYK output intent under PDF/A.</b> A file written with <c>DeviceCMYK</c> fails ISO
/// 19005-2, 6.2.4.3, test 3 in veraPDF 1.30.4 ("DeviceCMYK colour space is used without CMYK output intent profile")
/// unless the document has a PDF/A output intent with a CMYK destination profile. That belongs to the document that
/// holds the image, not to this loader, and it applies to every four-channel file written with that name.</para>
/// <para><b>A JP2 file that passes those checks may still break ISO 19005-2, 6.2.8.3, and is passed
/// through.</b> The clause requires, when there is more than one colour specification, exactly one with
/// an APPROX of 1; a METH of 1, 2 or 3; 1, 3 or 4 colour channels; and one bit depth, from 1 to 38, for all the
/// colour channels. A file written with a name that was checked has 1, 3 or 4 colour channels, so the count is
/// reported only for a file written with no <c>ColorSpace</c>. The depths are read from the <c>bpcc</c> box, else
/// from the codestream's <c>SIZ</c> marker when the loader had to take the dimensions from it (a bare codestream, a
/// JP2 file with no <c>jp2h</c> box or no usable <c>ihdr</c> box), else from the <c>ihdr</c> box, which gives no
/// depth when its BPC field is 255 and there is no <c>bpcc</c> box; a file with a palette or a JPX <c>cmap</c> box
/// is not compared. ISO 32000-2, 7.4.9, requires none of the first four. It does require bits per sample "between
/// 1 to 38 inclusive", so <b>a file is refused when every reading that its name fits has a colour channel
/// deeper than 38 bits</b> (the principle above), with <see cref="InvalidDataException"/>, in every document, and the
/// depths of a file with a palette or a JPX <c>cmap</c> box are not read for that either. <b>A file whose <c>bpcc</c>
/// box has a number of entries other than the channel count is refused</b>, with <see cref="InvalidDataException"/>, in
/// every document, whatever depths its entries hold and before anything else about its colour specifications is judged,
/// so a wrong count is the refusal named when a vendor box, or a name that does not fit, would be too: ISO/IEC 15444-1,
/// I.5.3.2, gives one entry per channel, and ISO 32000-2, 7.4.9, requires JPX file structures in a PDF file to conform
/// to the JPEG 2000 specification. The channel count is the <c>ihdr</c> box's, or the codestream's where the loader
/// takes the dimensions from it, and a file with a palette is judged the same way. This loader neither refuses nor
/// reports the other findings. A
/// <c>VellumPdf.Layout</c> save reports them under a PDF/A-2 claim as
/// <c>LayoutDiagnosticCode.JpxImageNotAllowedByPdfA</c>, and strict mode refuses it. A document built on
/// this loader and <c>VellumPdf.Kernel</c> alone has no such report. <b>Do not pass</b> such a file to a
/// PDF/A document: 3.0 will refuse it where the image is created, and #474 tracks the report from the
/// loaders.</para>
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
    private const uint BoxTypeCdef = 0x63646566; // "cdef" (channel definition)
    private const uint BoxTypeCmap = 0x636D6170; // "cmap" (component mapping)
    private const uint BoxTypeJplh = 0x6A706C68; // "jplh" (compositing layer header, JPX only)
    private const uint BrandJpx = 0x6A707820;    // "jpx "
    private const uint BrandJpxBaseline = 0x6A707862; // "jpxb"
    private const uint BoxTypeJp2c = 0x6A703263; // "jp2c" (contiguous codestream)

    // JPEG 2000 SOC marker (start of codestream).
    private const ushort MarkerSOC = 0xFF4F;
    // JPEG 2000 SIZ marker (image and tile size).
    private const ushort MarkerSIZ = 0xFF51;
    // The SIZ marker's Rsiz field. ISO/IEC 15444-1, Table A.10, gives bit 15 the meaning of
    // capabilities from Part 2 and bit 14 the meaning of extended capabilities through a CAP marker.
    // ISO/IEC 15444-2:2004, Table A.2, names the Part 2
    // capability bits, and M.9.2.3 limits the JPX baseline codestream to Part 1 plus the
    // irreversible decorrelation and non-linearity extensions. Bit 8 (multiple component
    // transformation) therefore passes: the baseline allows its restricted decorrelation, whose
    // limits (the MCC and MCO fields) are not checked here. Bits 2, 3 and 9 are "useful"
    // capabilities, which a reader may ignore, so they pass too.
    private const int RsizPart2Bit = 0x8000;
    private const int RsizExtendedBit = 0x4000;
    // The Table A.2 "required to decode" bits other than bit 8: 0 variable DC offset, 1 variable
    // scalar quantization, 4 single sample overlap, 5 arbitrary decomposition style, 6 arbitrary
    // transformation kernel, 7 whole sample symmetric kernel, 10 arbitrary shaped ROI, 11
    // precinct-dependent quantization.
    private const int RsizRequiredNonBaselineBits = 0x0CF3;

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
    /// <see cref="ImageLimits.MaxPixels"/>, or when the codestream's <c>Rsiz</c> requires a Part 2
    /// capability outside the JPX baseline set or has the extended capabilities bit (0x4000) set.
    /// Also for a bare codestream, or a JP2 file with no <c>jp2h</c> box, with a channel count
    /// other than 1, 3 or 4, for a JP2 file with a <c>jp2h</c> box whose colour channels the colour
    /// space does not fit, whether a device name or the lone <c>colr</c> box (see the class
    /// summary), for a JP2 file none of whose readable <c>colr</c> boxes is an allowed colour
    /// specification, for a JP2 file with a colour channel deeper than 38 bits, and for a JP2 file
    /// whose <c>bpcc</c> box has a number of entries other than the channel count (the class
    /// summary says what each is).
    /// </exception>
    /// <remarks>
    /// <b>A channel count that no device colour space has is refused</b> for a bare codestream and
    /// for a JP2 file with no <c>jp2h</c> box, because the loader describes them to PDF with a
    /// <c>colr</c> box it writes, and ISO 32000-2, 7.4.9, says the ordinary colour channels shall
    /// match the components of the colour space. <b>Colour channels that the device name written
    /// does not fit are refused</b> for a JP2 file with a <c>jp2h</c> box too, as the class summary
    /// says: the class summary says which channels are colour channels, and the name must have that
    /// many components. Where <c>ColorSpace</c> is left out, because the file has exactly one
    /// <c>colr</c> box that is not a device space, the colour channels have to match the components
    /// of that box's space or of the name the channel count chooses, with the exceptions that the
    /// class summary states. <b>A JP2 file none of whose readable <c>colr</c> boxes is an allowed
    /// colour specification is refused</b>, as is one with a colour channel deeper than 38 bits or
    /// a <c>bpcc</c> box of a wrong entry count: no <c>ColorSpace</c> makes any of them valid. A
    /// file with CIEJab beside an ICC profile or another allowed space is not refused for it, and
    /// is written with the name the channel count chooses. The class summary lists what is written
    /// for each colour specification and what counts as allowed.
    /// <para><b>A codestream whose <c>Rsiz</c> requires a Part 2 capability outside the JPX
    /// baseline set is refused, and so is one with the extended capabilities bit set.</b> The call
    /// throws <see cref="InvalidDataException"/> naming the <c>Rsiz</c> value, because ISO 32000-2,
    /// 7.4.9, limits the data of an image XObject to the JPX baseline set of features, and ISO/IEC
    /// 15444-2, M.9.2.3, defines that set as Part 1 plus only the irreversible decorrelation and
    /// non-linearity extensions. With bit 15 (Part 2 capabilities) set, the call refuses when any
    /// of bits 0, 1, 4, 5, 6, 7, 10 or 11 is set, the capabilities that ISO/IEC 15444-2, Table A.2,
    /// says are required to decode. It refuses when bit 14 is set, which marks extended
    /// capabilities through a CAP marker (ISO/IEC 15444-1, Table A.10).
    /// Bit 15 alone, the "useful" bits 2, 3 and 9, and bit 8 (multiple component transformation)
    /// pass. Bit 8 passes because the baseline allows the irreversible decorrelation
    /// transformation; the limits it puts on the MCC and MCO marker segments are not checked, so
    /// <b>do not pass</b> a codestream whose multiple component transformation goes beyond them and
    /// expect a refusal. <b>The bits are read in three cases</b>: from a bare codestream, whose
    /// marker segments are scanned until SIZ; from the <c>jp2c</c> box of a JP2 file whose codestream starts
    /// with SOC and then SIZ, whatever the <c>jp2h</c> box holds; and from the SIZ found by the same scan in
    /// a JP2 file whose dimensions the loader takes from the codestream, because it has no <c>jp2h</c> box or
    /// no usable <c>ihdr</c> box (one that is absent, or whose height or width is 0). A JP2 file with a usable
    /// <c>ihdr</c> box whose codestream does not start with SOC and SIZ is not examined.
    /// This loader does not decode, so a codestream that uses a feature outside the baseline set
    /// without signalling it in <c>Rsiz</c> passes through.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="jpx"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="jpx"/> is empty.</exception>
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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="jpx"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="jpx"/> is empty.</exception>
    /// <exception cref="InvalidDataException">
    /// Thrown when the data is malformed, truncated, or its dimensions exceed
    /// <see cref="ImageLimits.MaxPixels"/>, or when the codestream's <c>Rsiz</c> requires a Part 2
    /// capability outside the JPX baseline set or has the extended capabilities bit (0x4000) set.
    /// Also for a bare codestream, or a JP2 file with no <c>jp2h</c> box, with a channel count
    /// other than 1, 3 or 4, for a JP2 file with a <c>jp2h</c> box whose colour channels the colour
    /// space does not fit, whether a device name or the lone <c>colr</c> box (see the class
    /// summary), for a JP2 file none of whose readable <c>colr</c> boxes is an allowed colour
    /// specification, for a JP2 file with a colour channel deeper than 38 bits, and for a JP2 file
    /// whose <c>bpcc</c> box has a number of entries other than the channel count (the class
    /// summary says what each is).
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// Thrown when <paramref name="options"/> requests <see cref="ImageDecodeMode.DecodeToRaster"/>.
    /// Full JPEG 2000 decode (DWT + EBCOT + MQ arithmetic) is not yet supported; use
    /// <see cref="ImageDecodeMode.Passthrough"/> instead.
    /// </exception>
    /// <remarks>
    /// A codestream whose <c>Rsiz</c> requires a Part 2 capability outside the JPX baseline set, or
    /// has bit 14 set, is refused, as for <see cref="Load(byte[])"/>, which also says what is and
    /// is not checked.
    /// <para><see cref="ImageLoadOptions.BitDepth"/> is ignored: the codestream is not decoded.</para>
    /// <para><b>Do not rely on</b> the written <c>/BitsPerComponent</c>. It comes from the file's
    /// headers, not from the samples, and ISO 32000-2, 8.9.5, Table 87 has a reader ignore it for
    /// <c>/JPXDecode</c> data.</para>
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

        var (width, height, components, bpc, depths) = ParseSizFromCodestream(data, offset: 0);

        ImageLimits.ValidateDimensions("JPEG 2000", width, height);
        RefuseUnmatchableChannelCount(components);

        var enumCs = EnumCsForComponents(components);
        var cs = InferColorSpace(components, enumCs);
        var survey = new ColrSurvey { CodestreamDepths = depths };
        survey.RefuseDepthOutsideRange(components);

        // A bare codestream carries no JP2 boxes, so PDF/A-2 clause 6.2.8.3 — which reads the
        // colour-channel count and bit depth from the JP2 ihdr/colr boxes, not the SIZ marker —
        // would see 0/0. Wrap the codestream verbatim in a minimal JP2 so the image is
        // conformant. The codestream bytes are unchanged: lossless passthrough.
        var jp2 = BuildMinimalJp2(width, height, components, bpc, enumCs, MakeBox(BoxTypeJp2c, data));
        return new PdfImageXObject(width, height, jp2, PdfName.JPXDecode, cs, bpc)
        {
            Jp2Findings = survey.Findings(components),
        };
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
        var channelsFromSiz = false;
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
                        colr.JpxBranded = HasJpxBrand(data, boxPayloadOffset, boxPayloadLength);
                    }
                    break;

                case BoxTypeJplh:
                    // JPX only: the compositing layer header may hold an opacity or channel definition box. It is
                    // not carried into the file written, so only its presence is noted, for the refusal message.
                    colr.HasCompositingLayerHeader = true;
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
            var (w, h, c, b, d) = ParseSizFromCodestream(data, jp2cPayloadOffset);
            width = w;
            height = h;
            nc = c;
            bpc = b;
            channelsFromSiz = true;
            colr.CodestreamDepths = d;
        }

        ImageLimits.ValidateDimensions("JPEG 2000 (JP2)", width, height);

        // With no jp2h box the loader writes the colr box itself, from the channel count alone.
        if (jp2hBoxStart < 0)
            RefuseUnmatchableChannelCount(nc);
        // Before the colour space: the readings read the depths of a bpcc box, which gives one
        // depth per channel only when it has one entry per channel, and a file with the wrong
        // count is refused for that count.
        colr.RefuseBpccCountNotNc(nc);
        var cs = ColorSpaceOf(nc, channelsFromSiz, colrEnum, colr);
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
            jp2 = BuildMinimalJp2(width, height, nc, bpc, colrEnum ?? EnumCsForComponents(nc), jp2cBox);
        }

        colr.RefuseDepthOutsideRange(nc);

        // What the loader passes through but PDF/A-2 6.2.8.3 does not allow is recorded for the Layout
        // package, which reports it under a PDF/A claim; the Kernel writes the image either way.
        return new PdfImageXObject(width, height, jp2, PdfName.JPXDecode, cs, bpc)
        {
            Jp2Findings = colr.Findings(nc),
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
                    colr.IhdrBpc = data[subPayloadOffset + 10];
                    break;

                case BoxTypeColr:
                    TryParseColr(data, subPayloadOffset, subPayloadLength, ref colrEnum, colr);
                    break;

                case BoxTypeBpcc:
                    // One byte per channel: the depth less one in the low 7 bits, and the sign in the top bit.
                    colr.Bpcc ??= data[subPayloadOffset..(subPayloadOffset + subPayloadLength)];
                    break;

                case BoxTypePclr:
                    // A palette turns the stored channels into colour channels, so the ihdr channel count
                    // no longer says how many colour channels there are. The box is not read.
                    colr.HasPalette = true;
                    break;

                case BoxTypeCmap:
                    colr.HasCmap = true;
                    break;

                case BoxTypeCdef:
                    TryParseCdef(data, subPayloadOffset, subPayloadLength, colr);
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
        // Every box counts toward the number of boxes, because a file whose device name hid a box with no METHDAT
        // (ISO/IEC 15444-2:2004, M.11.7.2 says METHDAT may not be empty) at 2.3.3 must keep that name. Fewer than 4
        // bytes hold no METHDAT, so such a box names no space and flags no vendor method. A box of 3 bytes holds METH, PREC and
        // APPROX (ISO/IEC 15444-2:2004, M.11.7.2, Figure M.16): its APPROX counts, and METH 1, 2 or 3 makes it an allowed colour
        // specification, which the 2.3.3 loader also read. The vendor reading starts at 4 bytes, because a lone
        // 3-byte METH 9 box was written with its device name at 2.3.3 and veraPDF passes the file.
        colr.Boxes++;
        if (length >= 3 && data[offset + 2] == 1)
            colr.Approx1Boxes++;
        if (length < 4)
        {
            if (length == 3 && data[offset] is 1 or 2 or 3)
                colr.AllowedBoxes++;
            return;
        }

        var meth = data[offset];
        if (meth is not (1 or 2 or 3))
        {
            colr.OtherMethod = true;
            colr.NotAllowed.Add($"a vendor or reserved colour specification (method {meth})");
        }
        if (meth == 1 && length >= 7)
        {
            // Enumerated colour space method: 4-byte enum value follows METH/PREC/APPROX.
            colrEnum = (int)ReadUInt32Be(data, offset + 3);
            colr.Enumerated.Add(colrEnum.Value);
            if (!IsAllowedEnumerated(colrEnum.Value))
                colr.NotAllowed.Add($"enumerated colour space {(uint)colrEnum.Value}");
            else
                colr.AllowedBoxes++;
        }
        else if (meth is 2 or 3)
        {
            // METH 2 and 3 carry an ICC profile. Only its presence and the data colour space of its header are
            // read (ICC.1, 7.2.6: bytes 16 to 19 of the profile, which starts after METH, PREC and APPROX).
            colr.AllowedBoxes++;
            colr.HasIccProfile = true;
            colr.IccComponents = length >= 3 + 20 ? IccComponentsOf(ReadUInt32Be(data, offset + 3 + 16)) : null;
            colr.IccHeaderValid = length >= 3 + 20 && IccHeaderPasses(data, offset + 3);
        }
    }

    // Whether the header of an ICC profile that starts at profile passes the three tests of IccProfileRule in the
    // Conformance package, which veraPDF can fail a file on (rule 6.2.4.2, test 1): a major version below 5 (byte 8), a
    // device class of prtr, mntr, scnr or spac (bytes 12 to 15), and a data colour space of RGB, CMYK, GRAY or Lab
    // (bytes 16 to 19). A profile that fails them keeps the device name where that name fits (see LoneSpace).
    private static bool IccHeaderPasses(byte[] data, int profile)
    {
        var deviceClass = ReadUInt32Be(data, profile + 12);
        var space = ReadUInt32Be(data, profile + 16);
        return data[profile + 8] < 5
            && deviceClass is 0x70727472 or 0x6D6E7472 or 0x73636E72 or 0x73706163          // prtr, mntr, scnr, spac
            && space is 0x52474220 or 0x434D594B or 0x47524159 or 0x4C616220;               // RGB, CMYK, GRAY, Lab
    }

    // The number of components of an ICC data colour space (ICC.1, Table 19), or null for a signature that table does
    // not list.
    private static int? IccComponentsOf(uint signature) => signature switch
    {
        0x47524159 => 1,                                                   // GRAY
        0x58595A20 or 0x4C616220 or 0x4C757620 or 0x59436272 or 0x59787920 // XYZ, Lab, Luv, YCbr, Yxy
            or 0x52474220 or 0x48535620 or 0x484C5320 or 0x434D5920        // RGB, HSV, HLS, CMY
            or 0x33434C52 => 3,                                            // 3CLR
        0x434D594B or 0x34434C52 => 4,                                     // CMYK, 4CLR
        0x32434C52 => 2,                                                   // 2CLR
        _ => NColourComponents(signature),                                 // 5CLR to 9CLR, ACLR to FCLR
    };

    private static int? NColourComponents(uint signature)
    {
        if ((signature & 0x00FFFFFF) != 0x434C52)
            return null;
        var digit = (int)(signature >> 24);
        return digit is >= '5' and <= '9' ? digit - '0' : digit is >= 'A' and <= 'F' ? digit - 'A' + 10 : null;
    }

    // The number of components of an enumerated colour space that a lone colr box may name, which is a baseline space
    // other than the device spaces 12, 16 and 17 and other than CIEJab (see LoneSpace and IsAllowedEnumerated): CIELab
    // (14, "the three components" in ISO/IEC 15444-2:2004, Table M.25) and sYCC (18), e-sRGB (20), ROMM-RGB (21) and
    // e-sYCC (24), which Table M.25 names by reference to the documents that define them and so gives no count; their
    // colour models (a luma and two chroma channels, or red, green and blue) have three.
    private static int EnumeratedComponentsOf(int value) => value switch
    {
        14 or 18 or 20 or 21 or 24 => 3,
        _ => throw new InvalidOperationException($"Enumerated colour space {value} is not a lone baseline space."),
    };

    // cdef payload: N(2), then N entries of Cn(2) Typ(2) Asoc(2). Typ 0 is an ordinary colour channel; opacity,
    // premultiplied opacity and unspecified entries are not counted. A box too short for its own N is skipped, so
    // the first box long enough is the one read and a file with none is judged by its channel count alone. Which
    // channels the entries cover decides later which readings of the colour channels the file has
    // (ColrSurvey.Readings).
    private static void TryParseCdef(byte[] data, int offset, int length, ColrSurvey colr)
    {
        if (colr.OrdinaryChannels is not null)
            return;
        if (length < 2 || length < 2 + 6 * ReadUInt16Be(data, offset))
        {
            colr.HasUnreadableCdef = true;
            return;
        }
        var entries = ReadUInt16Be(data, offset);
        var ordinary = new List<int>();
        var described = new HashSet<int>();
        for (var i = 0; i < entries; i++)
        {
            var channel = ReadUInt16Be(data, offset + 2 + 6 * i);
            described.Add(channel);
            if (ReadUInt16Be(data, offset + 2 + 6 * i + 2) == 0)
                ordinary.Add(channel);
        }
        colr.OrdinaryChannels = ordinary;
        colr.DescribedChannels = described;
    }

    // ftyp payload: BR(4) MinV(4) then the compatibility list CL(4) each. A file is a JPX file, not only a JP2 file,
    // when its brand or any compatible brand is "jpx " or "jpxb" (ISO/IEC 15444-2:2004, M.9.2).
    private static bool HasJpxBrand(byte[] data, int offset, int length)
    {
        for (var at = 0; at + 4 <= length; at += at == 0 ? 8 : 4)
        {
            var brand = ReadUInt32Be(data, offset + at);
            if (brand is BrandJpx or BrandJpxBaseline)
                return true;
        }
        return false;
    }

    // One way of reading which channels of the image are colour channels, as the class summary of JpxImageLoader
    // states once. Label says which, for a refusal message.
    private sealed record ColourReading(string Label, int[] Channels)
    {
        public int Count => Channels.Length;
    }

    // What the jp2h box of a JP2 file holds: the number of colr boxes and how many of them have an APPROX of 1,
    // whether any colr box has a method other than 1, 2 or 3, every enumerated colour space in file order,
    // whether any box carries an ICC profile and its components, whether there is a palette or a cmap box, the bpcc
    // entries, the ihdr bit depth byte, and the channels the first readable cdef box marks as ordinary colour
    // channels (null when there is none). colrEnum above keeps the last enumerated value, as it always has.
    private sealed class ColrSurvey
    {
        // ISO 32000-2, 7.4.9: bits per sample "between 1 to 38 inclusive".
        private const int MaxDepth = 38;

        private ColourReading[]? _readings;

        public int Boxes { get; set; }
        public int Approx1Boxes { get; set; }
        public int AllowedBoxes { get; set; }
        public List<string> NotAllowed { get; } = [];
        public bool OtherMethod { get; set; }
        public List<int> Enumerated { get; } = [];
        public bool HasIccProfile { get; set; }
        public int? IccComponents { get; set; }
        public bool IccHeaderValid { get; set; }
        public bool HasPalette { get; set; }
        public bool HasCmap { get; set; }
        public bool JpxBranded { get; set; }
        public bool HasCompositingLayerHeader { get; set; }
        public bool HasUnreadableCdef { get; set; }
        public byte[]? Bpcc { get; set; }
        public int? IhdrBpc { get; set; }
        public int[]? CodestreamDepths { get; set; }
        public List<int>? OrdinaryChannels { get; set; }
        public HashSet<int>? DescribedChannels { get; set; }

        // The colour channel count of a file written with no ColorSpace, for the PDF/A report.
        public int? UnnamedColourChannels { get; set; }

        // The reading under which the file is kept: the first that passes the name check of the path taken and the
        // depth check. Null until a path has chosen one; the first reading stands in for it then.
        public ColourReading? Kept { get; set; }

        // A pclr box, or in a JPX file a cmap box alone (ISO/IEC 15444-2:2004, M.5.1.2 numbers the channels by the
        // cmap entries and no sentence ties the box to a pclr box there), changes which stored components the
        // channels are. Neither box is read, so the ihdr and bpcc entries say nothing about the colour channels.
        // In a JP2 file a cmap box without a pclr box is not allowed (ISO/IEC 15444-1, I.5.3.4) and is judged by the
        // channel count like any other.
        public bool ChannelsRemapped => HasPalette || (HasCmap && JpxBranded);

        // ISO 32000-2, 7.4.9, limits image data to the JPX baseline set of features except enumerated colour space 19,
        // and ISO/IEC 15444-2:2004, M.9.2.4, makes the baseline ask for at least one colour specification from its
        // list: an enumerated space of IsAllowedEnumerated or an ICC profile (METH 2 or 3). So a file whose readable
        // colr boxes are all outside that list is not valid in a PDF file whatever ColorSpace says, and is refused.
        // A box under 3 bytes holds no METH. A box of 3 bytes holds one, and METH 1, 2 or 3 makes it allowed, though it
        // names no space. A vendor or reserved method is read from 4 bytes. A METH 1 box of 4 to 6 bytes holds no
        // enumerated value and is neither allowed nor not allowed (TryParseColr). A file is refused here only when a
        // box is not allowed and none is allowed.
        public void RefuseNoAllowedColourSpecification()
        {
            if (AllowedBoxes > 0 || NotAllowed.Count == 0)
                return;
            var which = NotAllowed.Count == 1
                ? "its only colour specification is " + NotAllowed[0]
                : "none of its colour specifications is one that image data may use (" +
                    string.Join(", ", NotAllowed) + ")";
            throw new InvalidDataException(
                $"JP2 file: {which}, and ISO 32000-2, 7.4.9, allows image data in a PDF file only the JPX baseline " +
                "set of ISO/IEC 15444-2:2004, M.9.2.4, other than enumerated colour space 19 (CIEJab), plus CMYK (12), " +
                "so a file needs an allowed colour specification: CMYK (12), an ICC profile, or enumerated 14, 16, 17, " +
                "18, 20, 21 or 24, and no ColorSpace makes the file valid.");
        }

        // Whether the usable cdef box describes every channel the image has (with any type), which is the one case
        // in which the box is a complete list in the sense of the class summary.
        public bool CdefDescribesEveryChannel(int channels)
        {
            if (OrdinaryChannels is null || DescribedChannels is null)
                return false;
            for (var channel = 0; channel < channels; channel++)
                if (!DescribedChannels.Contains(channel))
                    return false;
            return true;
        }

        // The readings of the colour channels, as the class summary of JpxImageLoader states once. No readable cdef
        // box: every channel, one reading. A box that describes every channel: the channels that a type 0 entry
        // names (distinct, and only those the image has), one reading. A box that leaves a channel undescribed: both,
        // every channel first. The first reading of the list is the one a name is tried against first.
        public IReadOnlyList<ColourReading> Readings(int channels)
        {
            if (_readings is not null)
                return _readings;
            int[] every = [.. Enumerable.Range(0, channels)];
            if (OrdinaryChannels is null)
                return _readings = [new ColourReading("counting every channel", every)];
            int[] named = [.. OrdinaryChannels.Where(c => c < channels).Distinct()];
            return _readings = CdefDescribesEveryChannel(channels)
                ? [new ColourReading("counting those its cdef box names", named)]
                : [new ColourReading("counting every channel", every),
                    new ColourReading("counting those the box names", named)];
        }

        // The first reading whose colour-channel count the path accepts (nameFits) and, when the file has more than
        // one reading, whose colour channels are all 1 to 38 bits deep. A file with one reading is judged on depth
        // afterwards (RefuseDepthOutsideRange), so a name that fits no count is reported before the depth is.
        public ColourReading? FirstValid(int channels, Func<ColourReading, bool> nameFits)
        {
            var readings = Readings(channels);
            return readings.FirstOrDefault(r => nameFits(r) && (readings.Count == 1 || DepthOutsideRange(r, channels) is null));
        }

        // What the refusal says when no reading is valid: for each reading, the checks it fails. nameFailure gives the
        // failed name check of a reading, or null when the name fits it.
        public string FailuresPerReading(int channels, Func<ColourReading, string?> nameFailure) =>
            string.Join("; ", Readings(channels).Select(r =>
            {
                var failures = new List<string>();
                if (nameFailure(r) is { } name)
                    failures.Add(name);
                if (DepthOutsideRange(r, channels) is { } deep)
                    failures.Add(DepthSentence(deep));
                return $"{r.Label} ({r.Count} colour channel{(r.Count == 1 ? "" : "s")}), {string.Join(" and ", failures)}";
            }));

        // The name-match citation closes a refusal only when a reading failed the name check; a
        // refusal on depth alone cites the depth clause in its own sentence.
        public string NameMatchCitation(int channels, Func<ColourReading, string?> nameFailure) =>
            Readings(channels).Any(r => nameFailure(r) is not null)
                ? " (ISO 32000-2, 7.4.9: the ordinary colour channels shall match the components " +
                    "of the colour space)"
                : "";

        public static string DepthSentence(int deepest) =>
            $"a colour channel is {deepest} bits deep, and ISO 32000-2, 7.4.9, allows bits per sample from 1 to 38 inclusive";

        // What ISO 19005-2, 6.2.8.3, does not allow and this loader passes through, judged under the reading that is
        // kept. The depths of a file whose channels are remapped are not judged, because its colour channels are not
        // read.
        public Jp2Findings Findings(int channels)
        {
            var found = Jp2Findings.None;
            if (Boxes > 1 && Approx1Boxes != 1)
                found |= Jp2Findings.ColourSpecificationApprox;
            if (OtherMethod)
                found |= Jp2Findings.ColourMethod;
            if (UnnamedColourChannels is not (null or 1 or 3 or 4))
                found |= Jp2Findings.ColourChannelCount;
            if (DepthsOf(Kept ?? Readings(channels)[0], channels) is { } depths && depths.Distinct().Count() > 1)
                found |= Jp2Findings.ColourDepths;
            return found;
        }

        // ISO/IEC 15444-1, I.5.3.2: a bpcc box has one entry per component, so its entry count equals the ihdr NC
        // (the codestream's component count when the jp2h box has no usable ihdr box). ISO 32000-2, 7.4.9, wants a
        // JPX file in a PDF file to conform to the JPEG 2000 specification, so a box of any other count is refused,
        // whatever depths its entries hold. A palette does not change the rule, which compares the box with the ihdr NC.
        public void RefuseBpccCountNotNc(int channels)
        {
            if (Bpcc is { } bpcc && bpcc.Length != channels)
                throw new InvalidDataException(
                    $"JP2 file: its bpcc box has {Plural(bpcc.Length, "entry", "entries")} " +
                    $"and the image has {Channels(channels)}, so it is not " +
                    "a conforming JP2 file (ISO/IEC 15444-1, I.5.3.2: one entry per channel), and ISO 32000-2, 7.4.9, " +
                    "requires JPX file structures in a PDF file to conform to the JPEG 2000 specification.");
        }

        // ISO 32000-2, 7.4.9, allows bits per sample from 1 to 38 inclusive. A file with one reading is refused when
        // a colour channel of it is deeper than that; a file with two readings has been kept only under one whose
        // channels are all in range (FirstValid), so there is nothing left to refuse here.
        public void RefuseDepthOutsideRange(int channels)
        {
            if (ChannelsRemapped)
                return;
            if (DepthOutsideRange(Kept ?? Readings(channels)[0], channels) is { } deep)
                throw new InvalidDataException($"JP2 file: {DepthSentence(deep)}.");
        }

        // The deepest colour channel of a reading when it is deeper than 38 bits, else null.
        private int? DepthOutsideRange(ColourReading reading, int channels) =>
            DepthsOf(reading, channels) is { } depths && depths.Max() > MaxDepth ? depths.Max() : null;

        // The bit depth is the low 7 bits of a bpcc entry or an Ssiz byte, plus one (the top bit is the sign). Only
        // the channels of the reading count. The bpcc box has one entry per channel here, because
        // RefuseBpccCountNotNc runs before any depth is read and has refused any other count. The
        // depths come from the bpcc box, else from the codestream when the loader had to read the
        // dimensions from it, else from the ihdr box, which holds one depth for all channels. A
        // depth the file gives only in the codestream while its ihdr box says otherwise is not
        // compared. Null when the file gives no depth, or the reading has no channel.
        private int[]? DepthsOf(ColourReading reading, int channels)
        {
            if (ChannelsRemapped)
                return null;
            int[]? perChannel = Bpcc is { } bpcc ? [.. bpcc.Select(b => (b & 0x7F) + 1)] : CodestreamDepths;
            if (perChannel is null)
                return IhdrBpc is { } raw and not 0xFF && reading.Count > 0 ? [(raw & 0x7F) + 1] : null;
            int[] depths = [.. reading.Channels.Where(i => i < perChannel.Length).Select(i => perChannel[i])];
            return depths.Length == 0 ? null : depths;
        }
    }

    // ── SIZ marker parsing ────────────────────────────────────────────────────

    /// <summary>
    /// Scans forward from <paramref name="offset"/> (which must point at an SOC marker FF4F)
    /// to find the SIZ marker (FF51) and parses width, height, component count, and the bit depth of
    /// every component.
    /// </summary>
    private static (int width, int height, int components, int bpc, int[] depths)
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
        if ((rsiz & RsizExtendedBit) != 0)
            throw new InvalidDataException(
                $"JPEG 2000 codestream: Rsiz 0x{rsiz:X4} has the extended capabilities bit (0x4000) set. " +
                "A PDF image XObject is limited to the JPX baseline set of features (ISO 32000-2, 7.4.9).");
        if ((rsiz & RsizPart2Bit) != 0 && (rsiz & RsizRequiredNonBaselineBits) != 0)
            throw new InvalidDataException(
                $"JPEG 2000 codestream: Rsiz 0x{rsiz:X4} requires Part 2 capabilities " +
                $"(bits 0x{rsiz & RsizRequiredNonBaselineBits:X4}) outside the JPX baseline set. " +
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
    private static (int width, int height, int components, int bpc, int[] depths) ParseSiz(byte[] data, int pos)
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

        // Every component's depth, as far as the segment reaches, for the PDF/A report (ISO/IEC 15444-1, Table A.11).
        var depths = new List<int>(csiz);
        for (var c = 0; c < csiz && ssizOffset + 3 * c < pos + lsiz; c++)
            depths.Add((data[ssizOffset + 3 * c] & 0x7F) + 1);

        return (width, height, csiz, bpc, [.. depths]);
    }

    // ── Colour space inference ────────────────────────────────────────────────

    // The /ColorSpace of an image from a JP2 file, or null to leave it out so the colour specification
    // in the JPEG 2000 data decides (ISO 32000-2, 7.4.9: a ColorSpace that is present replaces that
    // specification, and the ordinary colour channels have to match its components).
    //   - A device space among the enumerated ones (12, 16, 17): the name this loader has always chosen,
    //     from the last enumerated value or the channel count.
    //   - No colour specification that a PDF file may use (ColrSurvey.RefuseNoAllowedColourSpecification), CIEJab
    //     alone among them: refused first, because no ColorSpace makes such a file valid.
    //   - Exactly one colr box that holds an ICC profile or an enumerated value, and names no device
    //     space: left out. A device name would make a reader take the samples as device samples. The colour
    //     channels must still have as many components as that space (CheckLoneSpace). A profile whose header fails
    //     IccHeaderPasses keeps the device name where that name fits (LoneSpace).
    //   - Anything else (two or more colr boxes and none a device space, a single vendor or malformed
    //     box, or no colr box): the name this loader has always chosen, from the channel count. For two
    //     or more boxes veraPDF 1.30.4 passes the file under PDF/A-2b at 1 and 3 channels with the name
    //     and fails it, on 6.2.8.3-2 and 6.2.8.3-3, without it, because none of the boxes has an APPROX of 1.
    // A name is written only where the channels fit it; see FitChannels.
    private static ImageColorSpace? ColorSpaceOf(int channels, bool channelsFromSiz, int? colrEnum, ColrSurvey colr)
    {
        colr.RefuseNoAllowedColourSpecification();
        if (colr.Enumerated.Exists(e => e is ColrEnumCmyk or ColrEnumSRgb or ColrEnumGreyscale))
            return FitChannels(InferColorSpace(channels, colrEnum), channels, channelsFromSiz, colr,
                colr.Enumerated.Contains(ColrEnumCmyk));
        if (colr.Boxes == 1 && (colr.HasIccProfile || colr.Enumerated.Count == 1))
            return LoneSpace(channels, channelsFromSiz, colrEnum, colr);
        return FitChannels(InferColorSpace(channels, colrEnum), channels, channelsFromSiz, colr, false);
    }

    // The one colr box of a file names an ICC profile or an enumerated space other than 12, 16 and 17, and is a space
    // that image data may use (RefuseNoAllowedColourSpecification has refused the others). Two cases, each tried over
    // the readings of the colour channels (ColrSurvey.FirstValid: the principle of the class summary):
    //   - A reading valid for the file has as many colour channels as the space has components, or the space has no
    //     count here (an ICC profile whose header cannot be read or names no listed space), and the reading has a
    //     colour channel at all: ColorSpace is left out so the colour specification of the file decides (7.4.9: with no
    //     ColorSpace the colour space information in the data is used). The count of that reading is kept for the
    //     PDF/A report, which allows only 1, 3 or 4 colour channels.
    //   - None does: the device name this loader has always chosen from the channel count, when that name has as many
    //     components as the colour channels of a valid reading (7.4.9: a present ColorSpace replaces the specification
    //     in the data, and the ordinary colour channels shall match its components, so that file is valid).
    //     ISO/IEC 15444-1, I.5.3.6, ties the channels to the colours of the colour specification only where a cdef box
    //     exists, so a file with none is not refused for a count that differs from its space. Otherwise no name fits,
    //     the file written before was invalid, and it is refused.
    // A file whose channels are remapped (ChannelsRemapped) has its colour channels unread and is left out as well.
    private static ImageColorSpace? LoneSpace(int channels, bool channelsFromSiz, int? colrEnum, ColrSurvey colr)
    {
        // A profile whose header fails IccHeaderPasses keeps the device name this loader has always chosen, where that
        // name fits the colour channels.
        var damagedIcc = colr.HasIccProfile && !colr.IccHeaderValid;
        if (colr.ChannelsRemapped)
            return damagedIcc ? InferColorSpace(channels, colrEnum) : null;
        var components = colr.HasIccProfile ? colr.IccComponents : EnumeratedComponentsOf(colr.Enumerated[0]);
        var named = InferColorSpace(channels, colrEnum);
        // A reading with no colour channel fits no space, whether or not the space has a count here: every colour
        // space has at least one component (ICC.1, Table 19, whose smallest is GRAY with one), and 7.4.9 wants the
        // ordinary colour channels to match the components.
        bool SpaceFits(ColourReading r) => r.Count > 0 && (components is null || r.Count == components);
        if (damagedIcc && colr.FirstValid(channels, r => r.Count == ComponentsOf(named)) is { } damagedName)
        {
            colr.Kept = damagedName;
            return named;
        }
        if (colr.FirstValid(channels, SpaceFits) is { } space)
        {
            colr.Kept = space;
            colr.UnnamedColourChannels = space.Count;
            return null;
        }
        if (colr.FirstValid(channels, r => r.Count == ComponentsOf(named)) is { } name)
        {
            colr.Kept = name;
            return named;
        }
        var spaceText = colr.HasIccProfile
            ? components is null
                ? "an ICC profile whose component count the loader cannot read"
                : $"an ICC profile of {Components(components.Value)}"
            : $"enumerated colour space {colr.Enumerated[0]}, which has " +
                Components(components!.Value);
        var instead = $"{PdfNameOf(named)}, the colour space the loader would write instead, has " +
            Components(ComponentsOf(named));
        // The failed name check of a reading: the space and the name both do not fit it. A reading with no colour
        // channel is the only one a space with no count here fails.
        string NameFailure(ColourReading r) =>
            $"its only colour specification is {spaceText} and {instead}" +
            (components is null
                ? ", and a colour space has at least one component but this reading has no " +
                    "colour channel"
                : "");
        if (colr.Readings(channels).Count > 1)
        {
            string? Failure(ColourReading r) =>
                SpaceFits(r) || r.Count == ComponentsOf(named) ? null : NameFailure(r);
            throw new InvalidDataException(
                $"JP2 file: {WhyChannels(channels, channelsFromSiz, colr)}, " +
                "and the file is valid under neither reading: " +
                $"{colr.FailuresPerReading(channels, Failure)}" +
                $"{colr.NameMatchCitation(channels, Failure)}.");
        }
        throw new InvalidDataException(
            $"JP2 file: {WhyChannels(channels, channelsFromSiz, colr)}, but {NameFailure(colr.Readings(channels)[0])} " +
            "(ISO 32000-2, 7.4.9: the ordinary colour channels shall match the components of the colour " +
            "space).");
    }

    // The enumerated colour spaces that image data in a PDF file may use: those of the JPX baseline set (ISO/IEC
    // 15444-2:2004, M.9.2.4: sRGB 16, sRGB-grey 17, ROMM-RGB 21, sYCC 18, e-sRGB 20, e-sYCC 24, CIELab 14 and CIEJab
    // 19) except CIEJab, which ISO 32000-2, 7.4.9, excludes, and CMYK (12), which 7.4.9 adds.
    private static bool IsAllowedEnumerated(int value) =>
        value is ColrEnumCmyk or ColrEnumSRgb or ColrEnumGreyscale or 14 or 18 or 20 or 21 or 24;

    // Checks the name chosen above against the colour channels (ISO 32000-2, 7.4.9: the ordinary
    // colour channels shall match the components of the colour space), which the class summary
    // defines. The name must have exactly that many components under a reading that is valid for
    // the whole file (ColrSurvey.FirstValid), and a colr box that is enumerated CMYK (12) may
    // supply DeviceCMYK for four. Otherwise the file is invalid and refused. A file whose channels
    // are remapped (ChannelsRemapped) keeps the name unchecked.
    private static ImageColorSpace FitChannels(
        ImageColorSpace named, int channels, bool channelsFromSiz, ColrSurvey colr, bool cmykBox)
    {
        if (colr.ChannelsRemapped)
            return named;
        var components = ComponentsOf(named);
        if (colr.FirstValid(channels, r => r.Count == components) is { } name)
        {
            colr.Kept = name;
            return named;
        }
        if (cmykBox && colr.FirstValid(channels, r => r.Count == 4) is { } cmyk)
        {
            colr.Kept = cmyk;
            return ImageColorSpace.DeviceCmyk;
        }
        var cmapHint = colr.HasCmap && !colr.HasPalette
            ? " The file has a cmap box and no pclr box, which a JP2 file may not have (ISO/IEC 15444-1, I.5.3.4)."
            : "";
        var wouldWrite =
            $"{PdfNameOf(named)}, the colour space the loader would write, has " +
            Components(components) +
            (cmykBox && named != ImageColorSpace.DeviceCmyk
                ? ", and DeviceCMYK, which a colr box that names CMYK allows, has 4 components"
                : "");
        if (colr.Readings(channels).Count > 1)
        {
            string? Failure(ColourReading r) =>
                r.Count == components || (cmykBox && r.Count == 4) ? null : wouldWrite;
            throw new InvalidDataException(
                $"JP2 file: {WhyChannels(channels, channelsFromSiz, colr)}, " +
                "and the file is valid under neither reading: " +
                $"{colr.FailuresPerReading(channels, Failure)}" +
                $"{colr.NameMatchCitation(channels, Failure)}.{cmapHint}");
        }
        throw new InvalidDataException(
            $"JP2 file: {WhyChannels(channels, channelsFromSiz, colr)}, but {wouldWrite} " +
            "(ISO 32000-2, 7.4.9: the ordinary colour channels shall match the components of the " +
            $"colour space).{cmapHint}");
    }

    // What the refusal says about the colour channels, true about the input: where the count came from, and what
    // the loader could not see.
    private static string WhyChannels(int channels, bool channelsFromSiz, ColrSurvey colr)
    {
        var readings = colr.Readings(channels);
        if (colr.CdefDescribesEveryChannel(channels))
            return "its cdef box marks " +
                Plural(readings[0].Count, "ordinary colour channel", "ordinary colour channels");
        var source = channelsFromSiz ? "codestream has" : "ihdr box has";
        if (colr.OrdinaryChannels is not null)
            return $"its {source} {Channels(channels)} and a cdef box that does not describe " +
                $"every one of them, so it has " +
                $"{Plural(readings[0].Count, "colour channel", "colour channels")} counting " +
                $"every channel and {readings[1].Count} counting those the box names with a " +
                "type 0 entry";
        if (colr.HasCompositingLayerHeader)
            return $"its {source} {Channels(channels)} and no cdef box in its jp2h box, and the " +
                "jplh box, which may " +
                "define them, is not written with the file, so every one is a colour channel in the file written";
        var unreadable = colr.HasUnreadableCdef ? " the loader can read" : "";
        return $"its {source} {Channels(channels)} and no cdef box{unreadable}, so every " +
            "one is a colour channel";
    }

    // The count with its noun in the number the count needs, for the messages that quote one.
    private static string Plural(int count, string singular, string plural) =>
        $"{count} {(count == 1 ? singular : plural)}";

    private static string Channels(int count) => Plural(count, "channel", "channels");

    private static string Components(int count) => Plural(count, "component", "components");

    private static int ComponentsOf(ImageColorSpace cs) =>
        cs switch { ImageColorSpace.DeviceGray => 1, ImageColorSpace.DeviceCmyk => 4, _ => 3 };

    private static string PdfNameOf(ImageColorSpace cs) =>
        cs switch { ImageColorSpace.DeviceGray => "DeviceGray", ImageColorSpace.DeviceCmyk => "DeviceCMYK", _ => "DeviceRGB" };

    // A bare codestream, or a JP2 file with no jp2h box, is described to PDF by a colr box this loader
    // writes, which names sRGB, greyscale or CMYK from the channel count. Two channels, or five or
    // more, have no such space.
    private static void RefuseUnmatchableChannelCount(int components)
    {
        if (components is not (1 or 3 or 4))
            throw new InvalidDataException(
                $"JPEG 2000 data with no jp2h box has {Channels(components)} and so no colour " +
                "specification of its own: " +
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
