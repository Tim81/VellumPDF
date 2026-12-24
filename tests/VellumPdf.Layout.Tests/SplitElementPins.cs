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
/// The files #285 leaves as they were: an untagged file with splits, and a tagged file in which no
/// paragraph, heading, preformatted block or list splits. The digests were recorded before the
/// change.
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
                var split = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
                split.Add(Lines(20), style).Add("after", style);
                doc.Add(split);
                break;
            case "linked":
                var link = new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.org/" };
                doc.Add(new Paragraph([new TextRun("before ", style), new TextRun("linked", link)]));
                break;
            default:
                doc.Add(new Paragraph(Lines(3), style));
                doc.Add(new PageBreak());
                doc.Add(new Heading("title", style) { Level = 0 });
                doc.Add(new Preformatted(Lines(3), style));
                doc.Add(new PageBreak());
                doc.Add(new NoteBlock().Add(Lines(2), style));
                doc.Add(new PageBreak());
                var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
                list.Add("one", style).Add("two", style);
                doc.Add(list);
                break;
        }

        using var ms = new MemoryStream();
        doc.Save(ms);
        return NormalisedSha256(ms.ToArray(), foldToUnicodeLineEnds: true)[..16];
    }

    [Theory]
    [InlineData(PdfConformance.None, false, "splits", "D14214BDCD471AB3")]
    [InlineData(PdfConformance.PdfA2b, false, "splits", "D4E7DDCCEA5D7C94")]
    [InlineData(PdfConformance.None, true, "no split", "703E799DDFB8D899")]
    [InlineData(PdfConformance.PdfA2a, true, "no split", "FF0AD11C3D434509")]
    [InlineData(PdfConformance.PdfUA1, true, "no split", "069A58CC787AE239")]
    [InlineData(PdfConformance.PdfUA1, true, "linked", "E72BBC55031C12FE")]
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
