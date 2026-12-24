// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The <c>Reference</c> element of a page, heading or caption reference under PDF/UA-1 (#954,
/// ISO 14289-1, 7.9), by place, kind of reference and shape of its label.
/// </summary>
/// <remarks>
/// The cells the grid leaves out, and why:
/// <list type="bullet">
/// <item>In a heading, a heading or caption reference is refused.</item>
/// <item>A label that wraps, spans two pages, holds <c>ActualText</c> or has a cut word needs a
/// heading title: a page number and a caption count are one short word.</item>
/// <item>The grid does not split a caption or an anchored block over pages.</item>
/// </list>
/// </remarks>
public sealed class ReferenceElementGridTests
{
    private static readonly string[] Places =
        ["paragraph", "heading", "item", "nested item", "cell", "caption", "note block", "anchored block"];

    private static readonly string[] Kinds = ["page", "heading", "title", "caption", "caption count"];

    private static readonly string[] Shapes =
    [
        "one line", "wraps", "two pages", "actual text", "cut word", "two targets", "one target twice", "beside a link",
        "before a link", "a space after a link", "a space before a styled link",
    ];

    private static bool IsTitleShape(string shape) => shape is "wraps" or "two pages" or "actual text" or "cut word";

    private static bool Possible(string place, string kind, string shape)
    {
        if (place == "heading" && kind != "page") return false;
        if (IsTitleShape(shape) && kind != "title") return false;
        return !(shape == "two pages" && place is "caption" or "anchored block");
    }

