// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Tests;

/// <summary>A caller's renderer that builds its own tree and stamps no page on the leaf (#904).</summary>
public sealed class McidWithoutPageLayoutTests
{
    private sealed class Unstamped(bool stamp) : IRenderer
    {
        public LayoutResult Layout(LayoutContext ctx) => LayoutResult.Full(ctx.Area.WithHeight(20));

        public void Draw(DrawContext ctx)
        {
            var mcid = ctx.Canvas.BeginMarkedContent("P");
            ctx.Canvas.EndMarkedContent();
            var leaf = new PdfStructElem("P") { Mcid = mcid };
            if (stamp)
                ctx.StampStructElemPage(leaf);
            var sect = new PdfStructElem("Sect");
            sect.AddChild(leaf);
            ctx.RegisterStructElemTree(sect);
        }
    }

    [Fact]
    public void ALeafThatWasNotStampedIsRefused()
    {
        using var doc = new Document { Tagged = true, Language = "en" };
        doc.Add(new Unstamped(stamp: false));
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.StartsWith("The P structure element with Mcid 0 has no Page.", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    [Fact]
    public void AStampedLeafIsSaved()
    {
        using var doc = new Document { Tagged = true, Language = "en" };
        doc.Add(new Unstamped(stamp: true));
        using var ms = new MemoryStream();

        doc.Save(ms);

        Assert.NotEqual(0, ms.Length);
    }
}
