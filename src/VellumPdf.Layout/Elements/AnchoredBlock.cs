// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A block of content placed against the page or the content area instead of in the flow: a title
/// page, a colophon, a stamp. It takes no space in the flow.
/// </summary>
/// <remarks>
/// <b>Where it is drawn:</b> the block is placed on the page the flow has reached when
/// <see cref="Document.Add(AnchoredBlock)"/> put it in the element order: the page the cursor
/// stands on after the space the previous element asked for, after a page break, and after a
/// <see cref="Paragraph.KeepWithNext"/> run has moved. That space is spent first, so when the gap
/// after the previous element does not fit in what is left of its page, the block is on the next
/// page, with the element that follows. The block counts as placed on its page, so a page that
/// holds only blocks is not blank: a <see cref="PageBreak"/>, or a break before the next element,
/// starts a new page after it, so a block before a page break can add a page to a document that
/// would otherwise end on its first. A block is transparent to a keep request: a paragraph that
/// asks <see cref="Paragraph.KeepWithNext"/> stays with the next element that is not a block.
/// <para><b>What it covers:</b> the block is drawn when it is reached, on top of the flow content
/// already on that page. Flow content added after it, and the running header and footer, are
/// drawn later and over it. Overlap with flow text is allowed and the layout does not report it;
/// text the block covers remains real content in the file. Keep the box clear of the flow, or
/// place it where the flow is not.</para>
/// <para><b>The box:</b> each element is laid out in <see cref="Width"/>, one under the next, with
/// the <see cref="Paragraph.SpaceAfter"/> (or the matching property) of an element between it and
/// the one after; the last element's gap is not part of the box. The box is as tall as the
/// elements are, a paragraph's top margin included; the bottom edge of
/// <see cref="Paragraph.Margins"/> adds no space, as it does not in the flow.
/// <see cref="Position"/> aligns the box to an edge or corner of <see cref="RelativeTo"/>, and
/// <see cref="OffsetX"/> and <see cref="OffsetY"/> move it inward from the edge it is aligned to.
/// The box is the layout box, not the ink.</para>
/// <para><b>What the save refuses:</b> the save throws <see cref="InvalidOperationException"/>
/// naming the block. The refusals fall in two groups.
/// <i>Before any layout</i>, so the document can be saved once the block is changed:
/// a block that holds no element; an <see cref="IsArtifact"/> block that holds a link, an anchor,
/// a page reference, a heading reference or a caption reference; a tab stop beyond <see cref="Width"/> less the paragraph's own margins;
/// a left or right edge outside the page; for a top position, a top edge outside the page; and,
/// for a bottom position, a bottom edge outside it. The three edge checks read the page for
/// <see cref="AnchorFrame.Page"/> and the content area of the first page for
/// <see cref="AnchorFrame.ContentArea"/>; a content-area block in a document with
/// <see cref="Document.MirrorMargins"/> on skips them and is checked after the layout, on the
/// page it landed on. <i>After the layout has started</i>, so the document cannot then be saved
/// again and the caller creates a new <see cref="Document"/>: a box with a part outside the page
/// (its height is known only then), and an element that does not fit in the room the page has
/// left under the elements above it in the block, gaps included. A block does not split, so the
/// elements of a block have to fit the page height together.
/// <b>Whether an edge is outside the page is decided on rounded values.</b> Each edge of the box
/// is computed from the block's position and size and rounded to at most five decimals, as the
/// canvas rounds every number it writes, and is compared with the page edge rounded the same way; an
/// edge past the page is refused, and an edge that rounds to the page's own edge is inside. The
/// same rule decides every edge, before the layout and after it. It is a rule about the layout
/// box: the file holds positions and sizes for what each element draws (an image, for one, a
/// position and a size), and the rule says nothing about the sum of those tokens.</para>
/// <para><b>What it may hold:</b> a paragraph, a line separator and an image, through the
/// <c>Add</c> overloads; no other element has one, so a heading, a list, a table or another block
/// cannot be added. A heading inside a block would escape the outline, <c>{chapter}</c> and any
/// numbering, which read the headings of the flow. A paragraph in a block sets no page break, keep
/// request or line count (<see cref="Add(Paragraph)"/> refuses it); an image sets no page break or
/// keep request.</para>
/// <para><b>Tagging:</b> by default the content is real content, in reading order at the position
/// where the block was added, whatever its position on the page. A tagged document gets the tags
/// the same elements get in the flow. A block with more than one element draws them in one
/// <c>Div</c> structure element, which is in the structure tree when at least one of the elements
/// is tagged; a line separator is an artifact, so a block of separators has no <c>Div</c>, and a
/// block of one element has none. No <c>Placement</c> attribute is written. ISO 32000-2,
/// 14.8.5.4.2 gives the attribute the default <c>Block</c> for a block-level structure element,
/// which a <c>P</c> is (14.8.4.5); it states no default for a grouping element such as the
/// <c>Div</c> (14.8.4.4).
/// None of its values describes a position set by coordinates: <c>Block</c> and <c>Inline</c>
/// describe stacking and packing in the flow, <c>Before</c> has other content stacked after the
/// element, and <c>Start</c> and <c>End</c> have other content laid out as a runaround. The flow
/// does not make room for this block.
/// With <see cref="IsArtifact"/> the block is drawn as one generic artifact, with no structure
/// element and no marked-content id, and nothing in it is tagged. The caption of an image in such a
/// block is drawn as an artifact too, so <see cref="Document.CaptionNumbering"/> does not count it.
/// The captions of the images of any other block are counted in the order the elements were added,
/// at the block's place among them, not in the order of the pages.</para>
/// </remarks>
public sealed class AnchoredBlock
{
    private readonly List<object> _content = [];
    private AnchorFrame _relativeTo;
    private AnchorPosition _position;
    private double _offsetX;
    private double _offsetY;

