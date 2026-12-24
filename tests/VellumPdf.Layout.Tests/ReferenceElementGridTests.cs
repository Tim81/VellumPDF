// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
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
        ["one line", "wraps", "two pages", "actual text", "cut word", "two targets", "one target twice", "beside a link"];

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
        "wraps" => [new(Words(30), style)],
        "two pages" => [new(Words(120), style)],
        "actual text" => [new("alpha ", style), new("beta", style) { ActualText = "gamma" }],
        "cut word" => [new(new string('m', 80), style) { ActualText = "gamma" }],
        _ => [new("head", style)],
    };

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
        return shape switch
        {
            "two targets" => [Reference(kind, plain), TextRun.PageReference("u", plain)],
            "one target twice" => [Reference(kind, plain), new(" ", plain), Reference(kind, plain)],
            "beside a link" => [new("see", Own()), Reference(kind, plain)],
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

        if (shape == "beside a link") Assert.StartsWith("see", contents[0], StringComparison.Ordinal);
        if (shape is "actual text" or "cut word") Assert.Contains("gamma", contents[0], StringComparison.Ordinal);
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
