// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Images;

/// <summary>
/// Controls how bit depth is handled when loading a source image into a PDF image XObject.
/// </summary>
public enum ImageBitDepth
{
    /// <summary>
    /// Keep 16-bit PNG and TIFF samples at <c>BitsPerComponent 16</c> (lossless, larger file).
    /// This is the default. It does not keep every source depth: see
    /// <see cref="ImageLoadOptions.BitDepth"/>.
    /// </summary>
    Preserve,

    /// <summary>
    /// Write 16-bit PNG and TIFF samples at 8 bits per component, which loses precision. Other
    /// inputs are not changed; see <see cref="ImageLoadOptions.BitDepth"/>.
    /// </summary>
    ReduceToEight,
}

/// <summary>
/// Controls how a compressed source codestream (CCITT, JBIG2, JPEG 2000) is mapped
/// into a PDF image XObject.
/// </summary>
public enum ImageDecodeMode
{
    /// <summary>
    /// Embed the compressed source data with the matching PDF-native filter
    /// (<c>/CCITTFaxDecode</c>, <c>/JBIG2Decode</c>, <c>/JPXDecode</c>); the PDF viewer
    /// decodes it at render time. Nothing is re-encoded, but a JBIG2 file is split into page and
    /// globals streams and a bare JPEG 2000 codestream is wrapped in a JP2 container. This is the
    /// default and is lossless. Not every loader reads the mode; see
    /// <see cref="ImageLoadOptions.DecodeMode"/>.
    /// </summary>
    Passthrough,

    /// <summary>
    /// Decode the source codestream to raster pixels in-process and re-encode with
    /// <c>/FlateDecode</c>. Useful when the consumer needs a self-contained pixel image
    /// rather than relying on the viewer's codec support. <see cref="JpxImageLoader"/> refuses it
    /// with <see cref="System.NotSupportedException"/>. <see cref="CcittImageLoader"/>,
    /// <see cref="Jbig2ImageLoader"/> and, for a Group 3 strip, <see cref="TiffImageLoader"/> throw
    /// that for a coding they do not decode, and <see cref="System.IO.InvalidDataException"/> for
    /// data that does not decode. Not every loader reads the mode; see
    /// <see cref="ImageLoadOptions.DecodeMode"/>. <see cref="Jbig2ImageLoader"/> stores a black pixel as sample 0.
    /// </summary>
    /// <remarks>
    /// <b>Do not pass</b> JBIG2 data with the reserved combination operator 5, 6 or 7 in a region under this mode:
    /// outside an Annex D file, which is refused, it is drawn with OR, and version 3.0 will refuse it.
    /// </remarks>
    DecodeToRaster,
}

/// <summary>
/// Options passed to image loader methods to control how the source image
/// is mapped into a PDF image XObject.
/// </summary>
public sealed record ImageLoadOptions
{
    /// <summary>
    /// Controls bit-depth handling. The default is <see cref="ImageBitDepth.Preserve"/>.
    /// </summary>
    /// <remarks>
    /// <b>Only <see cref="PngImageLoader"/> and <see cref="TiffImageLoader"/> read it, and only for
    /// 16-bit images</b>: <see cref="ImageBitDepth.ReduceToEight"/> writes those at 8 bits. The CCITT,
    /// JBIG2 and JPEG 2000 loaders ignore it.
    /// <para><b>Do not pass</b> a value the enumeration does not name. A Kernel loader reads it as
    /// <see cref="ImageBitDepth.Preserve"/>, and version 3.0 will refuse it.</para>
    /// </remarks>
    public ImageBitDepth BitDepth { get; init; } = ImageBitDepth.Preserve;

    /// <summary>
    /// Controls whether a compressed source codestream is passed through or decoded to a raster.
    /// The default is <see cref="ImageDecodeMode.Passthrough"/>.
    /// </summary>
    /// <remarks>
    /// <b>It is read by <see cref="CcittImageLoader"/>, <see cref="Jbig2ImageLoader"/>,
    /// <see cref="JpxImageLoader"/> and, for a Group 3 strip, <see cref="TiffImageLoader"/>.</b>
    /// <see cref="PngImageLoader"/> and the other TIFF files ignore it. What each refuses under
    /// <see cref="ImageDecodeMode.DecodeToRaster"/> is on its <c>Load</c> method.
    /// <para><b>Do not pass</b> a value the enumeration does not name. A Kernel loader reads it as
    /// <see cref="ImageDecodeMode.Passthrough"/>, and version 3.0 will refuse it.</para>
    /// </remarks>
    public ImageDecodeMode DecodeMode { get; init; } = ImageDecodeMode.Passthrough;

    /// <summary>The default options instance (bit depth = Preserve, decode mode = Passthrough).</summary>
    public static ImageLoadOptions Default { get; } = new();
}
