// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A block of content placed against the page or the content area instead of in the flow: a title
/// page, a colophon, a stamp. It takes no space in the flow, so the elements around it keep the
/// positions they would have without it.
/// </summary>
/// <remarks>
/// <b>Where it is drawn.</b> The block is placed on the page the flow has reached when
/// <see cref="Document.Add(AnchoredBlock)"/> put it in the element order: the page the cursor stands
/// on after the space the previous element asked for, after a page break, and after a
/// <see cref="Paragraph.KeepWithNext"/> run has moved. That space is spent first, so when the gap
/// after the previous element does not fit in what is left of its page, the block is on the next
/// page, with the element that follows. A page that holds only the block is not blank, so a
/// <see cref="PageBreak"/> after it starts a new page. A block is transparent to a keep request: a
/// paragraph that asks <see cref="Paragraph.KeepWithNext"/> stays with the next element that is not a
/// block.
/// <para><b>What it covers.</b> The block is drawn when it is reached, on top of the flow content
/// already on that page. Flow content added after it, and the running header and footer, are
/// drawn later and over it. Overlap with flow text is allowed and nothing reports it; text the
/// block covers remains real content in the file. Keep the box clear of the flow, or place it where
/// the flow is not.</para>
/// <para><b>The box.</b> Each element is laid out in <see cref="Width"/>, one under the next, with
/// the <see cref="Paragraph.SpaceAfter"/> (or the matching property) of an element between it and
/// the one after; the last element's gap is not part of the box. The box is as tall as the elements
/// are, margins included. <see cref="Position"/> aligns it to an edge or corner of
/// <see cref="RelativeTo"/>, and <see cref="OffsetX"/> and <see cref="OffsetY"/> move it inward from
/// the edge it is aligned to. The box is the layout box, not the ink: margins count, and text
/// that overhangs its line does not.</para>
/// <para><b>What the save refuses.</b> The save throws <see cref="InvalidOperationException"/>
/// naming the block when any part of its box lies outside the page, when it holds no element, when
/// an <see cref="IsArtifact"/> block holds a link, an anchor or a page reference, and when an
/// element in it is taller than the page. The horizontal extent, and the top edge of a block
/// aligned to the top, are checked before any layout, so the document stays saveable once the
/// block is changed; the page frame is checked this way, and the content area when
/// <see cref="Document.MirrorMargins"/> is off. The rest, which needs the height of the laid-out
/// block or the page it landed on, is raised after the layout has started, and the document cannot
/// then be saved again. Positions for which the box lies inside the page on one page and outside it
/// on another (a content area with mirrored margins) are refused on the page where they fail.</para>
/// <para><b>What it may hold.</b> A paragraph, a line separator and an image, through the
/// <c>Add</c> overloads; no other element has one, so a heading, a list, a table or another block
/// cannot be added. A heading inside a block would escape the outline, <c>{chapter}</c> and any
/// numbering, which read the headings of the flow. A paragraph in a block sets no page break, keep
/// request or line count (<see cref="Add(Paragraph)"/> refuses it); an image sets no page break or
/// keep request.</para>
/// <para><b>Tagging.</b> By default the content is real content, in reading order at the position
/// where the block was added, whatever its position on the page: a tagged document gets the tags of
/// the elements in the block, and several elements are grouped in one <c>Div</c> structure element.
/// No <c>Placement</c> attribute is written, because the Tagged PDF values describe a float that
/// the text runs around, which this is not. With <see cref="IsArtifact"/> the block is drawn as one
/// generic artifact, with no structure element and no marked-content id, and nothing in it is
/// tagged.</para>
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
                nameof(width), width, "The width of an anchored block must be finite and above zero.");
        Width = width;
    }

    /// <summary>The width, in points, in which the elements are laid out. Fixed at creation.</summary>
    /// <remarks>
    /// A width wider than the frame it is anchored to is accepted here; the save refuses a block
    /// whose box then lies outside the page.
    /// </remarks>
    public double Width { get; }

    /// <summary>The rectangle the block is positioned against. The default is
    /// <see cref="AnchorFrame.Page"/>.</summary>
    /// <remarks>
    /// <b>A value that <see cref="AnchorFrame"/> does not name is refused.</b> This <c>init</c>
    /// accessor throws <see cref="ArgumentOutOfRangeException"/>. The content area is the one of the
    /// page the block lands on, so on a page with mirrored margins it starts at that page's outside
    /// margin.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    public AnchorFrame RelativeTo
    {
        get => _relativeTo;
        init => _relativeTo = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The frame is not a named AnchorFrame.");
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
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The position is not a named AnchorPosition.");
    }

    /// <summary>The distance, in points, from the left edge of the frame (for a left position) or
    /// from its right edge (for a right position) to the nearest edge of the block. The default is
    /// 0.</summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>, because the offset moves the block inward
    /// from its edge and the page has nothing outside. Negative zero is accepted. <b>It has no effect
    /// on a centred axis</b>: <see cref="AnchorPosition.TopCenter"/>,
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
    /// from its bottom edge (for a bottom position) to the nearest edge of the block. The default is
    /// 0.</summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>. Negative zero is accepted. <b>It has no
    /// effect on a centred axis</b>: <see cref="AnchorPosition.MiddleLeft"/>,
    /// <see cref="AnchorPosition.Center"/> and <see cref="AnchorPosition.MiddleRight"/> ignore it. A
    /// value that puts the block outside the page is accepted here and refused by the save.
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
    /// <b>An artifact block that holds a link, an anchor or a page reference is refused.</b> The
    /// save throws <see cref="InvalidOperationException"/> naming the block, before any layout, in
    /// every document and not only a tagged one, so turning tagging on does not make a saved
    /// document invalid. A link annotation over an artifact would be an untagged link over
    /// content that is not content, ISO 14289-1, 7.18.1 does not allow it, and an anchor or a
    /// page reference would name or point at a place no structure element holds. The test reads
    /// <see cref="TextStyle.LinkUri"/>, <see cref="TextStyle.LinkAnchor"/>, an anchor on a
    /// <see cref="Paragraph"/>, a <see cref="TextRun"/> or a <see cref="LayoutImage"/>, and a page
    /// reference run. In a document that is not tagged the flag changes nothing in the file.
    /// <para>Use it for decoration (a background tint, a logo that repeats the cover). Do not use it
    /// for text a reader needs: a screen reader skips an artifact, so the text is lost to them.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this accessor, before any layout, for a block that holds a
    /// link, an anchor or a page reference.
    /// </exception>
    public bool IsArtifact { get; init; }

    internal IReadOnlyList<object> Content => _content;

    /// <summary>Appends a paragraph and returns this block for chaining.</summary>
    /// <remarks>
    /// <b>A null paragraph is refused here, and so is a paragraph that sets a page break, a keep
    /// request or a line count.</b> The block has no page to break, and a paragraph taller than
    /// the page is refused by the save. What else the paragraph holds is checked by the save as it
    /// is at the top level, and so is a tab stop beyond <see cref="Width"/>. The paragraph's margins
    /// are kept: they are part of the box. The same instance added twice is drawn twice.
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
    /// Raised from the save, not from this call, for the block, in the cases
    /// <see cref="Document.Add(AnchoredBlock)"/> lists, and for the paragraph, with the exceptions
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
                $"A paragraph inside an anchored block cannot set {property}. The block is outside the flow, " +
                "so a page break, a keep request or a line count has no place in it.",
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
    /// Raised from the save, not from this call, for the block, in the cases
    /// <see cref="Document.Add(AnchoredBlock)"/> lists, and for the separator, with the exceptions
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
    /// image that sets <see cref="LayoutImage.FitToPage"/> is scaled to fit the page's height less
    /// what the elements above it in the block use.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="image"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="image"/> sets <see cref="LayoutImage.BreakBefore"/> or
    /// <see cref="LayoutImage.KeepWithNext"/>; the message names the property.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, for the block, in the cases
    /// <see cref="Document.Add(AnchoredBlock)"/> lists, and for the image, with the exceptions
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
                $"An image inside an anchored block cannot set {property}. The block is outside the flow, " +
                "so a page break or a keep request has no place in it.",
                nameof(image));
        _content.Add(image);
        return this;
    }

    private static double CheckOffset(double value, string name) =>
        double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(
                name, value, string.Create(CultureInfo.InvariantCulture, $"{name} must be finite and not negative."));
}
