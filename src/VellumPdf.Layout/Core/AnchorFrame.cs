// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Core;

/// <summary>
/// The rectangle an <see cref="Elements.AnchoredBlock"/> is positioned against: the whole page or
/// the content area.
/// </summary>
/// <remarks>
/// <b>A value this enumeration does not name is refused.</b> The
/// <see cref="Elements.AnchoredBlock.RelativeTo"/> accessor throws
/// <see cref="ArgumentOutOfRangeException"/>. Later releases may append members, so do not switch
/// exhaustively over this enumeration.
/// </remarks>
public enum AnchorFrame
{
    /// <summary>The page, from its top-left corner to its bottom-right corner.</summary>
    Page = 0,

    /// <summary>
    /// The content area: the page less the margins and the space the running header and footer
    /// reserve. With <see cref="VellumPdf.Layout.Document.MirrorMargins"/> on, a left-hand page's content area starts
    /// at the outside margin, so a block anchored to its left edge sits further left there.
    /// </summary>
    ContentArea = 1,
}
