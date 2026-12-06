// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A captioned image is one Div whose children are the Figure and then the Caption (#811; ISO 32000-2,
/// Table 372 and ISO/TS 32005, Table 5). The alternate description stays on the Figure, because it
/// replaces the whole element it is on (ISO 32000-2, 14.9.3). Image captions are After only, so
/// there is no Div with the Caption first.
/// </summary>
public sealed class CaptionImageDivTests
{
    private static List<(string Type, string Dict)> StructElems(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var result = new List<(string, string)>();
        foreach (Match obj in Regex.Matches(text, @"(?m)^(\d+) 0 obj\n<<(.*?)>>\nendobj", RegexOptions.Singleline))
        {
            if (!obj.Groups[2].Value.Contains("/Type /StructElem", StringComparison.Ordinal)) continue;
            result.Add((Regex.Match(obj.Groups[2].Value, @"/S /(\w+)").Groups[1].Value, obj.Groups[2].Value));
        }

        return result;
    }

    private static string Doc1(Action<Document> fill)
    {
        using var doc = Doc();
        fill(doc);
        return Tree(Save(doc));
    }

    [Fact]
    public void TheDivHoldsTheFigureThenTheCaptionAndOnlyTheFigureHoldsTheAltText()
    {
        using var doc = Doc();
        doc.Add(Image(10, 10, Cap("Figure 1. A square"), width: 60));
        var elems = StructElems(Save(doc));

        var div = Assert.Single(elems, e => e.Type == "Div");
        Assert.DoesNotContain("/Alt", div.Dict, StringComparison.Ordinal);
        Assert.DoesNotContain("/BBox", div.Dict, StringComparison.Ordinal);
        Assert.DoesNotContain("/Lang", div.Dict, StringComparison.Ordinal);
        Assert.DoesNotContain("/A ", div.Dict, StringComparison.Ordinal);
        Assert.Single(elems, e => e.Type == "Figure" && e.Dict.Contains("/Alt", StringComparison.Ordinal));
        Assert.Single(elems, e => e.Dict.Contains("/Alt", StringComparison.Ordinal));
        Assert.DoesNotContain(elems, e => e.Type == "Caption" && e.Dict.Contains("/Alt", StringComparison.Ordinal));
    }

    [Fact]
    public void TheKidsOfTheDivAreTheFigureAndThenTheCaption()
    {
        using var doc = Doc();
        doc.Add(Image(10, 10, Cap("Figure 1"), width: 60));
        var text = Encoding.Latin1.GetString(Save(doc));
        var kids = Regex.Match(text, @"/S /Div[^>]*?/K \[(\d+) 0 R (\d+) 0 R\]|/K \[(\d+) 0 R (\d+) 0 R\][^>]*?/S /Div");
        Assert.True(kids.Success, "the Div has two children");
        var refs = kids.Groups.Cast<Group>().Skip(1).Where(g => g.Success).Select(g => g.Value).ToArray();
        Assert.Equal("Figure", TypeOf(text, refs[0]));
        Assert.Equal("Caption", TypeOf(text, refs[1]));
    }

    private static string TypeOf(string text, string obj) =>
        Regex.Match(text, @"(?m)^" + obj + @" 0 obj\n<<.*?/S /(\w+)", RegexOptions.Singleline).Groups[1].Value;

    [Fact]
    public void AnImageAddedTwiceIsTwoDivs() =>
        Assert.Equal(
            "Document(Div(Figure,Caption(P)),Div(Figure,Caption(P)))",
            Doc1(d => { var i = Image(10, 10, Cap("Figure 1"), width: 60); d.Add(i); d.Add(i); }));

    [Fact]
    public void ACaptionWithALinkOrAPageReferenceIsStillTheLastChildOfTheDiv()
    {
        var link = new TextStyle { Font = Courier10.Font, FontSize = 10, LinkUri = "https://example.com/" };
        var tree = Doc1(d => d.Add(Image(10, 10, new Caption([new TextRun("see ", Courier10), new TextRun("site", link)]), width: 60)));
        Assert.StartsWith("Document(Div(Figure,Caption(", tree, StringComparison.Ordinal);
        Assert.EndsWith("))", tree, StringComparison.Ordinal);

        var reference = Doc1(d =>
        {
            d.Add(new Paragraph("target", Courier10) { Anchor = "t" });
            d.Add(Image(10, 10, new Caption([new TextRun("p. ", Courier10), TextRun.PageReference("t", Courier10)]), width: 60));
        });
        Assert.Equal("Document(P,Div(Figure,Caption(P)))", reference);
    }

    [Fact]
    public void EachDivKeepsItsFigureAndCaptionOnOnePageWhenImagesBreakAcrossPages()
    {
        using var doc = Doc();
        for (var i = 1; i <= 8; i++) doc.Add(Image(10, 10, Cap("Figure " + i), width: 100));
        var pdf = Save(doc);
        Assert.Equal(string.Join(',', Enumerable.Repeat("Div(Figure,Caption(P))", 8)), Regex.Match(Tree(pdf), @"Document\((.*)\)").Groups[1].Value);
        var pages = PageTexts(pdf);
        Assert.True(pages.Count > 1, "the images spill to a second page");
        for (var i = 1; i <= 8; i++)
            Assert.Single(pages, p => p.Contains("Figure " + i));
    }
}
