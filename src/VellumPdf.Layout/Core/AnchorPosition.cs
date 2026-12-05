// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Core;

/// <summary>
/// Which edge or corner of its <see cref="AnchorFrame"/> an <see cref="Elements.AnchoredBlock"/>
/// is aligned to. The first word is the vertical position, the second the horizontal one.
/// </summary>
/// <remarks>
/// <b>A value this enumeration does not name is refused.</b> The
/// <see cref="Elements.AnchoredBlock.Position"/> accessor throws
/// <see cref="ArgumentOutOfRangeException"/>. Do not switch exhaustively over this enumeration.
/// On a centred axis the matching offset of the block has no effect; see
/// <see cref="Elements.AnchoredBlock.OffsetX"/> and <see cref="Elements.AnchoredBlock.OffsetY"/>.
/// </remarks>
public enum AnchorPosition
{
    /// <summary>The top edge and the left edge.</summary>
    TopLeft = 0,

    /// <summary>The top edge, centred between the left and the right edge.</summary>
    TopCenter = 1,

    /// <summary>The top edge and the right edge.</summary>
    TopRight = 2,

    /// <summary>The left edge, centred between the top and the bottom edge.</summary>
    MiddleLeft = 3,

    /// <summary>Centred on both axes.</summary>
    Center = 4,

    /// <summary>The right edge, centred between the top and the bottom edge.</summary>
    MiddleRight = 5,

    /// <summary>The bottom edge and the left edge.</summary>
    BottomLeft = 6,

    /// <summary>The bottom edge, centred between the left and the right edge.</summary>
    BottomCenter = 7,

    /// <summary>The bottom edge and the right edge.</summary>
    BottomRight = 8,
}
