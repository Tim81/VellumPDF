// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Fonts;

/// <summary>
/// The restrictions a font's OS/2 <c>fsType</c> field places on embedding it, as the OpenType
/// specification reads the field.
/// </summary>
/// <remarks>
/// <b>No call refuses a font for any of these by default.</b> A save through
/// <c>VellumPdf.Layout.Document</c> with <c>StrictDiagnostics</c> on throws
/// <c>InvalidOperationException</c> under a conformance claim when a page uses a font with
/// <see cref="RestrictedLicense"/> or <see cref="BitmapOnly"/>. With it off, that save reports such a
/// font with <c>LayoutDiagnosticCode.FontEmbeddingRestricted</c> and writes the file. A save through
/// <see cref="VellumPdf.Document.PdfDocument"/> reports nothing. A font with
/// <see cref="NoSubsetting"/> is embedded whole.
/// <para>These say what the font file states. Whether you hold a licence that permits more is not
/// something a font file records.</para>
/// </remarks>
[Flags]
public enum FontEmbeddingRestrictions
{
    /// <summary>None of the restrictions below.</summary>
    None = 0,

    /// <summary>Restricted License embedding: bits 0 to 3 of <c>fsType</c> hold the value 2. The
    /// value 3, and any other value with a further bit of the four set, is not this.</summary>
    RestrictedLicense = 1,

    /// <summary>Bit 8 (0x0100), in an OS/2 table of version 2 or later: the font is not to be
    /// subset before embedding.</summary>
    NoSubsetting = 2,

    /// <summary>Bit 9 (0x0200), in an OS/2 table of version 2 or later: only bitmaps of the font
    /// are to be embedded, not its outlines. This library embeds outlines all the same.</summary>
    BitmapOnly = 4,
}
