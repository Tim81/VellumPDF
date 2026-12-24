// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #789: a document that sets no range band and switches no new token on saves what it saved before
/// the feature, and a range band no taller than the document's moves nothing on a page but the band.
/// </summary>
public sealed class RangeBandByteIdentityTests
{
    // The digest of every line of RangeBandCorpus.Outcome: the normalised SHA-256 of the file with a
    // pinned timestamp and document id, the exception type and message of each refused document, and
    // each diagnostic and band report, except the #583 items, which the test counts. Computed on this branch; the same corpus run through origin/main
    // at c108a11, which has no range band, gave the same whole-file SHA-256, exception and report on
    // every one of its documents when the two builds were run side by side.
    // #598 changed the digest: the corpus holds literal brace tokens, which now add an UnknownBandToken
    // item. Run through origin/main 0d9daf4b and through this branch, the outcome lines differ only by
    // those items, except for 19 documents with the strict switch on, which are refused in both and
    // are now refused for the token, before the layout, instead of for a cut band after it.
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    // #303: re-recorded; the corpus's PDF/UA-1 band artifacts now have a property list. With that switched
    // off, this build gave the digest it replaces.
    // #587: re-recorded for the Figure BBox. With that switched off, this build gave the digest it
    // replaces.
    // #587: a pie chart's box also moved, by the bulge of its curve. Compared with main file by file:
    // only the Figure /BBox attributes differ.
    // A strict refusal made once the layout had started now ends with one more sentence
    // (LayoutDiagnosticsTests.Spent). It is taken off where it ends the message of a strict refusal,
    // before the line is hashed, so the digest keeps its value and shows that nothing else moved; the
    // sentence anywhere else stays in the line. The sentence itself is pinned by
    // LayoutDiagnosticsTests.Strict_aRefusalAfterTheLayoutStartedSaysTheDocumentCannotBeSavedAgain.
    // A refusal can also name an error the channel dropped, which reads differently as a whole; the
    // test fails by name if a document of this corpus ever gives one.
    // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
    // #285: re-recorded; a paragraph or heading that a page end splits is one element.
    private const string CorpusDigest = "A9159FB3507F2F4993F63147FB62A0BB93CB953AB0C0426082F38E4513FD3640";

