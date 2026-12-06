// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A caption run that holds a <see cref="TextRun.HeadingReference"/> (#295 with #301): it prints the
/// number a paragraph's run prints, and the headings around it are tagged and outlined as without a
/// caption. The refusals are held by <see cref="CaptionRunDifferentialTests"/>.
/// </summary>
public sealed class CaptionHeadingReferenceTests
{
    private static readonly string[] Holders = ["table-before", "table-after", "list", "image", "block-2"];

    private static Document Build(string holder, bool captioned, bool numbered = true)
    {
        var doc = Doc();
        if (numbered) doc.HeadingNumbering = new HeadingNumbering();
        doc.Add(new Heading("Intro", Courier10) { Level = 0, Anchor = "h1" });
        doc.Add(new Heading("Sub", Courier10) { Level = 1, Anchor = "h2" });
        Func<TextRun[]> runs = () => [new TextRun("See ", Courier10), TextRun.HeadingReference("h2", Courier10)];
        var cap = captioned && holder != "block-2" ? new Caption(runs()) : null;
        var para = captioned ? null : new Paragraph(runs());
        if (holder == "block-2")
        {
            var block = new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page };
            block.Add(new Paragraph("block text", Courier10));
            if (para is not null) block.Add(para);
            block.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 50, AltText = "A square", Caption = captioned ? new Caption(runs()) : null });
            doc.Add(block);
            return doc;
        }

        if (para is not null) doc.Add(para);
        switch (holder)
        {
            case "table-before":
            case "table-after":
                var table = new TableElement { DefaultCellStyle = Courier10, Caption = cap, CaptionPlacement = holder == "table-after" ? CaptionPlacement.After : CaptionPlacement.Before };
                table.SetColumnWidths(200);
                table.AddRow().AddCell("R01");
                doc.Add(table);
                break;
            case "list":
                var list = new ListElement(ListStyle.Unordered) { DefaultStyle = Courier10, Caption = cap };
                list.Add("I01");
                doc.Add(list);
                break;
            default:
                doc.Add(new LayoutImage(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 50, AltText = "A square", Caption = cap });
                break;
        }

        return doc;
    }

    private static string Text(byte[] pdf) => string.Concat(PageTexts(pdf).SelectMany(page => page));

    [Fact]
    public void ACaptionRunPrintsTheNumberAParagraphsRunPrints()
    {
        foreach (var holder in Holders)
        {
            using var captioned = Build(holder, true);
            using var plain = Build(holder, false);
            Assert.Contains("See 1.1", Text(Save(captioned)), StringComparison.Ordinal);
            Assert.Contains("See 1.1", Text(Save(plain)), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("table-before", "Document(H1,H2,Table(Caption(P),TR(TD(P))))")]
    [InlineData("table-after", "Document(H1,H2,Table(TR(TD(P)),Caption(P)))")]
    [InlineData("list", "Document(H1,H2,L(Caption(P),LI(Lbl(P),LBody(P))))")]
    [InlineData("image", "Document(H1,H2,Div(Figure,Caption(P)))")]
    [InlineData("block-2", "Document(H1,H2,Div(P,Div(Figure,Caption(P))))")]
    public void TheHeadingsAreTaggedAndOutlinedAsWithoutTheCaption(string holder, string tree)
    {
        using var captioned = Build(holder, true);
        var pdf = Save(captioned);
        Assert.Equal(tree, Tree(pdf));
        using var plain = Build(holder, false);
        Assert.Equal(Titles(Save(plain)), Titles(pdf));
    }

    private static List<string> Titles(byte[] pdf) =>
        [.. Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Title \(([^)]*)\)").Select(m => m.Groups[1].Value)];
}
