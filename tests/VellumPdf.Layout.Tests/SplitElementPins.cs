// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The files #285 leaves as they were: an untagged file with splits, a tagged file in which no
/// paragraph, heading or preformatted block splits, and a tagged file in which only a list item
/// splits. The digests were recorded before the change.
/// </summary>
public sealed class SplitElementPins
{
    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(i => "line" + i));

    private static string Digest(PdfConformance claim, bool tagged, string content)
    {
        using var doc = NewDocument(claim);
        if (tagged) doc.Tagged = true;
        doc.Info.Title = "pins";
        doc.Language = "en-US";
        doc.PageSize = new PdfRectangle(0, 0, 220, 100);
        doc.Margins = new EdgeInsets(10);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 11 };

        switch (content)
        {
            case "splits":
                doc.Add(new Paragraph(Lines(20), style));
                doc.Add(new Heading(Lines(10), style) { Level = 0 });
                doc.Add(new Preformatted(Lines(20), style));
                doc.Add(new NoteBlock().Add(Lines(8), style).Add(Lines(8), style));
                break;
            case "no split":
                doc.Add(new Paragraph(Lines(3), style));
                doc.Add(new PageBreak());
                doc.Add(new Heading("title", style) { Level = 0 });
                doc.Add(new Preformatted(Lines(3), style));
                doc.Add(new PageBreak());
                doc.Add(new NoteBlock().Add(Lines(2), style));
                break;
            case "linked":
                var link = new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.org/" };
                doc.Add(new Paragraph([new TextRun("before ", style), new TextRun("linked", link)]));
                break;
            default:
                var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
                list.Add(Lines(20), style);
                doc.Add(list);
                break;
        }

        using var ms = new MemoryStream();
        doc.Save(ms);
        return NormalisedSha256(ms.ToArray(), foldToUnicodeLineEnds: true)[..16];
    }

    [Theory]
    [InlineData(PdfConformance.None, false, "splits", "61356D86883EDEC5")]
    [InlineData(PdfConformance.PdfA2b, false, "splits", "962328AE0ACD18F1")]
    [InlineData(PdfConformance.None, true, "no split", "6E84C8A71EE71E93")]
    [InlineData(PdfConformance.PdfA2a, true, "no split", "703AD5DC175BC3CE")]
    [InlineData(PdfConformance.PdfUA1, true, "no split", "64054752FC676138")]
    [InlineData(PdfConformance.PdfUA1, true, "linked", "E72BBC55031C12FE")]
    [InlineData(PdfConformance.None, true, "list", "54CB54629C35110F")]
    [InlineData(PdfConformance.PdfA2a, true, "list", "48BF4EABC865D2CA")]
    [InlineData(PdfConformance.PdfUA1, true, "list", "71A0F0ADB262CB93")]
    public void TheFileIsAsItWas(PdfConformance claim, bool tagged, string content, string digest)
    {
        var actual = Digest(claim, tagged, content);

        // Set on a build without the change, to read the digests from it.
        if (Environment.GetEnvironmentVariable("RECORD_SPLIT_PINS") is { Length: > 0 } path)
            File.AppendAllText(path, $"{claim}|{tagged}|{content}|{actual}\n");
        else
            Assert.Equal(digest, actual);
    }
}
