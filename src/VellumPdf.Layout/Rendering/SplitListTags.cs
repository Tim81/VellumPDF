// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// What the pieces of one split list share (#285): the L and, for the item that the last page end
// cut, its LI, its LBody and the holder of its paragraph's element. ListRenderer.Layout makes one
// where it splits and numbers the pieces as ParagraphRenderer does.
internal sealed class SplitListTags
{
    internal SplitTags List { get; } = new();

    // The entry the elements below belong to, or -1 before any entry was cut.
    internal int Entry { get; private set; } = -1;

    internal PdfStructElem? Item { get; private set; }

    internal PdfStructElem? Body { get; private set; }

    internal SplitTags Paragraph { get; private set; } = new();

    internal void Cut(int entry, PdfStructElem item, PdfStructElem body)
    {
        (Entry, Item, Body) = (entry, item, body);
        Paragraph = new SplitTags();
    }
}