    [Fact]
    public void TheCorpus_savesWhatABuildWithoutTheFeatureSaved()
    {
        var png = ImageFixtures.Png();
        var lines = new StringBuilder();
        var refused = 0;
        var spent = 0;
        var figureDocuments = new HashSet<int>();
        for (var i = 0; i < RangeBandCorpus.Count; i++)
        {
            var line = RangeBandCorpus.Outcome(
                i, DejaVuPath, png, b => PlacementLoopSupport.NormalisedSha256(b, foldToUnicodeLineEnds: true),
                (claim, tagged, code) =>
                {
                    Assert.True(tagged, $"document {i} is untagged and reports {code}");
                    Assert.Equal(
                        claim == PdfConformance.PdfUA1
                            ? LayoutDiagnosticCode.FigureWithoutAltText
                            : LayoutDiagnosticCode.FigureWithPlaceholderAltText,
                        code);
                    figureDocuments.Add(i);
                });
            if (line.Contains(" EX ", StringComparison.Ordinal)) refused++;
            Assert.DoesNotContain("This report was dropped past the channel's limit", line, StringComparison.Ordinal);
            // Only at the end of a strict refusal's message, and never where a band token refused the save
            // before the layout.
            var end = line.IndexOf(LayoutDiagnosticsTests.Spent + " | ", StringComparison.Ordinal);
            if (end >= 0)
            {
                Assert.Contains(" EX System.InvalidOperationException: StrictDiagnostics refused the save: ", line[..end], StringComparison.Ordinal);
                Assert.DoesNotContain("refused the save: UnknownBandToken", line[..end], StringComparison.Ordinal);
                line = line.Remove(end, LayoutDiagnosticsTests.Spent.Length);
                spent++;
            }

            lines.Append(line).Append('\n');
        }

        // The corpus is not mostly refusals: it saves most of its documents, and refuses some.
        Assert.InRange(refused, 20, RangeBandCorpus.Count / 3);
        Assert.True(spent > 0, "no strict refusal made after the layout in the corpus");
        // The tagged documents of the corpus that draw an image or a chart without text (#583). Strict documents
        // refused for a band token before the layout draw nothing and are not counted.
        Assert.Equal(146, figureDocuments.Count);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString())));
        Assert.True(CorpusDigest == digest, $"computed {digest} over {RangeBandCorpus.Count} documents, {refused} refused");
    }

    // ── Range bands no taller than the document's ────────────────────────────

    private enum Mode
    {
        WithRangeBands,
        RangeBandsRemoved,
        EmptyBandsOfTheSameHeight,
    }

    private static int H(int i, int salt, int n) =>
        (int)(((ulong)(uint)(i * 7919 + salt * 104729) * 2654435761UL >> 7) % (ulong)n);

    private static readonly PdfPageLabelStyle[] Styles =
        [PdfPageLabelStyle.Decimal, PdfPageLabelStyle.LowerRoman, PdfPageLabelStyle.UpperRoman];

    // A band the range sets, in the shape the mode asks for: the real one, none, or an empty one of
    // the same height, which draws nothing and keeps the height.
    private static RunningBand? RangeBand(int i, int salt, double documentHeight, TextStyle style, Mode mode, out bool none)
    {
        none = false;
        switch (H(i, salt, 4))
        {
            case 0:
                return null;
            case 1:
                none = true;
                return null;
        }

        var height = H(i, salt + 1, 2) == 0 ? 20 : documentHeight;
        var template = H(i, salt + 2, 2) == 0 ? "r {page}/{pages}" : "r {rangepages}";
        return mode switch
        {
            Mode.WithRangeBands => new RunningBand(template, style) { Height = height, RangePagesToken = true },
            Mode.EmptyBandsOfTheSameHeight => new RunningBand("", style) { Height = height },
            _ => null,
        };
    }

    private static Document SameAreaDocument(int i, Mode mode)
    {
        var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, 300),
            Margins = new EdgeInsets(20),
            MirrorMargins = H(i, 1, 4) == 0,
        };
        var body = new TextStyle { Font = Standard14.Courier, FontSize = 10 };
        var band = new TextStyle { Font = H(i, 2, 2) == 0 ? Standard14.Helvetica : Standard14.Courier, FontSize = 9 };
        var headerHeight = H(i, 3, 2) == 0 ? 30.0 : 40.0;
        var footerHeight = H(i, 4, 2) == 0 ? 30.0 : 40.0;
        doc.Header = mode == Mode.EmptyBandsOfTheSameHeight
            ? new RunningBand("", band) { Height = headerHeight }
            : new RunningBand("doc {page}", band) { Height = headerHeight };
        doc.Footer = mode == Mode.EmptyBandsOfTheSameHeight
            ? new RunningBand("", band) { Height = footerHeight }
            : new RunningBand("doc {pages}", band) { Height = footerHeight };

        for (var c = 0; c < 3; c++)
        {
            var header = RangeBand(i, 10 + c * 10, headerHeight, band, mode, out var noHeader);
            var footer = RangeBand(i, 15 + c * 10, footerHeight, band, mode, out var noFooter);
            var keepFlags = mode != Mode.RangeBandsRemoved;
            var range = new PageLabelRange(Styles[H(i, 40 + c, 3)], null, 1 + H(i, 50 + c, 3))
            {
                Header = header,
                Footer = footer,
                NoHeader = keepFlags && noHeader,
                NoFooter = keepFlags && noFooter,
            };
            if (c == 0)
                doc.PageLabel = range;
            else
                doc.Add(new PageBreak { Recto = H(i, 60 + c, 3) == 0, PageLabel = range });

            for (var p = 0; p < 3 + H(i, 70 + c, 6); p++)
                doc.Add(new Paragraph(string.Join(' ', Enumerable.Repeat($"Paragraph {c}.{p} runs on and on", 9)), body)
                {
                    Margins = new EdgeInsets(H(i, 80 + p, 4) * 20, 0, 6, 0),
                });
        }

        return doc;
    }

    private static string FontNames(string content) => Regex.Replace(content, @"/F\d+ ", "/F ");

    private static List<(int Page, double Y, double X, double W, double H)> Placements(Document doc, out List<string> pages)
    {
        var renderer = doc.CreateRenderer();
        renderer.RecordPlacements = true;
        using var ms = new MemoryStream();
        renderer.Render(ms);
        pages = PageContents(ms.ToArray());
        return [.. renderer.DrawPlan!.Placements.Select(p => (p.PageIndex, p.Y, p.Box.X, p.Box.Width, p.Box.Height))];
    }

    [Fact]
    public void RangeBandsNoTallerThanTheDocuments_changeNeitherThePagesNorTheBody()
    {
        const int documents = 320;
        var withBands = 0;
        var pageCount = 0;
        for (var i = 0; i < documents; i++)
        {
            using var test = SameAreaDocument(i, Mode.WithRangeBands);
            using var removed = SameAreaDocument(i, Mode.RangeBandsRemoved);
            using var empty = SameAreaDocument(i, Mode.EmptyBandsOfTheSameHeight);
            if (test.PageLabel is { Header: not null } or { Footer: not null }) withBands++;

            var a = Placements(test, out var testPages);
            var b = Placements(removed, out var removedPages);
            var c = Placements(empty, out var emptyPages);

            // The pages and where each element lands are those of the document with no range band.
            Assert.Equal(removedPages.Count, testPages.Count);
            Assert.Equal(b, a);
            Assert.Equal(c, a);

            // The body of every page is what the same document draws with bands that draw nothing and
            // keep their height: the page begins with that content, and the rest is band operators. A
            // Standard 14 font a band is first to use takes the next resource number, so the numbers
            // are not compared.
            Assert.Equal(emptyPages.Count, testPages.Count);
            for (var p = 0; p < testPages.Count; p++)
                Assert.StartsWith(FontNames(emptyPages[p]), FontNames(testPages[p]), StringComparison.Ordinal);
            pageCount += testPages.Count;
        }

        // The corpus reaches ranges with bands, and several pages each.
        Assert.True(withBands > 50, $"{withBands} documents start with a range band");
        Assert.True(pageCount > documents * 3, $"{pageCount} pages");
    }

    [Fact]
    public void ABandThatOnlyUsesTheBodysFonts_leavesTheBodyBytesUnnormalised()
    {
        // With the bands in the body's own font, nothing a band registers renumbers a resource.
        var body = new TextStyle { Font = Standard14.Courier, FontSize = 10 };

        Document Make(bool empty)
        {
            var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 300), Margins = new EdgeInsets(20) };
            doc.Header = new RunningBand(empty ? "" : "d", body) { Height = 30 };
            doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal)
            {
                Footer = new RunningBand(empty ? "" : "r {rangepages}", body) { Height = 20, RangePagesToken = true },
            };
            for (var p = 0; p < 4; p++)
                doc.Add(new Paragraph(string.Join(' ', Enumerable.Repeat("words that fill the line", 30)), body));
            return doc;
        }

        using var real = Make(false);
        using var reference = Make(true);
        var a = PageContents(Save(real));
        var b = PageContents(Save(reference));
        Assert.True(a.Count >= 2);
        for (var p = 0; p < a.Count; p++)
            Assert.StartsWith(b[p], a[p], StringComparison.Ordinal);
    }
}
