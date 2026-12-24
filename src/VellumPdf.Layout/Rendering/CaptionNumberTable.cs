// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

/// <summary>Which kind of element a caption belongs to, and so which counter numbers it.</summary>
internal enum CaptionKind
{
    Figure = 0,
    Table = 1,
    List = 2,
}

/// <summary>One placement of a captioned element, as the walk over the added renderers finds it.</summary>
/// <param name="Kind">The kind of the element, which names the counter.</param>
/// <param name="Element">The element: a table, a list or an image. Two placements of one element share it.</param>
/// <param name="Caption">The element's caption.</param>
/// <param name="Site">Where the placement sits, for a message.</param>
/// <param name="Draws">Whether the renderer made for this placement draws the caption.</param>
/// <param name="InArtifactBlock">Whether the placement is an image in an artifact block, whose caption is
/// drawn as an artifact and takes no number.</param>
internal readonly record struct CaptionPlacementSite(
    CaptionKind Kind, object Element, Caption Caption, ElementSite Site, bool Draws, bool InArtifactBlock);

/// <summary>The number the walk gave one counted placement.</summary>
/// <param name="Kind">The kind of the element.</param>
/// <param name="Site">Where the placement sits.</param>
/// <param name="Count">The count without label, suffix or text separator, led by the chapter part when
/// the counter has one: <c>3</c>, or <c>2.3</c>.</param>
/// <param name="Prefix">What is drawn before the caption's own text.</param>
/// <param name="Caption">The caption that was numbered.</param>
internal sealed record CaptionNumber(CaptionKind Kind, ElementSite Site, string Count, string Prefix, Caption Caption);

/// <summary>
/// The caption numbers of one save: a count for each kind, and for each counted caption the
/// paragraph that holds its number. Built for each save by the walk over the added elements, before
/// any layout, and keyed by the <see cref="Caption"/> object, so every renderer and every piece of
/// one element reaches the same number and a measuring run cannot count twice.
/// </summary>
/// <remarks>
/// Nothing is written into an element, so a second save starts from the same state. A counter is
/// settings only; the count of a kind lives here, so one counter given to two kinds still counts each
/// on its own.
/// </remarks>
internal sealed class CaptionNumberTable(CaptionNumbering options)
{
    private readonly long[] _counts = new long[3];
    private readonly Dictionary<Caption, Paragraph> _bodies = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Caption, CaptionNumber> _numbers = new(ReferenceEqualityComparer.Instance);

    internal CaptionNumbering Options { get; } = options;

    /// <summary>The numbers in document order, one for each counted placement.</summary>
    internal List<CaptionNumber> Entries { get; } = [];

    internal CaptionCounter? CounterOf(CaptionKind kind) => kind switch
    {
        CaptionKind.Figure => Options.Figures,
        CaptionKind.Table => Options.Tables,
        _ => Options.Lists,
    };

    /// <summary>
    /// Whether a placement takes a number: its element has a caption (every placement
    /// <see cref="CaptionsOf"/> yields has one), the caption is <see cref="Caption.Numbered"/>, the
    /// counter of its kind is set, it draws its caption, and it is not an image in an artifact
    /// block. The one definition, read by the walk and by the second-placement scan.
    /// </summary>
    internal bool IsCounted(in CaptionPlacementSite placement) =>
        placement.Draws && !placement.InArtifactBlock && placement.Caption.Numbered && CounterOf(placement.Kind) is not null;

    /// <summary>The number given to <paramref name="caption"/>, or null when it took none.</summary>
    internal CaptionNumber? NumberOf(Caption caption) => _numbers.GetValueOrDefault(caption);

    /// <summary>The paragraph that holds the number of <paramref name="caption"/>, or null when it takes none.</summary>
    internal Paragraph? BodyOf(Caption caption) => _bodies.GetValueOrDefault(caption);

