// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

// What the pieces of one split table share (#285): the Table, what report 303 has read of it, and
// the TR and cells of the row that the last page end cut. TableRenderer.Layout makes one where it
// splits and numbers the pieces as ParagraphRenderer does.
internal sealed class SplitTableTags
{
    internal SplitTags Table { get; } = new();

    // The rows of the one Table element, read as they are added to it.
    internal TableGridCheck Grid { get; set; } = new();

    internal CutRowElements? CutRow { get; set; }
}

// The TR of a cut row, and for each of its cells the TH or TD and the paragraph, which is null
// while no page has drawn a line of the cell.
internal sealed class CutRowElements(int row, PdfStructElem tr)
{
    internal int Row { get; } = row;

    internal PdfStructElem Tr { get; } = tr;

    internal Dictionary<int, (PdfStructElem Cell, PdfStructElem? Paragraph)> Cells { get; } = [];
}
