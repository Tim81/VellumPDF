// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>The <c>Subtype</c> of a pagination artifact (ISO 32000-2, 14.8.2.2.2).</summary>
/// <remarks>
/// <b>A value outside these three is refused</b> by the <see cref="PdfCanvas"/> call that takes it, with
/// <see cref="ArgumentOutOfRangeException"/>, and a defined value with a type other than
/// <see cref="PdfArtifactType.Pagination"/> with <see cref="ArgumentException"/>. The values ISO 32000-2 adds to these
/// three are not offered.
/// </remarks>
public enum PdfArtifactSubtype
{
    /// <summary>A running header.</summary>
    Header = 1,

    /// <summary>A running footer.</summary>
    Footer = 2,

    /// <summary>A watermark.</summary>
    Watermark = 3,
}
