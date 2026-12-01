// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Images;

/// <summary>
/// What a JP2 file's <c>jp2h</c> box holds that ISO 19005-2, 6.2.8.3, does not allow and
/// <see cref="JpxImageLoader"/> writes anyway because ISO 32000-2, 7.4.9, allows it.
/// </summary>
[Flags]
internal enum Jp2Findings
{
    None = 0,

    /// <summary>More than one colour specification, and not exactly one with an APPROX of 1.</summary>
    ColourSpecificationApprox = 1,

    /// <summary>A colour specification whose METH is not 1, 2 or 3.</summary>
    ColourMethod = 2,

    /// <summary>Colour channels of different bit depth, comparing the depth and not the sign.</summary>
    ColourDepths = 4,

    /// <summary>
    /// A file written with no <c>/ColorSpace</c> whose colour channels number other than 1, 3 or 4.
    /// </summary>
    ColourChannelCount = 8,

    /// <summary>A colour channel whose bit depth is outside 1 to 38.</summary>
    ColourDepthRange = 16,
}