    /// <summary>Creates an empty block of the given width, aligned to the top-left corner of the
    /// page.</summary>
    /// <remarks>
    /// <b>A width that is not finite or is not above zero is refused.</b> A block has to hold
    /// text or an image in some width, and a non-finite width has no box.
    /// </remarks>
    /// <param name="width">The width, in points, in which the elements are laid out.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> is <c>NaN</c>, infinite, zero or negative.
    /// </exception>
    public AnchoredBlock(double width)
    {
        if (!double.IsFinite(width) || !(width > 0))
            throw new ArgumentOutOfRangeException(
                nameof(width), width,
                "The width of an anchored block must be finite and above zero.");
        Width = width;
    }

    /// <summary>The width, in points, in which the elements are laid out. Fixed at
    /// creation.</summary>
    /// <remarks>
    /// A width wider than the frame it is anchored to is accepted here; the save refuses a block
    /// whose box then lies outside the page (see the class remarks for when).
    /// </remarks>
    public double Width { get; }

    /// <summary>The rectangle the block is positioned against. The default is
    /// <see cref="AnchorFrame.Page"/>.</summary>
    /// <remarks>
    /// <b>A value that <see cref="AnchorFrame"/> does not name is refused.</b> This <c>init</c>
    /// accessor throws <see cref="ArgumentOutOfRangeException"/>. The content area is the one of
    /// the page the block lands on. With <see cref="Document.MirrorMargins"/> on it starts at
    /// <see cref="EdgeInsets.Left"/>, the inside margin, on a right-hand page and at
    /// <see cref="EdgeInsets.Right"/>, the outside margin, on a left-hand page; the first page is
    /// right-hand.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    public AnchorFrame RelativeTo
    {
        get => _relativeTo;
        init => _relativeTo = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value), value, "The frame is not a named AnchorFrame.");
    }

    /// <summary>Which edge or corner of <see cref="RelativeTo"/> the block is aligned to. The
    /// default is <see cref="AnchorPosition.TopLeft"/>.</summary>
    /// <remarks>
    /// <b>A value that <see cref="AnchorPosition"/> does not name is refused.</b> This <c>init</c>
    /// accessor throws <see cref="ArgumentOutOfRangeException"/>. A centred axis is centred in the
    /// frame, the box's own width or height included, and ignores the offset on that axis.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    public AnchorPosition Position
    {
        get => _position;
        init => _position = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value), value, "The position is not a named AnchorPosition.");
    }

    /// <summary>The distance, in points, from the left edge of the frame (for a left position) or
    /// from its right edge (for a right position) to the nearest edge of the block. The default is
    /// 0.</summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>, because the offset moves the block inward
    /// from its edge and the page has nothing outside. Negative zero is accepted. <b>It has no
    /// effect on a centred axis</b>: <see cref="AnchorPosition.TopCenter"/>,
    /// <see cref="AnchorPosition.Center"/> and <see cref="AnchorPosition.BottomCenter"/> ignore it.
    /// A value that puts the block outside the page is accepted here and refused by the save.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double OffsetX
    {
        get => _offsetX;
        init => _offsetX = CheckOffset(value, nameof(OffsetX));
    }

    /// <summary>The distance, in points, from the top edge of the frame (for a top position) or
    /// from its bottom edge (for a bottom position) to the nearest edge of the block. The default
    /// is 0.</summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>. Negative zero is accepted. <b>It has no
    /// effect on a centred axis</b>: <see cref="AnchorPosition.MiddleLeft"/>,
    /// <see cref="AnchorPosition.Center"/> and <see cref="AnchorPosition.MiddleRight"/> ignore it.
    /// A value that puts the block outside the page is accepted here and refused by the save.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double OffsetY
    {
        get => _offsetY;
        init => _offsetY = CheckOffset(value, nameof(OffsetY));
    }

    /// <summary>When <see langword="true"/>, the block is drawn as a generic artifact, outside the
    /// structure tree. The default, <see langword="false"/>, makes it real content.</summary>
    /// <remarks>
    /// <b>An artifact block that holds a link, an anchor, a page reference, a heading reference or a caption reference is
    /// refused.</b>
    /// The save throws <see cref="InvalidOperationException"/> naming the block, before any layout, in
    /// every document and not only a tagged one, so turning tagging on does not make a saved
    /// document invalid. A link annotation over an artifact would be an untagged link over content
    /// the structure tree does not hold, which ISO 14289-1, 7.18.1 and 7.18.5 do not allow, and an
    /// anchor, a page reference, a heading reference or a caption reference would name or point at a place no structure element holds. The
    /// test reads <see cref="TextStyle.LinkUri"/>, <see cref="TextStyle.LinkAnchor"/>, an anchor on
    /// a <see cref="Paragraph"/>, a <see cref="TextRun"/> or a <see cref="LayoutImage"/>, and a
    /// page, heading or caption reference run, in a paragraph's runs and in the runs of an image's
    /// <see cref="LayoutImage.Caption"/>. In a document that is not tagged the flag writes no marked content.
    /// <para>Use it for decoration (a background tint, a logo that repeats the cover). Do not use
    /// it for text a reader needs: real content has to be tagged and an artifact is not in the
    /// structure tree (ISO 14289-1, 7.1), and a processor may skip content it does not consider
    /// relevant (ISO 32000-2, 14.8.2.2.1), although a conforming interactive reader makes artifacts
    /// available to assistive technology (ISO 14289-1, 8.1).</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this accessor, before any layout, for a block that holds a
    /// link, an anchor, a page reference, a heading reference or a caption reference.
    /// </exception>
    public bool IsArtifact { get; init; }

    internal IReadOnlyList<object> Content => _content;

    /// <summary>Appends a paragraph and returns this block for chaining.</summary>
    /// <remarks>
    /// <b>A null paragraph is refused here, and so is a paragraph that sets a page break, a keep
    /// request or a line count.</b> The block has no page to break, and a paragraph that does not
    /// fit the page is refused by the save. What else the paragraph holds is checked by the save as
    /// it is at the top level, and so is a tab stop beyond <see cref="Width"/> less the paragraph's
    /// own margins. The paragraph's margins are kept, and the class remarks say what they add to
    /// the box. The same instance added twice is drawn twice.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="paragraph"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="paragraph"/> sets <see cref="Paragraph.BreakBefore"/>,
    /// <see cref="Paragraph.KeepWithNext"/> or <see cref="Paragraph.KeepTogether"/>, or has a
    /// <see cref="Paragraph.MinLinesBeforeBreak"/> or <see cref="Paragraph.MinLinesAfterBreak"/>
    /// other than 1; the message names the property.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, for the block, in the cases the class remarks
    /// list, and for the paragraph, with the exceptions
    /// <see cref="Document.Add(Paragraph)"/> documents for a paragraph, whatever their type.
    /// </exception>
    public AnchoredBlock Add(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var property = paragraph.BreakBefore != PageBreakMode.None ? nameof(Paragraph.BreakBefore)
            : paragraph.KeepWithNext ? nameof(Paragraph.KeepWithNext)
            : paragraph.KeepTogether ? nameof(Paragraph.KeepTogether)
            : paragraph.MinLinesBeforeBreak != 1 ? nameof(Paragraph.MinLinesBeforeBreak)
            : paragraph.MinLinesAfterBreak != 1 ? nameof(Paragraph.MinLinesAfterBreak)
            : null;
        if (property is not null)
            throw new ArgumentException(
                $"A paragraph inside an anchored block cannot set {property}. The block is " +
                "outside the flow, so a page break, a keep request or a line count has no place " +
                "in it.",
                nameof(paragraph));
        _content.Add(paragraph);
        return this;
    }

    /// <summary>Appends a line separator and returns this block for chaining.</summary>
    /// <remarks>
    /// <b>A null separator is refused here.</b> The separator spans <see cref="Width"/>. What it
    /// holds is checked by the save, as it is at the top level.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="separator"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, for the block, in the cases the class remarks
    /// list, and for the separator, with the exceptions
    /// <see cref="Document.Add(LineSeparator)"/> documents.
    /// </exception>
    public AnchoredBlock Add(LineSeparator separator)
    {
        ArgumentNullException.ThrowIfNull(separator);
        _content.Add(separator);
        return this;
    }

    /// <summary>Appends an image and returns this block for chaining.</summary>
    /// <remarks>
    /// <b>A null image is refused here, and so is an image that sets a page break or a keep
    /// request.</b> What else the image holds is checked by the save, as it is at the top level. An
    /// image that sets <see cref="LayoutImage.FitToPage"/> is scaled down to fit the page's height
    /// less what the elements above it in the block take, less its <see cref="LayoutImage.Caption"/>,
    /// as <see cref="LayoutImage.FitToPage"/> gives, and is never enlarged, whatever the block's
    /// offset.
    /// <para><b>Do not pass a <see cref="LayoutImage.FitToPage"/> image taller than the room the
    /// block leaves it.</b> The block lays its elements out from top to bottom in the room under
    /// its top (a top position) or above its bottom edge (a bottom position), and an element that
    /// does not fit is refused after the layout has started. A page-fitted image is scaled to the
    /// page's height less what the elements above it in the block take, as
    /// <see cref="LayoutImage.FitToPage"/> gives, whatever the block's position, so in a block that
    /// does not start at the top of the page it can be taller than the room under its top. At a middle position the block is
    /// centred on the frame's centre, so the room is twice the smaller distance from that centre to
    /// a page edge: on a 400 pt page with margins of 80 and 20, anchored to the content area, 340 pt.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="image"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="image"/> sets <see cref="LayoutImage.BreakBefore"/> or
    /// <see cref="LayoutImage.KeepWithNext"/>; the message names the property. Also when it sets
    /// <see cref="LayoutImage.Decorative"/> together with <see cref="LayoutImage.AltText"/>,
    /// <see cref="LayoutImage.Caption"/> or <see cref="LayoutImage.Anchor"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, for the block, in the cases the class remarks
    /// list, and for the image, with the exceptions
    /// <see cref="Document.Add(LayoutImage)"/> documents.
    /// </exception>
    public AnchoredBlock Add(LayoutImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var property = image.BreakBefore != PageBreakMode.None ? nameof(LayoutImage.BreakBefore)
            : image.KeepWithNext ? nameof(LayoutImage.KeepWithNext)
            : null;
        if (property is not null)
            throw new ArgumentException(
                $"An image inside an anchored block cannot set {property}. The block is outside " +
                "the flow, so a page break or a keep request has no place in it.",
                nameof(image));
        image.RefuseDecorativeConflict(nameof(image));
        _content.Add(image);
        return this;
    }

    private static double CheckOffset(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(
                name, value,
                string.Create(
                    CultureInfo.InvariantCulture, $"{name} must be finite and not negative."));
}
