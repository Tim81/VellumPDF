// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The items of a list below its second level are a layer the document adds after the decisions it
/// made before they existed: the continuation bound, which lists are laid out as their twin, which
/// entries fit a page. Nothing in that layer changes what those decisions read, so a list whose
/// first two levels equal another's is decided the same way, and a layer that would take the list
/// to the continuation limit is left out and reported.
/// </summary>
public sealed class ListDeepLayerTests
{
    private const int Limit = 60;

    private static readonly DateTimeOffset Stamp = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static TextStyle H(double size) => new() { FontRef = new FontReference(Standard14.Helvetica), FontSize = size };

    private static (string Sha, IReadOnlyList<LayoutDiagnostic> Diagnostics) Save(
        Action<DocumentRenderer> add, double pageHeight = 80, int limit = Limit)
    {
        var pdf = new PdfDocument { Timestamp = Stamp, DocumentId = new byte[16] };
        var renderer = new DocumentRenderer(pdf, new PdfRectangle(0, 0, 200, pageHeight), new EdgeInsets(10))
        {
            ContinuationLimit = limit,
        };
        add(renderer);
        using var ms = new MemoryStream();
        renderer.Render(ms);
        return (Convert.ToHexString(SHA256.HashData(ms.ToArray()))[..16], renderer.Diagnostics);
    }

    // A parent with one child, which holds `below` children of its own.
    private static ListElement Tree(int below)
    {
        var child = new ListItem("child", H(10));
        for (var i = 0; i < below; i++) child.AddChild(new ListItem("deep " + i, H(10)));
        return new ListElement(ListStyle.OrderedDecimal, [new ListItem("parent", H(10)).AddChild(child)]) { Indent = 10 };
    }

    [Fact]
    public void ADeepLayerThatFitsTheLimit_isDrawn()
    {
        var (without, _) = Save(r => r.Add(new ListRenderer(Tree(0))));
        var (with, diagnostics) = Save(r => r.Add(new ListRenderer(Tree(30))));

        Assert.NotEqual(without, with);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void ADeepLayerThatWouldTakeTheListToTheLimit_isLeftOut_andTheFirstTwoLevelsKeepTheirBytes()
    {
        // 400 lines of 12 points on pages of 60 points are about 80 continuations, past the limit
        // of 60, though the bound of the first two levels is 2 + 6 + 5.
        var (without, _) = Save(r => r.Add(new ListRenderer(Tree(0))));
        var (with, diagnostics) = Save(r => r.Add(new ListRenderer(Tree(400))));

        Assert.Equal(without, with);
        var report = Assert.Single(diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListItemSkipped);
        Assert.Equal(400, report.Count);
        Assert.Contains("continuations", report.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped);
    }

    [Fact]
    public void ADeepLayerThatWouldTakeTheListToTheLimit_doesNotTurnTheListIntoItsTwin()
    {
        // The first two levels hold an entry the new layout moves to the next page. The twin leaves
        // it where it falls, so a list that was made a twin by its deep layer would write other
        // bytes than the same list without the layer.
        static ListElement Moving(int below)
        {
            var child = new ListItem([new TextRun("mover", H(40))]) { Style = H(10) };
            for (var i = 0; i < below; i++) child.AddChild(new ListItem("deep " + i, H(10)));
            return new ListElement(ListStyle.OrderedDecimal, [new ListItem("a", H(10)), new ListItem("b", H(10)).AddChild(child)]) { Indent = 10 };
        }

        static void Add(DocumentRenderer r, int below)
        {
            r.Add(new ParagraphRenderer(new Paragraph("lead", H(10)) { Margins = EdgeInsets.Zero }));
            r.Add(new ListRenderer(Moving(below)));
        }

        var (without, diagnosticsWithout) = Save(r => Add(r, 0));
        var (with, diagnostics) = Save(r => Add(r, 400));

        Assert.Equal(without, with);
        Assert.Equal(
            diagnosticsWithout.Select(d => (d.Code, d.Count)),
            diagnostics.Where(d => d.Code != LayoutDiagnosticCode.NestedListItemSkipped).Select(d => (d.Code, d.Count)));
    }

    [Fact]
    public void AnEntryBelowTheSecondLevelThatFitsNoPage_isSkippedAndReported_andTheListIsNotItsTwin()
    {
        var (without, _) = Save(r => r.Add(new ListRenderer(Tree(0))));

        var child = new ListItem("child", H(10));
        child.AddChild(new ListItem([new TextRun("tall", H(400))]) { Style = H(10) }.AddChild("under the tall one"));
        var list = new ListElement(ListStyle.OrderedDecimal, [new ListItem("parent", H(10)).AddChild(child)]) { Indent = 10 };
        var (with, diagnostics) = Save(r => r.Add(new ListRenderer(list)));

        Assert.Equal(without, with);
        var report = Assert.Single(diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListItemSkipped, report.Code);
        Assert.Equal(1, report.Count);
        Assert.Contains("fits no page", report.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryOfTheFirstTwoLevelsThatFitsNoPage_stillMakesTheListItsTwin()
    {
        var child = new ListItem([new TextRun("tall", H(400))]) { Style = H(10) };
        var list = new ListElement(ListStyle.OrderedDecimal, [new ListItem("parent", H(10)).AddChild(child)]) { Indent = 10 };

        var (_, diagnostics) = Save(r => r.Add(new ListRenderer(list)));

        Assert.Contains(diagnostics, d => d.Code == LayoutDiagnosticCode.ListEntryPartDropped);
    }
}
