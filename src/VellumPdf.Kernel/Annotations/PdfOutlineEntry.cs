// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Annotations;

/// <summary>
/// A bookmark (outline item) to be written into the document's /Outlines tree.
/// Entries are flat-listed on the document; the <see cref="Level"/> property
/// controls the tree nesting (0 = top-level, 1 = child, …).
/// </summary>
public sealed class PdfOutlineEntry
{
    /// <summary>Bookmark title displayed in the reader's outline panel.</summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The title is a text string
    /// (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of, so
    /// <c>Save</c> writes U+FFFD in its place. A title without one keeps its characters.
    /// <para><b>A null title is accepted here and makes the save throw.</b> The property is
    /// <c>required</c> and not nullable, but a null-forgiving assignment compiles, and
    /// <see cref="VellumPdf.Document.PdfDocument.AddOutlineEntry(PdfOutlineEntry)"/> stores it. <b>Do
    /// not pass</b> a null title or a lone surrogate. The surrogate is substituted today, and
    /// version 3.0 will refuse both.</para>
    /// <para><b>Under a PDF/A-2 claim a title over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="NullReferenceException">
    /// Raised from <c>Save</c> and the other save overloads of the
    /// <see cref="VellumPdf.Document.PdfDocument"/> the entry was added to, not from this property,
    /// when the title is <see langword="null"/>.
    /// </exception>
    public required string Title { get; init; }

    /// <summary>
    /// The target page. Resolved to a page indirect-reference during Save.
    /// Must not be null when actually writing the PDF.
    /// </summary>
    /// <remarks>
    /// <b>A page this document did not return from <c>AddPage</c> is refused when the entry is added.</b>
    /// <see cref="VellumPdf.Document.PdfDocument.AddOutlineEntry(PdfOutlineEntry)"/> throws
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>entry</c>) and adds nothing, because a
    /// destination's first element is an indirect reference to a page object of the document
    /// (ISO 32000-2, 12.3.2.2).
    /// <para><b>A null page is not refused there.</b> The call stores the entry and the save throws
    /// <see cref="ArgumentNullException"/>. <b>Do not pass</b> a null page: nothing here
    /// stops it, and the save fails.</para>
    /// </remarks>
    public required PdfPage DestPage { get; init; }

    /// <summary>X coordinate of the destination viewport origin (PDF user-space).</summary>
    /// <remarks><b>Under a PDF/A-2 claim the save refuses a magnitude above 3.403 × 10^38</b> with
    /// <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13 allows no larger real
    /// and the file would not comply. <b>Do not pass</b> one without a claim.</remarks>
    public double DestLeft { get; init; }

    /// <summary>Y coordinate of the destination viewport origin (PDF user-space).</summary>
    /// <remarks><b>Under a PDF/A-2 claim the save refuses a magnitude above 3.403 × 10^38</b> with
    /// <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13 allows no larger real
    /// and the file would not comply. <b>Do not pass</b> one without a claim.</remarks>
    public double DestTop { get; init; }

    /// <summary>
    /// Nesting level. 0 = top-level; each increment adds one level of indentation.
    /// </summary>
    /// <remarks>
    /// <b>No level is refused.</b> An entry goes under the latest earlier entry one level lower, and to
    /// the top level at level 0 or with no such entry, as long as the outline then lists every entry
    /// in the order they were added. Where that would list one out of order, every entry of the
    /// outline instead goes under the nearest earlier one with a lower level that is still open, or to
    /// the top level with none: an entry closes those at its level or deeper, and level 0 closes all. For
    /// <see cref="int.MinValue"/> "one level lower" in the first rule wraps to <see cref="int.MaxValue"/>.
    /// <para><b>Do not</b> skip a level or pass a negative one, and do not rely on where such an entry
    /// is placed.</para>
    /// </remarks>
    public int Level { get; init; }

    /// <summary>
    /// When <see langword="true"/> (the default), the outline item is shown expanded in the
    /// reader's bookmark panel and its /Count is positive (ISO 32000-2 §12.3.3).
    /// When <see langword="false"/>, the item is shown collapsed and /Count is negative
    /// (the magnitude still reflects the number of visible descendants of the open subtree).
    /// Existing callers that do not set this property retain the previous behaviour
    /// (all items open, positive counts).
    /// </summary>
    public bool IsExpanded { get; init; } = true;
}
