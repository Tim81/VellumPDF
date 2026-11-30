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
    /// Reports a JP2 file whose channel count is not 1, 3 or 4, or whose bpcc entries differ in depth or
    /// sign, when the sink's claim is PDF/A-2. ISO 32000-2, 7.4.9, allows both; ISO 19005-2, 6.2.8.3,
    /// does not. The message names the image by its size in pixels and never quotes the alternative text:
    /// the item's element kind, element index and page say where it is, and the sink retains no caller
    /// text.
    /// </summary>
    internal static void ReportJpxUnderPdfA(LayoutDiagnosticSink? sink, PdfImageXObject image)
    {
        if (sink is null || image.Jp2ChannelCount == 0) return;
        var clause = LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.JpxImageNotAllowedByPdfA, sink.Conformance);
        if (clause is null) return;

        var name = string.Create(CultureInfo.InvariantCulture,
            $"The JPEG 2000 image of {image.Width} by {image.Height} pixels");
        if (image.Jp2ChannelCount is not (1 or 3 or 4))
            sink.Report(
                LayoutDiagnosticCode.JpxImageNotAllowedByPdfA,
                0,
                string.Create(CultureInfo.InvariantCulture,
                    $"{name} has {image.Jp2ChannelCount} channels; PDF/A-2 allows one, three or four. The image is written as it is."),
                perElement: true,
                clause: clause);
        if (image.Jp2DepthsDiffer)
            sink.Report(
                LayoutDiagnosticCode.JpxImageNotAllowedByPdfA,
                1,
                $"{name} has channels of different bit depths or signs; PDF/A-2 allows one depth for all channels. The image is written as it is.",
                perElement: true,
                clause: clause);
    }
}
