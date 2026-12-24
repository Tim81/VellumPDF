// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A paragraph takes its line height once, where it wraps, and every page of a split reads that
/// value. The output tests pin bytes that a build without the cache wrote; the cost tests count
/// the fragments visited, which does not depend on how loaded the machine is. A counter sees only
/// the walk that increments it, so a second walk written elsewhere would not show in these tests.
/// </summary>
public sealed class ParagraphLineHeightTests
{
    private static readonly TextStyle Plain = new() { Font = Standard14.Helvetica, FontSize = 12 };

    private static readonly TextStyle Tall = new() { Font = Standard14.Helvetica, FontSize = 12, Leading = 30 };

    private static readonly DateTimeOffset Stamp = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static byte[] Save(Action<Document> fill)
    {
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 200, 120),
            Margins = new EdgeInsets(10),
            Timestamp = Stamp,
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        fill(doc);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static string Words(int count)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < count; i++)
            sb.Append("word").Append(i).Append(' ');
        return sb.ToString();
    }

    // ── Output ───────────────────────────────────────────────────────────────

    // The hashes below were taken from a build whose Layout walked the whole wrap on every call.
    [Fact]
    public void AParagraphSplitOverManyPages_writesTheBytesTheUncachedWalkWrote()
    {
        var pdf = Save(doc => doc.Add(new Paragraph(Words(1500), Plain)));

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Assert.Equal("1AC9172DEC8AFA13C0F6A8E28544AAB9F4D7E3E3CD04790ACBD574D5987C8DF4", Sha256(pdf));
    }

    [Fact]
    public void MixedLeadings_writeTheBytesTheUncachedWalkWrote()
    {
        var pdf = Save(doc => doc.Add(new Paragraph(
        [
            new TextRun(Words(300), Plain),
            new TextRun(Words(300), Tall),
            new TextRun(Words(300), Plain),
        ])));

        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Assert.Equal("607B74631022C0A8D0384FB497279C6F4481EC0AF5681456DEC82E8A251D4E6E", Sha256(pdf));
    }

    // ── What the cached value is ─────────────────────────────────────────────

    private static LayoutContext Context(double height) => new(new LayoutBox(0, 0, 180, height));

    // The fragments in a wrap of this text at 180 pt, from one layout on a page that holds it all.
    private static int FragmentsOf(string text)
    {
        var renderer = new ParagraphRenderer(new Paragraph(text, Plain));
        Assert.Equal(LayoutResult.Outcome.Full, renderer.Layout(Context(1_000_000)).Status);
        Assert.True(renderer.LeadingVisits > 0);
        return renderer.LeadingVisits;
    }

    // The tallest run sits on the last line, so a height taken from the lines laid out so far, or
    // from the first line, would be 14.4 rather than 30.
    [Fact]
    public void TheHeightIsTheMaximumOverTheWholeWrap_whenTheTallestRunIsOnTheLastLine()
    {
        var para = new Paragraph([new TextRun(Words(200), Plain), new TextRun("end", Tall)]);
        var renderer = new ParagraphRenderer(para);

        var result = renderer.Layout(Context(100));

        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);
        // 100 / 30 = 3 lines fit; with the first line's 14.4 pt it would be 6.
        Assert.Equal(3 * 30, result.OccupiedArea!.Value.Height, 6);
        var overflow = (ParagraphRenderer)result.OverflowRenderer!;
        var next = overflow.Layout(Context(100));
        Assert.Equal(3 * 30, next.OccupiedArea!.Value.Height, 6);
    }

    [Fact]
    public void TheChainOfPieces_visitsEveryFragmentOnce()
    {
        var renderer = new ParagraphRenderer(new Paragraph(Words(1500), Plain));
        var pieces = new List<ParagraphRenderer> { renderer };
        var result = renderer.Layout(Context(100));
        var pages = 1;
        while (result.Status == LayoutResult.Outcome.Partial)
        {
            var overflow = (ParagraphRenderer)result.OverflowRenderer!;
            pieces.Add(overflow);
            pages++;
            result = overflow.Layout(Context(100));
        }

        Assert.True(pages > 50);
        // The walk is the only thing that counts fragments, and a wrap seen whole on one tall page
        // says how many there are.
        var visits = pieces.Sum(p => p.LeadingVisits);
        Assert.Equal(FragmentsOf(Words(1500)), visits);
        Assert.Equal(visits, renderer.LeadingVisits);
    }

    [Fact]
    public void LayingTheSameInstanceOutAgain_doesNotWalkTheWrapAgain()
    {
        var renderer = new ParagraphRenderer(new Paragraph(Words(400), Plain));

        for (var i = 0; i < 20; i++)
            renderer.Layout(Context(100));

        Assert.Equal(1, renderer.WrapCalls);
        Assert.Equal(FragmentsOf(Words(400)), renderer.LeadingVisits);
    }

    // The piece a split keeps for this page is built with the height, so laying it out again, as a
    // renderer of the caller's may, does not walk the wrap.
    [Fact]
    public void ThePieceASplitKeeps_doesNotWalkTheWrapWhenLaidOutAgain()
    {
        var renderer = new ParagraphRenderer(new Paragraph(Words(400), Plain));
        var result = renderer.Layout(Context(100));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);
        var split = (ParagraphRenderer)result.SplitRenderer!;

        split.Layout(Context(100));
        split.Layout(Context(100));

        Assert.Equal(0, split.LeadingVisits);
    }

    // The wrap is fixed at the width of the first call, so a later call at another width reads the
    // same lines and the same height. The height must follow the wrap, not the area.
    [Fact]
    public void ALaterLayoutAtAnotherWidth_keepsTheHeightOfTheWrapItReads()
    {
        var para = new Paragraph([new TextRun(Words(60), Plain), new TextRun("end", Tall)]);
        var renderer = new ParagraphRenderer(para);

        var first = renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 180, 100)));
        var second = renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 90, 100)));

        Assert.Equal(first.OccupiedArea!.Value.Height, second.OccupiedArea!.Value.Height, 6);
        Assert.Equal(1, renderer.WrapCalls);
        Assert.Equal(FragmentsOf(Words(60)) + 1, renderer.LeadingVisits);
    }

    // What Paragraph.Add documents for 2.x: a renderer that has wrapped does not read the new run.
    [Fact]
    public void ALaterLayoutAfterParagraphAdd_readsTheLinesOfTheFirstWrap()
    {
        var para = new Paragraph([new TextRun(Words(3), Plain)]);
        var renderer = new ParagraphRenderer(para);
        var first = renderer.Layout(Context(100));

        para.Add(Words(200), Plain);
        var second = renderer.Layout(Context(100));
        var fresh = new ParagraphRenderer(para).Layout(Context(100));

        Assert.Equal(first.OccupiedArea!.Value.Height, second.OccupiedArea!.Value.Height, 6);
        Assert.Equal(1, renderer.WrapCalls);
        Assert.True(fresh.OccupiedArea!.Value.Height > first.OccupiedArea!.Value.Height);
    }

    // The exception the class remarks name: a paragraph with a reference is wrapped again in the
    // save of another document.
    [Fact]
    public void AKeptRendererWithAReference_isWrappedAgainInASecondDocument()
    {
        var renderer = new ParagraphRenderer(new Paragraph([new TextRun(Words(60), Plain), TextRun.PageReference("t", Plain)]));

        int WrapsAfterASaveAt(double pageWidth)
        {
            var document = new DocumentRenderer(new PdfDocument(), new PdfRectangle(0, 0, pageWidth, 800), new EdgeInsets(10));
            document.Add(renderer);
            document.Add(new ParagraphRenderer(new Paragraph("t", Plain) { Anchor = "t" }));
            using var ms = new MemoryStream();
            document.Render(ms);
            return renderer.WrapCalls;
        }

        var first = WrapsAfterASaveAt(400);
        var second = WrapsAfterASaveAt(200);

        Assert.True(second > first, $"{first} wraps after the first save and {second} after the second");
    }

    [Fact]
    public void ANonFiniteStyle_isRefusedOnEveryCall_notOnlyTheFirst()
    {
        var bad = new TextStyle { Font = Standard14.Helvetica, FontSize = double.NaN };
        var renderer = new ParagraphRenderer(new Paragraph("x", bad));

        Assert.Throws<InvalidOperationException>(() => renderer.Layout(Context(100)));
        Assert.Throws<InvalidOperationException>(() => renderer.Layout(Context(100)));
    }
}