    /// <summary>
    /// Counts the placement of kind <paramref name="kind"/> and returns the count as written, without
    /// the label and the text around it.
    /// </summary>
    /// <exception cref="InvalidOperationException">A Roman count would pass 3999.</exception>
    internal string Assign(CaptionKind kind, string where, string? chapter = null)
    {
        var counter = CounterOf(kind)!;
        var at = (int)kind;
        _counts[at] = _counts[at] == 0 ? counter.Start : _counts[at] + 1;
        if (counter.Format is NumberingFormat.UpperRoman or NumberingFormat.LowerRoman
            && _counts[at] > HeadingNumberTable.MaxRoman)
            throw new InvalidOperationException(
                $"{where} would get {_counts[at].ToString(CultureInfo.InvariantCulture)} as its caption number, but a " +
                $"Roman numeral is written only up to {HeadingNumberTable.MaxRoman.ToString(CultureInfo.InvariantCulture)}. " +
                "Nothing has been laid out, so the document can be saved once the counter uses another format, or fewer " +
                "captions are numbered, or its Start is smaller.");
        var count = HeadingNumberTable.Format(_counts[at], counter.Format);
        return chapter is null ? count : chapter + counter.ChapterSeparator + count;
    }

    /// <summary>
    /// Restarts the count of every kind whose counter has a chapter level at or below the level of
    /// the heading that was just counted, so its next caption takes <see cref="CaptionCounter.Start"/>.
    /// Called by the walk right after a numbered heading is counted, never for an unnumbered one.
    /// </summary>
    internal void HeadingCounted(int level)
    {
        for (var at = 0; at < _counts.Length; at++)
            if (CounterOf((CaptionKind)at)?.ChapterLevel is { } chapterLevel && chapterLevel >= level)
                _counts[at] = 0;
    }

    /// <summary>The word before the number of <paramref name="caption"/>: its own
    /// <see cref="Caption.Label"/>, else the counter's. Empty when the number stands alone.</summary>
    internal string WordOf(Caption caption, CaptionKind kind) => caption.Label ?? CounterOf(kind)!.Label;

    /// <summary>What a counted caption draws before its own text: the word, the count, the suffix and the separator.</summary>
    internal string PrefixOf(Caption caption, CaptionKind kind, string count)
    {
        var counter = CounterOf(kind)!;
        var word = WordOf(caption, kind);
        return (word.Length > 0 ? word + counter.LabelSeparator : "") + count + counter.Suffix
            + counter.TextSeparator;
    }

    /// <summary>Records the number of a counted placement and the paragraph that draws it.</summary>
    internal void Add(CaptionNumber number, Paragraph body)
    {
        Entries.Add(number);
        _bodies[number.Caption] = body;
        _numbers[number.Caption] = number;
    }

    /// <summary>
    /// Every captioned placement <paramref name="renderer"/> holds, at position <paramref name="index"/>
    /// of the added renderers: a table, a list or an image, and the images of an anchored block, artifact
    /// or not. The one list of what the walk numbers, so a later reader of the numbers (a list of
    /// figures, say) asks the same question.
    /// </summary>
    internal static IEnumerable<(int Item, CaptionPlacementSite Placement)> CaptionsOf(IRenderer renderer, int index)
    {
        switch (renderer)
        {
            case TableRenderer { Element.Caption: { } caption } table:
                yield return (-1, new CaptionPlacementSite(
                    CaptionKind.Table, table.Element, caption,
                    new ElementSite(LayoutElementKind.Table, index, Caption: true), table.DrawsCaptionAtStart, false));
                break;
            case ListRenderer { Element.Caption: { } caption } list:
                yield return (-1, new CaptionPlacementSite(
                    CaptionKind.List, list.Element, caption,
                    new ElementSite(LayoutElementKind.List, index, Caption: true), list.DrawsCaptionAtStart, false));
                break;
            case LayoutImageRenderer { Element.Caption: { } caption } image:
                yield return (-1, new CaptionPlacementSite(
                    CaptionKind.Figure, image.Element, caption,
                    new ElementSite(LayoutElementKind.Image, index, Caption: true), true, false));
                break;
            case AnchoredBlockRenderer block:
                var inside = block.Element.Content;
                for (var item = 0; item < inside.Count; item++)
                {
                    if (inside[item] is not LayoutImage { Caption: { } held } picture) continue;
                    yield return (item, new CaptionPlacementSite(
                        CaptionKind.Figure, picture, held,
                        new ElementSite(LayoutElementKind.AnchoredBlock, index, Item: item, Caption: true),
                        true, block.Element.IsArtifact));
                }

                break;
        }
    }
}
