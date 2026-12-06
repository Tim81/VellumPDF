// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The height a <see cref="LayoutImage.FitToPage"/> image is fitted to, with and without a
/// <see cref="Caption"/>, at the top level and inside an <see cref="AnchoredBlock"/> (#295). One
/// rule gives every cell: the room the image is offered, less its margins, less the caption's
/// height and gap. At the top level the room is the content height of a fresh page. In a block it
/// is the page's whole height less what the elements above the image and their gaps take, the same
/// whatever the block's position or frame. The grid is checked against the height the content
/// stream draws, read from the image's <c>cm</c>, and a cell the rule leaves no height in is
/// checked to be refused. The cells with an element after the image pin today's outcome; the
/// members promise only that an element that does not fit is refused.
/// </summary>
public sealed class CaptionFitToPageTests
{
    private const double PageHeight = 300;
    private const double Content = 260;

    private static readonly Regex Cm = new(@"^(\S+) 0 0 (\S+) (\S+) (\S+) cm$", RegexOptions.Multiline);

    private static LayoutImage Picture(bool tall, double margin, int captionLines) =>
        new(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, tall ? 100 : 10)))
        {
            Width = tall ? null : 50,
            FitToPage = true,
            Margins = new EdgeInsets(margin, 0),
            Caption = captionLines == 0 ? null : new Caption(Lines(captionLines), Courier10),
            AltText = "A picture",
        };

    // The caption's lines are 12 pt each and the gap is the default 6.
    private static double Reserve(int captionLines) => captionLines == 0 ? 0 : (12 * captionLines) + 6;

    // The drawn height and the page it is on, or null when the save refuses the document.
    private static (double Height, int Page)? Drawn(Document doc)
    {
        byte[] pdf;
        try
        {
            pdf = Save(doc);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        var pages = PageContents(pdf);
        for (var page = 0; page < pages.Count; page++)
        {
            var found = Cm.Matches(pages[page]);
            if (found.Count == 0) continue;
            Assert.Single(found);
            return (double.Parse(found[0].Groups[2].Value, CultureInfo.InvariantCulture), page);
        }

        throw new Xunit.Sdk.XunitException("the image was not drawn");
    }

    private sealed record Cell(string Name, Func<Document> Build, double? Expected, bool? OnSecondPage);

    private static IEnumerable<Cell> TopLevelCells()
    {
        foreach (var above in new[] { 0, 5, 20 })
            foreach (var lines in new[] { 0, 1, 3, 25 })
                foreach (var margin in new[] { 0.0, 5.0 })
                    foreach (var mirror in new[] { false, true })
                    {
                        var name = $"top above={above} caption={lines} margin={margin} mirror={mirror}";
                        var fit = Content - (2 * margin) - Reserve(lines);
                        yield return new Cell(
                            name,
                            () =>
                            {
                                var doc = CaptionSupport.Doc();
                                doc.MirrorMargins = mirror;
                                for (var i = 0; i < above; i++) doc.Add(new Paragraph("above", Courier10));
                                doc.Add(Picture(true, margin, lines));
                                return doc;
                            },
                            fit > 0 ? fit : null,
                            above > 0);
                    }
    }

    private static IEnumerable<Cell> BlockCells()
    {
        foreach (var frame in new[] { AnchorFrame.Page, AnchorFrame.ContentArea })
            foreach (var position in new[] { AnchorPosition.TopLeft, AnchorPosition.MiddleLeft, AnchorPosition.BottomLeft })
                foreach (var above in new[] { 0, 1, 2, 18 })
                    foreach (var lines in new[] { 0, 1, 3 })
                        foreach (var margin in new[] { 0.0, 5.0 })
                            foreach (var tall in new[] { true, false })
                                foreach (var after in new[] { false, true })
                                    foreach (var second in new[] { false, true })
                                        foreach (var mirror in new[] { false, true })
                                        {
                                            // A short image never leaves room that an element after it is certain to be refused
                                            // in, so that pairing is not a cell. Mirrored margins move a content-area frame from
                                            // page to page and are left to the page frame.
                                            if (after && !tall) continue;
                                            if (mirror && frame == AnchorFrame.ContentArea) continue;

                                            var name = $"block {frame} {position} above={above} caption={lines} margin={margin} tall={tall} after={after} second={second} mirror={mirror}";
                                            var used = above * 15.0;
                                            var fit = PageHeight - used - (2 * margin) - Reserve(lines);
                                            var drawn = tall ? fit : Math.Min(50, fit);
                                            double? expected = fit > 0 ? drawn : null;
                                            if (after) expected = null;

                                            // The block must sit on the page, which a fitted image that takes the page's whole
                                            // height does only where the frame lets it.
                                            if (expected is { } height)
                                            {
                                                var boxHeight = used + height + (2 * margin) + Reserve(lines);
                                                var frameTop = frame == AnchorFrame.Page ? 0.0 : 20.0;
                                                var frameHeight = frame == AnchorFrame.Page ? PageHeight : Content;
                                                var top = position switch
                                                {
                                                    AnchorPosition.TopLeft => frameTop,
                                                    AnchorPosition.BottomLeft => frameTop + frameHeight - boxHeight,
                                                    _ => frameTop + ((frameHeight - boxHeight) / 2),
                                                };
                                                if (top < 0 || top + boxHeight > PageHeight) expected = null;
                                            }

                                            yield return new Cell(
                                                name,
                                                () =>
                                                {
                                                    var doc = CaptionSupport.Doc();
                                                    doc.MirrorMargins = mirror;
                                                    if (second)
                                                    {
                                                        doc.Add(new Paragraph("first page", Courier10));
                                                        doc.Add(new PageBreak());
                                                    }

                                                    var block = new AnchoredBlock(150) { Position = position, RelativeTo = frame };
                                                    for (var i = 0; i < above; i++) block.Add(new Paragraph("above", Courier10) { SpaceAfter = 3 });
                                                    block.Add(Picture(tall, margin, lines));
                                                    if (after) block.Add(new Paragraph("after", Courier10));
                                                    doc.Add(block);
                                                    doc.Add(new Paragraph("flow", Courier10));
                                                    return doc;
                                                },
                                                expected,
                                                second);
                                        }
    }

    [Fact]
    public void TheDrawnHeightIsTheRoomLessMarginsAndCaptionInEveryCellOfTheGrid()
    {
        var failures = new List<string>();
        var top = 0;
        var block = 0;
        var refused = 0;
        var secondPage = 0;
        var captioned = 0;
        foreach (var cell in TopLevelCells().Concat(BlockCells()))
        {
            if (cell.Name.StartsWith("top", StringComparison.Ordinal)) top++;
            else block++;
            if (!cell.Name.Contains("caption=0", StringComparison.Ordinal)) captioned++;

            using var doc = cell.Build();
            var drawn = Drawn(doc);
            if (cell.Expected is null)
            {
                refused++;
                if (drawn is not null) failures.Add($"{cell.Name}: expected a refusal, drew {drawn.Value.Height}");
                continue;
            }

            if (drawn is null)
            {
                failures.Add($"{cell.Name}: refused, expected {cell.Expected}");
                continue;
            }

            if (Math.Abs(drawn.Value.Height - cell.Expected.Value) > 5e-5)
                failures.Add($"{cell.Name}: drew {drawn.Value.Height}, expected {cell.Expected}");
            if (cell.OnSecondPage is { } second && (drawn.Value.Page == 1) != second)
                failures.Add($"{cell.Name}: drawn on page {drawn.Value.Page + 1}");
            if (drawn.Value.Page == 1) secondPage++;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(12)));

        // The grid cannot shrink unnoticed, and it holds each kind of cell the rule has to
        // separate: refusals, drawn cells on an even page, and cells with a caption.
        Assert.Equal(48, top);
        Assert.Equal(1296, block);
        Assert.Equal(620, refused);
        Assert.Equal(368, secondPage);
        Assert.Equal(900, captioned);
    }

    // Pins today's behaviour at margin 0; not a contract. Margin 0.1 leaves 5.68e-14 of room, and on
    // a 300 pt page, TopLeft in the Page frame, a separator of no height then saves (the next test);
    // other positions and page sizes refuse it.
    [Theory]
    [InlineData(0, "empty paragraph")]
    [InlineData(1, "empty paragraph")]
    [InlineData(0, "white space paragraph")]
    [InlineData(1, "white space paragraph")]
    [InlineData(0, "separator with no height")]
    [InlineData(1, "separator with no height")]
    [InlineData(0, "default separator")]
    [InlineData(1, "default separator")]
    [InlineData(0, "one point wide image")]
    [InlineData(1, "one point wide image")]
    public void PinAnElementAfterAScaledImageAtMarginZeroIsRefused(int captionLines, string element)
    {
        using var doc = CaptionSupport.Doc();
        var block = new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page };
        block.Add(Picture(true, 0, captionLines));
        switch (element)
        {
            case "empty paragraph": block.Add(new Paragraph("", Courier10)); break;
            case "white space paragraph": block.Add(new Paragraph(" ", Courier10)); break;
            case "separator with no height": block.Add(new LineSeparator { LineWidth = 0, Margins = new EdgeInsets(0) }); break;
            case "default separator": block.Add(new LineSeparator()); break;
            default: block.Add(new LayoutImage(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 10))) { Width = 1, AltText = "A dot" }); break;
        }

        doc.Add(block);
        var e = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("does not fit in the room the page has left", e.Message, StringComparison.Ordinal);
    }

    // Pins the arithmetic of today's layout: on a 300 pt page, TopLeft in the Page frame, the room
    // after the scaled image is 5.68e-14, not 0, so a separator of no height is placed. Other
    // positions and page sizes refuse it. Not a contract; see FitToPage.
    [Fact]
    public void PinAZeroHeightSeparatorAfterAScaledImageAtMargin0Point1Saves()
    {
        using var doc = CaptionSupport.Doc();
        var block = new AnchoredBlock(150) { Position = AnchorPosition.TopLeft, RelativeTo = AnchorFrame.Page };
        block.Add(new LayoutImage(BmpImageLoader.Load(ImageFitToPageTests.Bmp(10, 100))) { FitToPage = true, Margins = new EdgeInsets(0.1, 0), AltText = "A picture" });
        block.Add(new LineSeparator { LineWidth = 0, Margins = new EdgeInsets(0) });
        doc.Add(block);
        Assert.Single(PageContents(Save(doc)));
    }
}
