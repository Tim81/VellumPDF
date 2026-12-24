// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Reports a Figure that has no alternative text of its own (#583). The file is written with the text it
/// always had; under PDF/UA-1 the report is an error, because ISO 14289-1, 7.3 asks for a text that
/// represents the contents.
/// </summary>
internal static class FigureTextDiagnostics
{
    internal static void ReportImage(LayoutDiagnosticSink? sink, LayoutImage image)
    {
        if (sink is null) return;

        var name = string.Create(CultureInfo.InvariantCulture,
            $"The image of {image.Image.Width} by {image.Image.Height} pixels");
        var what = image.AltText is null
            ? " has no alternative text and is written as a Figure whose /Alt is the word Figure."
            : " has an AltText that is empty or white space, which is written as the Figure's /Alt.";
        Report(sink, image, name + what,
            "Set LayoutImage.AltText to a description of the image",
            "set LayoutImage.Decorative to true if it carries no meaning");
    }

    internal static void ReportPieChart(LayoutDiagnosticSink? sink, PieChart chart)
    {
        if (sink is null) return;

        var what = chart.AltText is null
            ? "The pie chart has no alternative text and no slice label that holds text, so its Figure's /Alt says nothing about it."
            : "The pie chart has an AltText that is empty or white space, which is written as the Figure's /Alt.";
        Report(sink, chart, what,
            chart.AltText is null
                ? "Set PieChart.AltText, give the slices labels"
                : "Set PieChart.AltText to a description or to null",
            "set PieChart.Decorative to true if it carries no meaning");
    }

    private static void Report(LayoutDiagnosticSink sink, object figure, string what, string text, string decorative)
    {
        var ua = sink.Conformance == PdfConformance.PdfUA1;
        var code = ua
            ? LayoutDiagnosticCode.FigureWithoutAltText
            : LayoutDiagnosticCode.FigureWithPlaceholderAltText;
        var why = sink.Conformance switch
        {
            PdfConformance.PdfUA1 =>
                " The document claims PDF/UA-1, and ISO 14289-1:2014, 7.3 requires a figure to have alternative " +
                "text or replacement text that represents its contents, so the file does not comply.",
            PdfConformance.PdfA2a =>
                " The document claims PDF/A-2a, and ISO 19005-2:2011, 6.7.5 recommends a description of each figure.",
            _ => " The document makes no claim that asks for a description; the structure tree does not say what the figure shows.",
        };

        var fix = ua
            ? $"{text}, {decorative}, or set Conformance to None."
            : $"{text}, or {decorative}.";
        sink.Report(
            code, sink.FigureOrdinal(figure), what + why + " " + fix,
            perElement: true, clause: LayoutDiagnosticSink.ClauseFor(code, sink.Conformance));
    }
}