    public static TheoryData<string, string, string> Cells()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var place in Places)
            foreach (var kind in Kinds)
                foreach (var shape in Shapes)
                    if (Possible(place, kind, shape))
                        data.Add(place, kind, shape);
        return data;
    }

    public static TheoryData<string, string> OneLineCells()
    {
        var data = new TheoryData<string, string>();
        foreach (var place in Places)
            foreach (var kind in Kinds)
                if (kind != "title" && Possible(place, kind, "one line"))
                    data.Add(place, kind);
        return data;
    }

    private static string Anchor(string kind) => kind switch { "page" => "t", "heading" or "title" => "h", _ => "c" };

    private static TextRun Reference(string kind, TextStyle style) => kind switch
    {
        "page" => TextRun.PageReference("t", style),
        "heading" => TextRun.HeadingReference("h", style),
        "title" => TextRun.HeadingReference("h", style, includeTitle: true),
        "caption" => TextRun.CaptionReference("c", style),
        _ => TextRun.CaptionReference("c", style, includeLabel: false),
    };

    private static TextRun[] TitleOf(string shape, TextStyle style) => shape switch
    {
        // In DejaVu Sans at 11 pt, "1 " and 30 words take 3 lines at each width a place gives the
        // text, 280 to 320 points. With 200 words they take 20 to 23 lines, and a page of 160
        // points holds 12 lines of 13.2 points, so the label is on two pages.
        "wraps" => [new(Words(30), style)],
        "two pages" => [new(Words(200), style)],
        "actual text" => [new("alpha ", style), new("beta", style) { ActualText = "gamma" }],
        // 857 points of one word, wider than any place, with no ActualText: the cut word of #941.
        "cut word" => [new(CutWord, style)],
        _ => [new("head", style)],
    };

    private static readonly string CutWord = new('m', 80);

    private static string Words(int count) => string.Join(' ', Enumerable.Range(1, count).Select(i => "w" + i));

    // The document of a cell. The targets stand after the place, so that the place starts page 1.
    private static byte[] Save(
        PdfConformance claim, bool tagged, string place, string shape, Func<TextStyle, TextRun[]> runs)
    {
        using var doc = NewDocument(claim);
        if (tagged) doc.Tagged = true;
        doc.PageSize = new PdfRectangle(0, 0, 360, 200);
        doc.Margins = new EdgeInsets(20);
        doc.HeadingNumbering = new HeadingNumbering();
        doc.CaptionNumbering = new CaptionNumbering { Tables = new CaptionCounter { Label = "Table" } };
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var plain = new TextStyle { FontRef = font, FontSize = 11 };
        var content = runs(plain);

        switch (place)
        {
            case "paragraph":
                doc.Add(new Paragraph(content));
                break;
            case "heading":
                doc.Add(new Heading(content) { Level = 0 });
                break;
            case "item":
                doc.Add(new ListElement { DefaultStyle = plain }.Add(new ListItem(content)));
                break;
            case "nested item":
                var outer = new ListItem("outer", plain);
                outer.AddChild(new ListItem(content));
                doc.Add(new ListElement { DefaultStyle = plain }.Add(outer));
                break;
            case "cell":
                var table = new TableElement { DefaultCellStyle = plain }.SetColumnWidths(300);
                table.AddRow().AddCell(new Cell(content));
                doc.Add(table);
                break;
            case "caption":
                doc.Add(new ListElement { DefaultStyle = plain, Caption = new Caption(content) }.Add("x", plain));
                break;
            case "note block":
                doc.Add(new NoteBlock().Add(new Paragraph(content)));
                break;
            default:
                doc.Add(new AnchoredBlock(300).Add(new Paragraph(content)));
                break;
        }

        doc.Add(new Heading(TitleOf(shape, plain)) { Level = 0, Anchor = "h" });
        doc.Add(new Paragraph("target", plain) { Anchor = "t" });
        doc.Add(new Paragraph("second target", plain) { Anchor = "u" });
        var captioned = new TableElement
        {
            DefaultCellStyle = plain,
            Caption = new Caption("totals", plain),
            Anchor = "c",
        }.SetColumnWidths(200);
        captioned.AddRow().AddCell("row");
        doc.Add(captioned);

        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static TextRun[] Runs(string kind, string shape, TextStyle plain)
    {
        TextStyle Own() => new() { FontRef = plain.FontRef, FontSize = plain.FontSize, LinkAnchor = Anchor(kind) };
        TextStyle Styled() => new()
        {
            FontRef = plain.FontRef,
            FontSize = 9,
            Color = new ColorRgb(1, 0, 0),
            LinkAnchor = Anchor(kind),
        };
        return shape switch
        {
            "two targets" => [Reference(kind, plain), TextRun.PageReference("u", plain)],
            "one target twice" => [Reference(kind, plain), new(" ", plain), Reference(kind, plain)],
            "beside a link" => [new("see", Own()), Reference(kind, plain)],
            "before a link" => [Reference(kind, plain), new("see", Own())],
            "a space after a link" => [new("see", Own()), new(" ", plain), Reference(kind, plain)],
            "a space before a styled link" => [Reference(kind, plain), new(" ", plain), new("see", Styled())],
            _ => [Reference(kind, plain)],
        };
    }

    private static List<string> ContentsOf(TaggedLinkSupport read) =>
        [.. read.Annotations().Select(a => read.Contents(a)!)];

    [Theory]
    [MemberData(nameof(Cells))]
    public void UnderPdfUa1_everyReferenceIsInOneReferenceThatHoldsOnlyItsLinks(string place, string kind, string shape)
    {
        var bytes = Save(PdfConformance.PdfUA1, false, place, shape, plain => Runs(kind, shape, plain));
        var read = new TaggedLinkSupport(bytes);
        var references = CaptionSupport.Subtrees(bytes, "Reference");
        var annotations = read.Annotations();

        if (shape == "two pages")
        {
            Assert.True(annotations.Count >= 2, $"the label is on {annotations.Count} page");
            Assert.Equal(["Reference(" + string.Join(",", Enumerable.Repeat("Link", annotations.Count)) + ")"], references);
        }
        else
        {
            var count = shape == "two targets" ? 2 : 1;
            Assert.Equal(Enumerable.Repeat("Reference(Link)", count), references);
            Assert.Equal(count, annotations.Count);
        }

        // Every Link of the file is one of the citation's, and each holds its annotation.
        Assert.Equal(annotations.Count, read.LinkElements().Count);
        Assert.Equal(
            annotations.Select(a => $"obj:{a}").Order(),
            read.LinkElements().SelectMany(l => read.Kids(l).Where(k => k.StartsWith("obj:", StringComparison.Ordinal))).Order());

        // The Reference stands where the text does: in the heading, or in a paragraph.
        var holder = place == "heading" ? "H1" : "P";
        Assert.Contains(CaptionSupport.Subtrees(bytes, holder), tree => tree.Contains("Reference(Link", StringComparison.Ordinal));

        var contents = ContentsOf(read);
        switch (kind)
        {
            case "page": Assert.Matches(@"\d", contents[0]); break;
            case "heading": Assert.Contains("1", contents[0], StringComparison.Ordinal); break;
            case "caption": Assert.Contains("Table 1", contents[0], StringComparison.Ordinal); break;
            case "caption count": Assert.DoesNotContain("Table", contents[0], StringComparison.Ordinal); break;
        }

        if (shape is "beside a link" or "a space after a link") Assert.StartsWith("see", contents[0], StringComparison.Ordinal);
        if (shape is "before a link" or "a space before a styled link") Assert.EndsWith("see", contents[0], StringComparison.Ordinal);
        if (shape == "actual text") Assert.Contains("gamma", contents[0], StringComparison.Ordinal);
        if (shape == "cut word")
        {
            Assert.Contains(CutWord, contents[0], StringComparison.Ordinal);
            // Two sequences: the target heading holds the same word and is cut too.
            var streams = string.Join('\n', TaggedLinkSupport.Streams(bytes));
            Assert.True(Regex.Count(streams, "/ActualText") >= 2, "the label's word has none");
        }
    }

    // A page end after the caller's link, then a no-break space of a run without a link, which the
    // paragraph shows itself, and then the label. All three are one link. The Reference of the first
    // page does not take the label's Link, which would put it in front of the space.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnderPdfUa1_aCallersLinkOnPageOne_andTheReferenceOnPageTwo(bool spaceBetween)
    {
        // Eleven lines, then "see" on the twelfth, the last of the first page.
        var bytes = Save(PdfConformance.PdfUA1, false, "paragraph", "one line", plain =>
        {
            var own = new TextStyle { FontRef = plain.FontRef, FontSize = plain.FontSize, LinkAnchor = "h" };
            List<TextRun> runs = [new(string.Concat(Enumerable.Repeat("x\n", 11)), plain), new("see\n", own)];
            if (spaceBetween) runs.Add(new("\u00A0 ", plain));
            runs.Add(Reference("heading", plain));
            return [.. runs];
        });

        Assert.Equal(2, new TaggedLinkSupport(bytes).Annotations().Count);
        string[] expected = spaceBetween ? ["Reference(Link)", "Reference(Link)"] : ["Reference(Link,Link)"];
        Assert.Equal(expected, CaptionSupport.Subtrees(bytes, "Reference"));
    }

    // Each draw of one laid-out paragraph makes a P of its own, and the Link goes into a Reference of
    // that P, not into the one the first draw made.
    [Fact]
    public void UnderPdfUa1_aParagraphDrawnTwice_hasAReferenceInEachP()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        var piece = new ParagraphRenderer(new Paragraph([TextRun.PageReference("t", style)]));
        doc.Add(piece);
        doc.Add(new DrawAgain(piece));
        doc.Add(new Paragraph("target", style) { Anchor = "t" });

        using var ms = new MemoryStream();
        doc.Save(ms);

        var paragraphs = CaptionSupport.Subtrees(ms.ToArray(), "P");
        Assert.Equal(2, paragraphs.Count(p => p == "P(Reference(Link))"));
    }

    // The second save wraps the paragraph again, so nothing of the first link is left in it.
    [Fact]
    public void UnderPdfUa1_aKeptParagraphInASecondDocument_hasAReferenceOfItsOwn()
    {
        ParagraphRenderer? kept = null;
        for (var n = 0; n < 2; n++)
        {
            using var doc = NewDocument(PdfConformance.PdfUA1);
            var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
            kept ??= new ParagraphRenderer(new Paragraph([TextRun.PageReference("t", style)]));
            doc.Add(kept);
            doc.Add(new Paragraph("target", style) { Anchor = "t" });

            using var ms = new MemoryStream();
            doc.Save(ms);

            Assert.Equal(["Reference(Link)"], CaptionSupport.Subtrees(ms.ToArray(), "Reference"));
        }
    }

    [Fact]
    public void UnderPdfUa1_aRepeatedHeaderRow_holdsOneReferenceOnEachPage()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 360, 200);
        doc.Margins = new EdgeInsets(20);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 };
        var table = new TableElement { DefaultCellStyle = style }.SetColumnWidths(300);
        table.AddHeaderRow().AddCell(new Cell([TextRun.PageReference("t", style)]));
        // More rows than the 160 points of one page hold.
        for (var i = 0; i < 20; i++)
            table.AddRow().AddCell("row");
        doc.Add(table);
        doc.Add(new Paragraph("target", style) { Anchor = "t" });

        using var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();

        var pages = new TaggedLinkSupport(bytes).Annotations().Count;
        Assert.True(pages >= 2, $"the header row is on {pages} page");
        Assert.Equal(Enumerable.Repeat("Reference(Link)", pages), CaptionSupport.Subtrees(bytes, "Reference"));
    }

    // Draws a piece that the document holds a second time, as it was laid out. The document resolves
    // the reference for the piece; it would refuse one that only this renderer held.
    private sealed class DrawAgain(IRenderer laidOut) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 30));

        public void Draw(DrawContext ctx) => laidOut.Draw(ctx);
    }

    // A caller's own link with the same text makes the same page content, the same annotation and no
    // Reference: the element is the one thing a reference adds.
    [Theory]
    [MemberData(nameof(OneLineCells))]
    public void UnderPdfUa1_aReferenceDiffersFromACallersLinkOnlyByTheElement(string place, string kind)
    {
        var reference = Save(PdfConformance.PdfUA1, false, place, "one line", plain => Runs(kind, "one line", plain));
        var read = new TaggedLinkSupport(reference);
        var label = Assert.Single(ContentsOf(read));

        var own = Save(PdfConformance.PdfUA1, false, place, "one line", plain =>
            [new TextRun(label, new TextStyle { FontRef = plain.FontRef, FontSize = plain.FontSize, LinkAnchor = Anchor(kind) })]);
        var other = new TaggedLinkSupport(own);

        Assert.Empty(CaptionSupport.Subtrees(own, "Reference"));
        Assert.Equal([label], ContentsOf(other));
        Assert.Equal(PreformattedSupport.PageContents(own), PreformattedSupport.PageContents(reference));
        Assert.Equal(other.Rect(other.Annotations()[0]), read.Rect(read.Annotations()[0]));
        Assert.Equal(
            CaptionSupport.Tree(own),
            CaptionSupport.Tree(reference).Replace("Reference(Link)", "Link", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void WithoutTheUaClaim_thereIsNoReference(string place, string kind, string shape)
    {
        foreach (var (claim, tagged) in new[]
        {
            (PdfConformance.None, false), (PdfConformance.None, true), (PdfConformance.PdfA2a, false),
            (PdfConformance.PdfA2b, false), (PdfConformance.PdfA2u, false),
        })
        {
            var text = Encoding.Latin1.GetString(Save(claim, tagged, place, shape, plain => Runs(kind, shape, plain)));
            Assert.DoesNotMatch(@"/S /(Reference|Link)\b", text);
        }
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("heading")]
    [InlineData("item")]
    [InlineData("nested item")]
    [InlineData("cell")]
    [InlineData("caption")]
    [InlineData("note block")]
    [InlineData("anchored block")]
    public void VeraPdf_acceptsAReferenceInEveryPlace(string place)
    {
        var bytes = Save(PdfConformance.PdfUA1, false, place, "two targets", plain => Runs("page", "two targets", plain));

        Assert.Equal(2, CaptionSupport.Subtrees(bytes, "Reference").Count);
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }
}
