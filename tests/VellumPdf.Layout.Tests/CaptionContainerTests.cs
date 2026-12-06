// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Where a caption sits in the structure tree of every container that can hold a captioned element
/// (#295): a Table or L holds its Caption as a child, and an image is a Div that holds its Figure and
/// then its Caption. The containers are the document's flow and an <see cref="AnchoredBlock"/>, which holds
/// an image; a table cell and a list item hold text only. An artifact block is drawn untagged, so
/// its caption is not in the tree.
/// </summary>
public sealed class CaptionContainerTests
{
    private static LayoutImage Picture() =>
        new(VellumPdf.Images.BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 50, Caption = Cap("CAPT"), AltText = "A square" };

    private static string Tree(bool artifact, bool paragraphFirst, bool paragraphAfter)
    {
        using var doc = Doc();
        var block = new AnchoredBlock(150) { IsArtifact = artifact, Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page };
        if (paragraphFirst) block.Add(new Paragraph("before", Courier10));
        block.Add(Picture());
        if (paragraphAfter) block.Add(new Paragraph("after", Courier10));
        doc.Add(block);
        doc.Add(new Paragraph("flow", Courier10));
        return CaptionSupport.Tree(Save(doc));
    }

    [Fact]
    public void ACaptionInAPlainBlockWithOneElementFollowsItsFigureAtTheTopLevel() =>
        Assert.Equal("Document(Div(Figure,Caption(P)),P)", Tree(false, false, false));

    [Fact]
    public void ACaptionInAPlainBlockWithTwoElementsFollowsItsFigureInsideTheDiv()
    {
        Assert.Equal("Document(Div(P,Div(Figure,Caption(P))),P)", Tree(false, true, false));
        Assert.Equal("Document(Div(Div(Figure,Caption(P)),P),P)", Tree(false, false, true));
        Assert.Equal("Document(Div(P,Div(Figure,Caption(P)),P),P)", Tree(false, true, true));
    }

    [Fact]
    public void ACaptionInAnArtifactBlockIsDrawnUntaggedLikeTheRestOfTheBlock()
    {
        Assert.Equal("Document(P)", Tree(true, false, false));
        Assert.Equal("Document(P)", Tree(true, true, false));
    }

    [Fact]
    public void ACaptionAtTheTopLevelFollowsItsElementInTheDocument()
    {
        using var image = Doc();
        image.Add(Picture());
        Assert.Equal("Document(Div(Figure,Caption(P)))", CaptionSupport.Tree(Save(image)));
        using var before = Doc();
        before.Add(Table(1, Cap("CAPT")));
        Assert.Equal("Document(Table(Caption(P),TR(TD(P))))", CaptionSupport.Tree(Save(before)));
        using var after = Doc();
        after.Add(Table(1, Cap("CAPT"), CaptionPlacement.After));
        Assert.Equal("Document(Table(TR(TD(P)),Caption(P)))", CaptionSupport.Tree(Save(after)));
        using var list = Doc();
        list.Add(List(1, Cap("CAPT")));
        Assert.Equal("Document(L(Caption(P),LI(Lbl(P),LBody(P))))", CaptionSupport.Tree(Save(list)));
    }
}
