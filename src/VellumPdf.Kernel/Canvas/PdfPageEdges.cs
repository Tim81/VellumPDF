// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>The page edges a pagination artifact is attached to, the <c>Attached</c> array (ISO 32000-2, 14.8.2.2.2).</summary>
/// <remarks>
/// <b>A bit outside the four edges is refused</b> by the <see cref="PdfCanvas"/> call that takes it, with
/// <see cref="ArgumentOutOfRangeException"/>, and an edge with a type other than <see cref="PdfArtifactType.Pagination"/>
/// with <see cref="ArgumentException"/>. The edges are those of the page's crop box.
/// </remarks>
[Flags]
public enum PdfPageEdges
{
    /// <summary>No edge: no <c>Attached</c> entry is written.</summary>
    None = 0,

    /// <summary>The top edge.</summary>
    Top = 1,

    /// <summary>The bottom edge.</summary>
    Bottom = 2,

    /// <summary>The left edge.</summary>
    Left = 4,

    /// <summary>The right edge.</summary>
    Right = 8,
}
