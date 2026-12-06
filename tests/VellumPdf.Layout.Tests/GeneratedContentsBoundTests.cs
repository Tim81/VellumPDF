// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A built-in renderer that the document's pre-layout switches do not name is taken to be near the
/// continuation limit, and then every list before it is laid out as its 2.3.3 twin, which draws
/// two levels whatever <see cref="Document.DrawNestedListLevels"/> says. The table of contents and
/// the index are named there, so a list before them keeps drawing every level (#294).
/// </summary>
public sealed class GeneratedContentsBoundTests
{
    private static Document ListBefore(params object[] elements)
    {
        var doc = Page();
        doc.DrawNestedListLevels = true;
        var deepest = new ListItem("DEEPEST item", Helv(10));
        var list = new ListElement(ListStyle.Unordered, [new ListItem("top", Helv(10)).AddChild(new ListItem("mid", Helv(10)).AddChild(deepest))])
        {
            DefaultStyle = Helv(10),
        };
        doc.Add(list);
        doc.Add(new Heading("Chapter", Helv(16)) { Anchor = "chapter" });
        foreach (var element in elements)
        {
            if (element is TableOfContents toc) doc.Add(toc);
            else if (element is IndexElement index) doc.Add(index);
        }

        return doc;
    }

    private static void AssertListDrawsEveryLevel(Document doc)
    {
        var pdf = Save(doc);

        Assert.Contains("DEEPEST item", PageTexts(pdf)[0], StringComparison.Ordinal);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn);
    }

    [Fact]
    public void AListBeforeATable_stillDrawsEveryLevel()
    {
        using var doc = ListBefore(new TableOfContents { EntryStyle = Entry });

        AssertListDrawsEveryLevel(doc);
    }

    [Fact]
    public void AListBeforeAnIndex_stillDrawsEveryLevel()
    {
        using var doc = ListBefore(new IndexElement { EntryStyle = Entry }.Add("chapter", "chapter"));

        AssertListDrawsEveryLevel(doc);
    }

    [Fact]
    public void AListBeforeBoth_stillDrawsEveryLevel()
    {
        using var doc = ListBefore(
            new TableOfContents { EntryStyle = Entry },
            new IndexElement { EntryStyle = Entry }.Add("chapter", "chapter"));

        AssertListDrawsEveryLevel(doc);
    }

    [Fact]
    public void TheBound_isTwoPlusTheLines_notTheLimit()
    {
        var toc = new Rendering.TableOfContentsRenderer(new TableOfContents { EntryStyle = Entry });
        var index = new Rendering.IndexRenderer(new IndexElement { EntryStyle = Entry }.Add("a", "x").Add("b", "x").Add("c", "x"));
        var renderers = new List<Core.IRenderer>
        {
            toc,
            new Rendering.HeadingRenderer(new Heading("One", Helv(16))),
            new Rendering.HeadingRenderer(new Heading("Two", Helv(16))),
            index,
        };
        Rendering.GeneratedContents.Prepare(renderers, new Core.LayoutBox(0, 0, 280, 380), VellumPdf.Document.PdfConformance.None);
        var document = new Rendering.DocumentRenderer(new VellumPdf.Document.PdfDocument(), new VellumPdf.Document.PdfRectangle(0, 0, 300, 400), new Core.EdgeInsets(10));

        // Two lines in the table, three in the index; each adds the retry and the piece that ends.
        Assert.Equal(2 + 2, document.ContinuationBoundOf(toc));
        Assert.Equal(2 + 3, document.ContinuationBoundOf(index));
    }
}
