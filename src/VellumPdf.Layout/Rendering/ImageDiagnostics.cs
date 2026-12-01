// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Images;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Reports what a drawn image breaks under a PDF/A claim that the loader writes anyway.
/// </summary>
internal static class ImageDiagnostics
{
    /// <summary>
    /// Reports what <see cref="Jp2Findings"/> records for a JP2 file when the sink's claim is PDF/A-2. ISO
    /// 32000-2, 7.4.9, allows each; ISO 19005-2, 6.2.8.3, does not. The text applies whether or not the image
    /// dictionary has a <c>ColorSpace</c>. The message names the image by its size in pixels and never quotes the
    /// alternative text: the item's element kind, element index and page say where it is, and the sink retains no
    /// caller text.
    /// </summary>
    internal static void ReportJpxUnderPdfA(LayoutDiagnosticSink? sink, PdfImageXObject image)
    {
        if (sink is null || image.Jp2Findings == Jp2Findings.None) return;
        var clause = LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.JpxImageNotAllowedByPdfA, sink.Conformance);
        if (clause is null) return;

        var name = string.Create(CultureInfo.InvariantCulture,
            $"The JPEG 2000 image of {image.Width} by {image.Height} pixels");
        void Report(int key, string what) => sink.Report(
            LayoutDiagnosticCode.JpxImageNotAllowedByPdfA, key, $"{name} {what} The image is written as it is.",
            perElement: true, clause: clause);

        if (image.Jp2Findings.HasFlag(Jp2Findings.ColourSpecificationApprox))
            Report(0, "has more than one colour specification and not exactly one of them has an APPROX of 1; " +
                "PDF/A-2 requires exactly one.");
        if (image.Jp2Findings.HasFlag(Jp2Findings.ColourMethod))
            Report(1, "has a colour specification whose method is not 1, 2 or 3; PDF/A-2 allows only those.");
        if (image.Jp2Findings.HasFlag(Jp2Findings.ColourDepths))
            Report(2, "has colour channels of different bit depths; PDF/A-2 allows one depth for all colour channels.");
        if (image.Jp2Findings.HasFlag(Jp2Findings.ColourChannelCount))
            Report(3, "has a number of colour channels other than 1, 3 or 4; PDF/A-2 allows only those.");
        if (image.Jp2Findings.HasFlag(Jp2Findings.ColourDepthRange))
            Report(4, "has a colour channel whose bit depth is outside 1 to 38; PDF/A-2 allows only that range.");
    }
}
