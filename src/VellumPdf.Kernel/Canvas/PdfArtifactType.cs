// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>The <c>Type</c> of an artifact's property list (ISO 32000-2, 14.8.2.2.2).</summary>
/// <remarks>
/// <b>A value outside these four is refused</b> by the <see cref="PdfCanvas"/> call that takes it, with
/// <see cref="ArgumentOutOfRangeException"/>; 0, the default of the enumeration, is one. Pass <see langword="null"/> there for
/// an artifact with no type.
/// </remarks>
public enum PdfArtifactType
{
    /// <summary>A running header or footer, a folio, a watermark and other page furniture.</summary>
    Pagination = 1,

    /// <summary>Typographic or layout matter, such as a footnote rule.</summary>
    Layout = 2,

    /// <summary>Matter for print production, such as cut marks and colour bars.</summary>
    Page = 3,

    /// <summary>
    /// A background behind the content. <see cref="PdfCanvas.BeginArtifactMarkedContent(PdfArtifactType?, PdfArtifactSubtype?, VellumPdf.Document.PdfRectangle?, PdfPageEdges)"/>
    /// requires a bounding box with it, as ISO 32000-1, Table 330 does.
    /// </summary>
    Background = 4,
}
