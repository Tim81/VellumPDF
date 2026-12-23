// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>Where one tagged link ends and the next starts under PDF/UA-1 (#550), and what is written for each.</summary>
public sealed class TaggedLinkGridTests
{
    private const string U = "https://example.com/a";
    private const string V = "https://example.com/b";

    private sealed record Styles(TextStyle Plain)
    {
        internal TextStyle Uri(string uri) => new() { FontRef = Plain.FontRef, FontSize = Plain.FontSize, LinkUri = uri };

        internal TextStyle Anchor(string name) => new() { FontRef = Plain.FontRef, FontSize = Plain.FontSize, LinkAnchor = name };
    }

    /// <summary>
    /// One row: the input, the description of each annotation in file order (one Link element each),
    /// and the number of quads of each; or the exception the save throws.
    /// </summary>
    private sealed record Row(Action<Document, Styles> Build, string[]? Contents = null, int[]? Quads = null, Type? Throws = null);

    private static Paragraph P(params TextRun[] runs) => new(runs);

    private static TextRun R(string text, TextStyle style) => new(text, style);

    private static Paragraph Target(Styles s) => new("target", s.Plain) { Anchor = "t" };

    private static readonly Dictionary<string, Row> Rows = new(StringComparer.Ordinal)
    {
        ["adjacent runs of one target are one link"] = new(
            (d, s) => d.Add(P(R("one ", s.Uri(U)), R("two", s.Uri(U)))), ["one two"], [1]),
        ["adjacent runs of two targets are two links"] = new(
            (d, s) => d.Add(P(R("one ", s.Uri(U)), R("two", s.Uri(V)))), ["one", "two"], [1, 1]),
        ["a URI and an anchor of one text are two links"] = new(
            (d, s) => { d.Add(Target(s)); d.Add(P(R("one ", s.Uri("t")), R("two", s.Anchor("t")))); }, ["one", "two"], [1, 1]),
        ["an unlinked word between ends the link"] = new(
            (d, s) => d.Add(P(R("one", s.Uri(U)), R(" or ", s.Plain), R("two", s.Uri(U)))), ["one", "two"], [1, 1]),
        ["unlinked space between does not end the link"] = new(
            (d, s) => d.Add(P(R("one", s.Uri(U)), R("   ", s.Plain), R("two", s.Uri(U)))), ["one two"], [1]),
        ["a tab with a leader inside a link starts a quad"] = new(
            (d, s) => d.Add(new Paragraph([R("title", s.Uri(U)), R("\t", s.Uri(U)), R("12", s.Uri(U))])
            {
                TabStops = [new TabStop(300, TabAlignment.Right, TabLeader.Dots)],
            }), ["title 12"], [2]),
        ["linked spaces only draw no link"] = new(
            (d, s) => d.Add(P(R("a", s.Plain), R("   ", s.Uri(U)), R("b", s.Plain))), [], []),
        ["an empty linked run draws no link"] = new(
            (d, s) => d.Add(P(R("a", s.Plain), R("", s.Uri(U)), R("b", s.Plain))), [], []),
        ["a linked no-break space is described by its URI"] = new(
            (d, s) => d.Add(P(R("a ", s.Plain), R("\u00A0", s.Uri(U)), R(" b", s.Plain))), [U], [1]),
        ["a linked no-break space with an empty URI is refused"] = new(
            (d, s) => d.Add(P(R("a ", s.Plain), R("\u00A0", s.Uri("")), R(" b", s.Plain))), Throws: typeof(InvalidOperationException)),
        ["linked text with an empty URI is described by the text"] = new(
            (d, s) => d.Add(P(R("here", s.Uri("")))), ["here"], [1]),
        ["a linked tab that advances past every stop is described by its URI"] = new(
            (d, s) => d.Add(new Paragraph([R("\t\t\t", s.Uri(U))]) { TabStops = [new TabStop(1)] }), [U], [1]),
        ["a link that starts and ends inside a word covers its part"] = new(
            (d, s) => d.Add(P(R("un", s.Plain), R("break", s.Uri(U)), R("able", s.Plain))), ["break"], [1]),
        ["a word broken over lines has one annotation and no space in its description"] = new(
            (d, s) => d.Add(P(R(new string('m', 60), s.Uri(U)))), [new string('m', 60)], [3]),
        ["a link over several lines is one annotation with a quad a line"] = new(
            (d, s) => d.Add(P(R(string.Join(' ', Enumerable.Repeat("word", 40)), s.Uri(U)))), [string.Join(' ', Enumerable.Repeat("word", 40))], [4]),
        ["a justified line of an embedded font has one quad"] = new(
            (d, s) => d.Add(new Paragraph([R("one two " + new string('m', 28), s.Uri(U))]) { Alignment = HorizontalAlignment.Justify }),
            ["one two " + new string('m', 28)], [2]),
        ["controls and white space are cleaned"] = new(
            (d, s) => d.Add(P(R("a\u001Bb  c\u0001d \uE000", s.Uri(U)))), ["a b c d \uE000"], [1]),
        ["a lone surrogate in the URI that describes a link is U+FFFD"] = new(
            (d, s) => d.Add(P(R("\u00A0", s.Uri("x\uD800")))), ["x\uFFFD"], [1]),
        ["a heading that is a link"] = new(
            (d, s) => d.Add(new Heading([R("head", s.Uri(U))]) { Level = 0 }), ["head"], [1]),
        ["a caption link"] = new(
            (d, s) => d.Add(new ListElement { Caption = new Caption([R("cap", s.Uri(U))]) }.Add("item", s.Plain)), ["cap"], [1]),
        ["a note block link"] = new(
            (d, s) => { d.Add(Target(s)); d.Add(new NoteBlock().Add(new Paragraph([R("note", s.Anchor("t"))]))); }, ["note"], [1]),
        ["an anchored block link"] = new(
            (d, s) => d.Add(new AnchoredBlock(150).Add(new Paragraph([R("boxed", s.Uri(U))]))), ["boxed"], [1]),
        ["a page reference"] = new(
            (d, s) => { d.Add(Target(s)); d.Add(P(R("page ", s.Plain), TextRun.PageReference("t", s.Plain))); }, ["1"], [1]),
        ["a heading reference"] = new(
            (d, s) =>
            {
                d.HeadingNumbering = new HeadingNumbering();
                d.Add(new Heading("head", s.Plain) { Level = 0, Anchor = "h" });
                d.Add(P(R("see ", s.Plain), TextRun.HeadingReference("h", s.Plain)));
            }, ["1"], [1]),
        ["a list marker with a linked item style is a link of its own"] = new(
            (d, s) => d.Add(new ListElement().Add("item text", s.Uri(U))), ["item text", "item text"], [1, 1]),
        ["a list marker of an item whose runs are not linked takes the item's text"] = new(
            (d, s) => d.Add(new ListElement().Add(new ListItem([R("plain ", s.Plain), R("runs", s.Plain)]) { Style = s.Uri(U) })),
            ["plain runs"], [1]),
        ["a link over a page break has one annotation a page, each with the whole description"] = new(
            (d, s) => d.Add(P(R(string.Join(' ', Enumerable.Repeat("word", 150)), s.Uri(U)))),
            [string.Join(' ', Enumerable.Repeat("word", 150)), string.Join(' ', Enumerable.Repeat("word", 150))], [12, 3]),
        ["a table cell run with an anchor is still refused"] = new(
            (d, s) => { d.Add(Target(s)); var table = new TableElement(); table.AddRow().AddCell(new Cell([R("cell", s.Anchor("t"))])); d.Add(table); },
            Throws: typeof(InvalidOperationException)),
        ["a table of contents is still refused"] = new(
            (d, s) => { d.Add(new TableOfContents()); d.Add(new Heading("head", s.Plain) { Level = 0 }); },
            Throws: typeof(InvalidOperationException)),
        ["a band style with an anchor is still refused"] = new(
            (d, s) => { d.Add(Target(s)); d.Footer = new RunningBand("foot", s.Anchor("t")); },
            Throws: typeof(InvalidOperationException)),
    };

    public static TheoryData<string> Names => new(Rows.Keys);

    [Theory]
    [MemberData(nameof(Names))]
    public void UnderUa1_theLinksAreAsTheGridSays(string name)
    {
        var row = Rows[name];
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 360, 200);
        doc.Margins = new EdgeInsets(20);
        var styles = new Styles(new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11 });
        row.Build(doc, styles);
        using var ms = new MemoryStream();

        if (row.Throws is not null)
        {
            var refusal = Assert.Throws(row.Throws, () => doc.Save(ms));
            // A blank link is refused while it is drawn, the others before any layout.
            var when = refusal.Message.Contains("has no text to describe it", StringComparison.Ordinal)
                ? "cannot be saved again"
                : "Nothing has been laid out";
            Assert.Contains(when, refusal.Message, StringComparison.Ordinal);
            return;
        }

        doc.Save(ms);
        var read = new TaggedLinkSupport(ms.ToArray());
        var annotations = read.Annotations();
        Assert.Equal(row.Contents!, annotations.Select(a => read.Contents(a)!));
        Assert.Equal(row.Quads!, annotations.Select(read.Quads));
        Assert.Equal(annotations.Count, read.LinkElements().Count);
    }
}
