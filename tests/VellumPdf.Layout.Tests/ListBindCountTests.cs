// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The calls that bind a paragraph to the long-word setting while a list of one entry a page is
/// saved (#890). A count, so that no clock is read (#400).
/// </summary>
public sealed class ListBindCountTests
{
    private sealed class Forward(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    private static TextStyle Helvetica(double size) => new() { FontRef = Standard14.Helvetica, FontSize = size };

    // A content area a little over 12 pt high holds one line of 10 pt text. The footer takes
    // its own height from the page.
    private static int BindsOfASave(string shape, int entries)
    {
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, 300, shape == "footer" ? 45 : 33),
            Margins = new EdgeInsets(10),
            DrawNestedListLevels = shape == "every",
        };
        var list = new ListElement(ListStyle.Unordered)
        {
            DefaultStyle = Helvetica(10),
            // Small enough that the caption and an entry share the first page.
            Caption = shape == "caption" ? new Caption("c", Helvetica(0.5)) { Spacing = 0 } : null,
        };
        if (shape == "every")
        {
            for (var i = 0; i < entries / 4; i++)
                list.Add(new ListItem("x").AddChild(new ListItem("y").AddChild(new ListItem("z").AddChild("w"))));
        }
        else
        {
            for (var i = 0; i < entries; i++) list.Add("x");
        }

        if (shape == "footer") doc.Footer = new RunningBand("{page}/{pages}", Helvetica(6));
        switch (shape)
        {
            case "twin":
                doc.Add(new ListRenderer(list).Unclamped());
                break;
            case "held":
                doc.Add(new Forward(new ListRenderer(list)));
                break;
            default:
                doc.Add(list);
                break;
        }

        using var ms = new MemoryStream();
        ParagraphRenderer.BindCalls = 0;
        doc.Save(ms);
        var binds = ParagraphRenderer.BindCalls;

        var pages = Regex.Matches(Encoding.Latin1.GetString(ms.ToArray()), @"/Type\s*/Page\b").Count;
        Assert.Equal(entries, pages);
        return binds;
    }

    // Each entry is bound, and bound again by its own layouts, a fixed number of times. A footer
    // that reads the page count lays the document out twice.
    [Theory]
    [InlineData("plain", 12)]
    [InlineData("footer", 16)]
    [InlineData("every", 12)]
    [InlineData("twin", 12)]
    [InlineData("held", 12)]
    [InlineData("caption", 12)]
    public void TheBindCalls_growWithTheEntries(string shape, int perEntry)
    {
        var small = BindsOfASave(shape, 500);
        var large = BindsOfASave(shape, 2000);

        var seen = $"{shape}: {small} calls for 500 entries, {large} for 2000";
        Assert.True(small <= (perEntry * 500) + 100, seen);
        Assert.True(large <= (perEntry * 2000) + 100, seen);
        Assert.True(large < 5 * small, seen);
    }
}
