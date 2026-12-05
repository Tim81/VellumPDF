// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The names the library generates for the headings of a table of contents start with a prefix a
/// caller's own anchors, links and page references may not use (#294). The refusal comes from the
/// save, before any layout, in every document: whether it holds a table or not.
/// </summary>
public sealed class ReservedAnchorPrefixTests
{
    private const string Reserved = "_vellum-toc-1";

    public static TheoryData<string, string, Func<Document>> Carriers => new()
    {
        { "a paragraph anchor", "Paragraph 0", () => With(new Paragraph("text", Helv(10)) { Anchor = Reserved }) },
        { "a heading anchor", "Heading 0", () => With(new Heading("title", Helv(10)) { Anchor = Reserved }) },
        { "a run anchor", "Paragraph 1 (run 0)", () => With(new Paragraph("filler", Helv(10)), new Paragraph([new TextRun("run", Helv(10)) { Anchor = Reserved }])) },
        { "a list item anchor", "List 0", () => With(new ListElement { DefaultStyle = Helv(10) }.Add(new ListItem("item", Helv(10)) { Anchor = Reserved })) },
        { "a table anchor", "Table 0", () => With(new TableElement { Anchor = Reserved }.SetColumnWidths(100)) },
        { "a preformatted anchor", "Preformatted 0", () => With(new Preformatted("code", Helv(10)) { Anchor = Reserved }) },
        { "a link style", "Paragraph 1", () => With(new Paragraph("target", Helv(10)) { Anchor = "target" }, new Paragraph("link", new TextStyle { Font = Entry.Font, FontSize = 10, LinkAnchor = Reserved })) },
        { "a page reference", "Paragraph 1", () => With(new Paragraph("target", Helv(10)) { Anchor = "target" }, new Paragraph([TextRun.PageReference(Reserved, Helv(10))])) },
    };

    private static Document With(params object[] elements)
    {
        var doc = Page();
        foreach (var element in elements)
        {
            switch (element)
            {
                case Paragraph p: doc.Add(p); break;
                case Heading h: doc.Add(h); break;
                case ListElement l: doc.Add(l); break;
                case TableElement t: doc.Add(t); break;
                case Preformatted f: doc.Add(f); break;
            }
        }

        return doc;
    }

    [Theory]
    [MemberData(nameof(Carriers))]
    public void AReservedName_isRefusedBeforeLayout_inADocumentWithNoTable(string carrier, string site, Func<Document> build)
    {
        using var doc = build();

        var first = Assert.Throws<InvalidOperationException>(() => Save(doc));
        var second = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(first.Message, second.Message);
        Assert.True(
            first.Message.StartsWith($"The anchor \"{Reserved}\" on {site}", StringComparison.Ordinal),
            $"{carrier}: {first.Message}");
        Assert.Contains("starts with \"_vellum-\", which the library keeps for the names it generates", first.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", first.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReservedName_isRefusedInADocumentWithATableToo_andNotAsARepeatedAnchor()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });

        // The table is element 0, so the generated name of this heading is _vellum-toc-1: the same
        // name the caller chose. The caller's name is the one refused.
        doc.Add(new Heading("Chapter", Helv(16)) { Anchor = Reserved });

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith($"The anchor \"{Reserved}\" on Heading 1 starts with", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameThatOnlyLooksLikeThePrefix_isNotRefused()
    {
        using var doc = Page();
        doc.Add(new Paragraph("a", Helv(10)) { Anchor = "vellum-toc-1" });
        doc.Add(new Paragraph("b", Helv(10)) { Anchor = "_Vellum-toc-1" });
        doc.Add(new Paragraph("c", Helv(10)) { Anchor = "x_vellum-" });

        Assert.NotEmpty(Save(doc));
    }
}
