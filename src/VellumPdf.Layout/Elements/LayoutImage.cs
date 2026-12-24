// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Images;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>An image element that can be placed in document flow.</summary>
/// <remarks>
/// <see cref="Width"/> and <see cref="Height"/> carry the size refusals. A null
/// <see cref="Image"/> makes the save throw. <see cref="HorizontalAlignment.Justify"/> is drawn
/// as <see cref="HorizontalAlignment.Left"/>. An image that is too tall for a page makes the save
/// throw unless <see cref="FitToPage"/> scales it down.
/// </remarks>
public sealed class LayoutImage
{
    /// <summary>The image to draw.</summary>
    /// <remarks>
    /// Never null; the constructor refuses a null. An image whose own pixel width or height
    /// is not a positive number makes the save throw. A JPEG that declares a zero dimension loads
    /// as such an image.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the image's own pixel width or height is not a positive number; a
    /// JPEG that declares a zero dimension loads as such an image. <c>ParamName</c> is <c>_img</c>.
    /// It is raised before <see cref="Width"/> and <see cref="Height"/> are checked.
    /// </exception>
    public PdfImageXObject Image { get; }

    /// <summary>
    /// Display width in points; when null the image fits the available width. Must be finite or
    /// positive infinity, and at least 5e-6 points in magnitude. The height derived from the width
    /// must clear the same floor, so a width above it is still refused when the source is wide
    /// enough that its proportional height falls below it.
    /// </summary>
    /// <remarks>
    /// A value wider than the available width is clamped to it, so this is an upper bound rather
    /// than a guaranteed display size. Positive infinity is therefore accepted, and fills the
    /// content box.
    /// <para>Zero and non-finite values other than positive infinity are <b>refused</b>.
    /// <see cref="Document.Save(System.IO.Stream)"/> throws <see cref="InvalidOperationException"/>
    /// naming the width. A zero width writes a transformation matrix that cannot be inverted, which
    /// ISO 32000-2 leaves undefined for a painted image, and it also collapses the height, which is
    /// derived from the width. A width of NaN writes a token that is not a PDF number.</para>
    /// <para>Do <b>not</b> pass a negative width. It is not refused today. With
    /// <see cref="Height"/> left null the derived height takes the sign too, so the image is
    /// rotated by 180 degrees rather than mirrored; with an explicit height it is mirrored
    /// horizontally. Either way it is a side effect of the transformation matrix rather than a
    /// supported way to flip an image, and a later major version will reject it.</para>
    /// <para>The check is on the token written, not on the value held. <c>PdfCanvas</c>
    /// formats coordinates to five decimals, so any magnitude below 5e-6 is written as <c>0</c>
    /// and the matrix is singular whatever you passed. At the boundary, 5e-6 writes
    /// <c>0.00001</c> and 4.9e-6 writes <c>0</c>.</para>
    /// <para>The width is validated before the height, so a width under the boundary is always
    /// what the message names, whatever the source image's aspect ratio. Above the boundary it is
    /// the other way round: a width that is legal but small collapses the derived height of a
    /// non-square image, and then the height is named. A width of 5e-6 on a 100 by 1 source
    /// reports a height of 0.0000001.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> rather than from this property,
    /// for zero, for a magnitude under 5e-6, and for NaN or negative infinity. It is also raised
    /// when the height derived from a width that clears the floor falls under it, and the message
    /// then names the height rather than the width. Positive infinity is not refused as a
    /// non-finite width: it is clamped to the content box's width. The height derived from that
    /// clamped width can still exceed the box's height, and that overflow throws this same type
    /// through the generic too-tall exception. Whether the derived height does exceed the box's is
    /// decided by proportion rather than by absolute size, so a source proportionally taller than
    /// the box is refused however narrow it is, unless <see cref="FitToPage"/> scales it down. For
    /// an image the document lays out, the message without a <see cref="Caption"/> then names the
    /// derived height and the content height. With a caption, do not rely on which message the
    /// refusal gives; the remarks of <see cref="Caption"/> say why.
    /// </exception>
    public double? Width { get; init; }  // null = fit to available width

    /// <summary>
    /// Display height in points; when null the aspect ratio is maintained. Must be finite and at
    /// least 5e-6 points in magnitude.
    /// </summary>
    /// <remarks>
    /// Setting this is a request for a non-proportional box: unlike a null height, it is not
    /// rescaled when the width is clamped to the content box. An image taller than the remaining
    /// space moves to the next page. One taller than a page makes the save throw
    /// <see cref="InvalidOperationException"/>, unless <see cref="FitToPage"/> scales it down. For
    /// an image the document lays out, the message without a <see cref="Caption"/> names this height
    /// and the content height. With a caption, do not rely on which message the refusal gives; the
    /// remarks of <see cref="Caption"/> say why.
    /// <para>Zero and non-finite values are <b>refused</b>, for the same reason as
    /// <see cref="Width"/>: the emitted transformation matrix is either singular or not made of PDF
    /// numbers. Do <b>not</b> pass a negative height; it is not refused today and flips the image
    /// vertically as a side effect.</para>
    /// <para>Any magnitude below 5e-6 is refused too. The canvas writes it as the token
    /// <c>0</c>, as described on <see cref="Width"/>.</para>
    /// <para><b>Attention</b>: setting both this and <see cref="Width"/> overrides the aspect ratio. The
    /// image is not fitted inside the pair, so it is distorted whenever the two disagree with its
    /// own proportions. If you want it fitted, set one and leave the other null.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> rather than from this
    /// property, for zero, for a magnitude under 5e-6, and for any non-finite value.
    /// </exception>
    public double? Height { get; init; }  // null = maintain aspect ratio

    /// <summary>
    /// Whether an image taller than the room it is offered, less its <see cref="Margins"/> and its
    /// <see cref="Caption"/>, is scaled down to fit that room, keeping its width-to-height ratio. The default,
    /// <see langword="false"/>, leaves the size as
    /// <see cref="Width"/> and <see cref="Height"/> give it.
    /// </summary>
    /// <remarks>
    /// <b>A fitted extent too small to paint is refused.</b>
    /// <see cref="Document.Save(System.IO.Stream)"/> throws <see cref="InvalidOperationException"/>
    /// when the scale takes the width or the height under 5e-6 points, because the canvas writes
    /// it as <c>0</c> and the transformation matrix has no inverse. A 1 by 2147483647 pixel image
    /// fitted to a 400 point height is about 1.9e-7 points wide. The exception comes from the
    /// save, not from this <c>init</c> accessor, which has nothing to refuse.
    /// <para>The image is sized first as it is without this member, from <see cref="Width"/>,
    /// <see cref="Height"/>, the source's proportions and the clamp to the content width. When
    /// that height is more than the height the image is fitted to, both extents
    /// are multiplied by the one factor that makes the height equal it. This applies to whatever
    /// the other members produced, so an explicit <see cref="Height"/> is scaled too, along with
    /// the width it was stretched to. The image is never enlarged: one that already fits keeps
    /// its size, and the output is the same as with the default.</para>
    /// <para>At the top level the content height is that of a fresh page, not what is left on the current one. An
    /// image that fits a page but not the space below the previous element moves to the next page
    /// at the size it has there, as it does without this member. Only the height of that page's
    /// content area is read, so mirrored margins do not change the size. A running header or
    /// footer shortens it, as it shortens any element's area. When a renderer is laid out
    /// through a <see cref="LayoutContext"/> built by calling its public constructor, no fresh
    /// page is known, and the image is fitted to the area that context offers.</para>
    /// <para>The fresh page travels with the context the document passes, and the context's
    /// <c>WithArea</c> method keeps it. A renderer of yours that wraps a
    /// <see cref="Rendering.LayoutImageRenderer"/> and lays it out in a smaller area through
    /// that method therefore still gets the image fitted to the page, not to the smaller area.
    /// An image that fits the page and not that area is then refused as too tall, and that
    /// message has no closing reason. Pass the context you were given to the image's renderer
    /// unchanged to get the document's behaviour.</para>
    /// <para>When no positive height is left once the margins are taken off, the image is not
    /// scaled and the save throws the too-tall exception, as it does without this member.</para>
    /// <para>The height an image is fitted to is the room it is offered, less <see cref="Margins"/>,
    /// less the height of its <see cref="Caption"/> and its <see cref="Caption.Spacing"/>, so the
    /// image and its caption share that room. At the top level the room is the content height of a
    /// fresh page. In an <see cref="AnchoredBlock"/> the block gives the image no fresh page, so the
    /// room is the height of the whole page less what the elements above the image in the block and
    /// their gaps take. In a block, a scaled image fills the room; an element after it is refused
    /// when it does not fit in what is left, so do not put one there.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the fitted width or height is under 5e-6 points, or when no
    /// positive height is left for the scale, as described above. For a fitted extent the
    /// message names that extent; with no positive height left, it is the too-tall message,
    /// which, for an image the document lays out, names the image's height and the content
    /// height. With a <see cref="Caption"/> that leaves no height for the image, the save is
    /// refused the same way. Do not rely on which message that refusal gives; the remarks of
    /// <see cref="Caption"/> say why. A size refused before the scale,
    /// such as a <see cref="Width"/> of zero, is refused with the message it has without this
    /// member.
    /// </exception>
    public bool FitToPage { get; init; }

    /// <summary>Horizontal alignment of the image within the available width.</summary>
    /// <remarks>
    /// <see cref="HorizontalAlignment.Justify"/> is neither refused nor honoured. It falls through
    /// to left alignment. An image is one box; there is nothing to justify against.
    /// </remarks>
    public HorizontalAlignment Alignment { get; init; } = HorizontalAlignment.Left;

    /// <summary>Margins around the image.</summary>
    /// <remarks>
    /// With <see cref="FitToPage"/> set, the top and bottom edges are part of the room the image
    /// is fitted in, as <see cref="FitToPage"/> gives, so an image that is scaled down fills that
    /// room with its margins and its caption. A non-finite edge is not checked before the layout; see <see cref="Document"/>. The
    /// save throws <see cref="ArgumentException"/> from <see cref="VellumPdf.Canvas.PdfCanvas"/>
    /// only where it would write the value.
    /// <b>Do not
    /// pass</b> a
    /// non-finite edge: 3.0 refuses it.
    /// <para><b>Attention</b>: no other edge is checked. The top and bottom edges add to the space the
    /// image takes on the page. The left and right edges work differently by <see cref="Width"/>: with
    /// it set, the image keeps that width, up to the content width, and its position is clamped back
    /// inside the content box; with it null, the image is sized to the width the edges leave. A
    /// negative edge, or edges wider than the area, can make the save throw an exception about
    /// something else, or move, mirror or rotate the image. A negative top or bottom edge can also
    /// move the elements placed after this one.</para>
    /// <para>Do not pass a negative edge. 3.0 will refuse it.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the box the edges leave is too small for the element, in
    /// which case the message says the element is too tall to fit on a page. For an image the
    /// document lays out, its last sentence names the image's height and the content height left
    /// inside these margins, not the margins themselves. With a <see cref="Caption"/> the save is
    /// refused the same way, and the message it gives is not promised; the remarks of
    /// <see cref="Caption"/> say why. With <see cref="Width"/> null, the width
    /// the edges leave is refused when it is under 5e-6 in magnitude, or not finite, and so is a
    /// height derived from it that is under 5e-6 or not finite. The message then names that width
    /// or height instead.
    /// </exception>
    /// <inheritdoc cref="Paragraph.Margins" path="/exception[@cref='T:System.ArgumentException']"/>
    public EdgeInsets Margins { get; init; } = EdgeInsets.Zero;

    /// <summary>Whether the image starts a new page, or the next right-hand page.</summary>
    /// <remarks>
    /// <b>An undefined value is refused.</b> A number <see cref="PageBreakMode"/> does not name
    /// makes this <c>init</c> accessor throw <see cref="ArgumentOutOfRangeException"/>. The
    /// default, <see cref="PageBreakMode.None"/>, starts the element where the previous one ended.
    /// <para>It is honoured when the image is added with <see cref="Document.Add(LayoutImage)"/>,
    /// or when its <see cref="Rendering.LayoutImageRenderer"/> is added with
    /// <see cref="Document.Add(IRenderer)"/> or
    /// <see cref="Rendering.DocumentRenderer.Add(IRenderer)"/>. An image does not split. See
    /// <see cref="PageBreakMode"/> for what else is ignored and how parity is counted, and
    /// <see cref="PageBreak"/> for how breaks combine.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is not one of
    /// <see cref="PageBreakMode.None"/>, <see cref="PageBreakMode.Page"/> and
    /// <see cref="PageBreakMode.Recto"/>.
    /// </exception>
    public PageBreakMode BreakBefore
    {
        get => _breakBefore;
        init => _breakBefore = PageBreakModes.Validate(value);
    }

    private PageBreakMode _breakBefore;

    /// <summary>
    /// Whether the image stays on the page the next element starts on. The default,
    /// <see langword="false"/>, places the image without looking at what follows.
    /// </summary>
    /// <remarks>
    /// <b>Nothing is refused, and a request the pages cannot hold is dropped and reported, not
    /// thrown.</b> The group, the order in which requests are dropped, the diagnostic and the extra
    /// layout are those of <see cref="Paragraph.KeepWithNext"/>.
    /// <para>The flag is read from an image added with <see cref="Document.Add(LayoutImage)"/>,
    /// and from a <see cref="Rendering.LayoutImageRenderer"/> added with
    /// <see cref="Document.Add(IRenderer)"/> or
    /// <see cref="Rendering.DocumentRenderer.Add(IRenderer)"/>. An image does not split, so it has
    /// no keep-together flag. Set on an image, this keeps the image and the paragraph after it,
    /// such as its caption, on one page.</para>
    /// </remarks>
    public bool KeepWithNext { get; init; }

    /// <summary>
    /// A name that a link or an outside reference can jump to: the save adds a named destination at
    /// the top edge of this image, inside its margins. <see langword="null"/>, the default, adds none.
    /// </summary>
    /// <remarks>
    /// The rule, the refusals and the position are those of <see cref="Paragraph.Anchor"/>.
    /// <para>A <see cref="TextStyle.LinkAnchor"/> or a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/> names an anchor; the refusals and
    /// their limits are on <see cref="TextStyle.LinkAnchor"/>. A reference prints the page this
    /// element starts on.</para>
    /// <para><b>Refused together with <see cref="Decorative"/></b>, when the image is added; see
    /// that member.</para>
    /// </remarks>
    /// <inheritdoc cref="Paragraph.Anchor" path="/exception"/>
    public string? Anchor
    {
        get => _anchor;
        init => _anchor = AnchorNames.Validate(value);
    }

    private string? _anchor;

    /// <summary>
    /// A caption drawn below the image, or <see langword="null"/>, the default, for none.
    /// </summary>
    /// <remarks>
    /// <b>A caption whose text is empty or only white space is refused.</b> This <c>init</c>
    /// accessor throws <see cref="ArgumentException"/>, <c>ParamName</c> <c>Caption</c>, when no
    /// run of the caption holds a character for which <see cref="char.IsWhiteSpace(char)"/> is
    /// false and no run is a page, heading or caption reference, because the caption would draw nothing and be tagged
    /// as an empty <c>Caption</c> element. A page, heading or caption reference holds text the save fills in, so a
    /// caption that holds one is accepted.
    /// <para><b>Do not pass</b> a caption made only of characters that are not white space and
    /// show nothing, such as U+200B ZERO WIDTH SPACE. It is accepted today and tagged as a
    /// <c>Caption</c> element, and a later major version may refuse it.</para>
    /// <para>The caption is laid out at the content width, inside the image's margins, and its gap
    /// is <see cref="Caption.Spacing"/>. In the document's flow the image and the caption move to
    /// the next page together when they do not fit what is left of this one; for an image in an
    /// <see cref="AnchoredBlock"/> see <see cref="AnchoredBlock.Add(LayoutImage)"/>. With <see cref="FitToPage"/> the image is
    /// scaled so that it and the caption share the room it is fitted to; <see cref="FitToPage"/>
    /// gives that height. The size the caption takes is measured at the content width of the area
    /// the image is offered, so it does not depend on the fitted width.</para>
    /// <para>In a tagged document, for an image the document draws in the flow or in a block, the
    /// image and its caption are written in a <c>Div</c> whose children are the <c>Figure</c> and
    /// then a <c>Caption</c> that holds a <c>P</c> (ISO 32000-2, Table 372 makes a Caption the first or
    /// last child of its parent; ISO/TS 32005, Table 5 lists both as children of Div). The
    /// <c>Div</c> has no <c>Alt</c>, <c>BBox</c> or <c>Lang</c> entry. <see cref="AltText"/> stays
    /// on the <c>Figure</c>, because the alternate description replaces its whole element
    /// (ISO 32000-2, 14.9.3), and the caption does not change it. Inside an artifact block the
    /// image and its caption are untagged.</para>
    /// <para><b>In the document's flow, the save refuses an image that the caption leaves an empty page no room for.</b>
    /// It throws <see cref="InvalidOperationException"/> as the remarks of
    /// <see cref="Elements.Caption"/> give. A fitted extent that <see cref="FitToPage"/> refuses is refused as it is without a
    /// caption.</para>
    /// <para><see cref="Anchor"/> still names the top of the image; a caption below it does not
    /// move it.</para>
    /// <para><b>A caption that <see cref="Document.CaptionNumbering"/> counts is not given to a
    /// second element.</b> The save throws <see cref="InvalidOperationException"/> before any
    /// layout, naming two sites, for one counted <see cref="Elements.Caption"/> that two elements
    /// hold or that two placements both draw, because it would carry one number in two places. Give
    /// each element its own caption, or set <see cref="Elements.Caption.Numbered"/> to false.
    /// <see cref="CaptionNumbering"/> has the rule and the table of refusals.</para>
    /// <para><b>Refused together with <see cref="Decorative"/></b>, when the image is added; see
    /// that member.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor when no run of the caption holds a character that is
    /// not white space and none is a page, heading or caption reference.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, in the cases the remarks above give. Do not rely on which message a
    /// refusal gives; the remarks of <see cref="Elements.Caption"/> say why.
    /// With <see cref="Document.CaptionNumbering"/> set, also for the refusals on
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public Caption? Caption
    {
        get => _caption;
        init => _caption = Elements.Caption.Validate(value, nameof(Caption));
    }

    private Caption? _caption;

    /// <summary>Where <see cref="Caption"/> is drawn. An image takes
    /// <see cref="CaptionPlacement.After"/> only.</summary>
    /// <remarks>
    /// <b>The placement Before is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentException"/>, <c>ParamName</c> <c>CaptionPlacement</c>, and so does a
    /// value the enumeration does not name (as <see cref="ArgumentOutOfRangeException"/>). The
    /// caption is written as the last child of a <c>Div</c> that holds the <c>Figure</c> first,
    /// and this version writes no <c>Div</c> with the caption first. The default is After.
    /// <para><b>Do not</b> rely on the refusal being permanent: a later major version can accept
    /// Before.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor for Before, and for a value the enumeration does not
    /// name.
    /// </exception>
    public CaptionPlacement CaptionPlacement
    {
        get => _captionPlacement;
        init => _captionPlacement = Elements.Caption.ValidatePlacement(
            value, CaptionPlacement.Before, true, nameof(CaptionPlacement),
            "An image takes its caption after the image only, as the last child of the Div that holds the Figure.");
    }

    private CaptionPlacement _captionPlacement = CaptionPlacement.After;

    /// <summary>
    /// Optional alternate text for the PDF /Figure structure element (tagged PDF).
    /// Used as the <c>/Alt</c> entry on the Figure struct elem when tagging is enabled.
    /// If null, a generic fallback "Figure" is used.
    /// </summary>
    /// <remarks>Null becomes <c>Figure</c> when tagged. Empty is an empty <c>/Alt</c>.
    /// <para><b>A figure with no text of its own is reported, and the file is written.</b> In a tagged
    /// document a null, empty or white-space value gives
    /// <see cref="LayoutDiagnosticCode.FigureWithoutAltText"/>, an error, under PDF/UA-1, and
    /// <see cref="LayoutDiagnosticCode.FigureWithPlaceholderAltText"/>, a warning, otherwise.
    /// <b>Do not pass</b> no text for an image that carries meaning under PDF/UA-1: version 3.0 will
    /// refuse it. For an image that carries none, set <see cref="Decorative"/>. A value that is set
    /// together with <see cref="Decorative"/> is refused; see that member.</para>
    /// <para><b>A lone UTF-16 surrogate is written as U+FFFD.</b> <c>/Alt</c> is a text
    /// string (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of. <b>Do not
    /// pass</b> one: it is substituted today, and version 3.0 will refuse it.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.
    /// It is written, and so refused, only in a tagged document.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    public string? AltText { get; init; }

    /// <summary>
    /// Whether the image carries no meaning. In tagged output it is then written as a layout
    /// artifact and gets no <c>Figure</c> (ISO 14289-1, 7.3; ISO 32000-1, 14.8.2.2). False by
    /// default.
    /// </summary>
    /// <remarks>
    /// <b>A decorative image with <see cref="AltText"/>, <see cref="Caption"/> or
    /// <see cref="Anchor"/> set is refused.</b> <see cref="Rendering.LayoutImageRenderer"/>'s
    /// constructor, and so <see cref="Document.Add(LayoutImage)"/>, and
    /// <see cref="AnchoredBlock.Add(LayoutImage)"/> throw <see cref="ArgumentException"/> naming the
    /// member; an empty <see cref="AltText"/> counts as set. An artifact is not in the structure
    /// tree, so it has no alternative text, is not the figure a caption accompanies, and is no
    /// content for an anchor to name.
    /// <para>The artifact is <c>/Artifact</c> with <c>/Type /Layout</c> and, unless a transform from
    /// <c>PdfCanvas.Concat</c> applies to the canvas, a <c>/BBox</c> of the rectangle the image is
    /// drawn in. In an untagged document, in an <see cref="AnchoredBlock.IsArtifact"/> block and in
    /// a <see cref="BandZone.Logo"/>, the file is the same as without it.</para>
    /// <para><b>Do not</b> draw a decorative image while a renderer of your own has a path open on the
    /// canvas: in a tagged document the save throws <see cref="InvalidOperationException"/>, where an
    /// image that is a Figure is written.</para>
    /// <para><b>Do not</b> draw a decorative image from a renderer of your own inside a
    /// marked-content sequence with an MCID under PDF/UA-1: an artifact is not tagged
    /// (ISO 14289-1, 7.1).</para>
    /// </remarks>
    public bool Decorative { get; init; }

    /// <summary>
    /// Refuses <see cref="Decorative"/> together with a member that needs a Figure (#583).
    /// </summary>
    internal void RefuseDecorativeConflict(string paramName)
    {
        if (!Decorative) return;

        var message =
            AltText is not null
                ? $"The image has Decorative true and AltText \"{Cut(AltText)}\". A decorative image is written " +
                  "as an artifact (ISO 32000-1, 14.8.2.2), which is not in the structure tree and has no " +
                  "alternative text, so the text would be lost. Remove AltText, or set Decorative to false."
            : Caption is not null
                ? "The image has Decorative true and a Caption. A caption accompanies a figure (ISO 14289-1:2014, " +
                  "7.3), and a decorative image is written as an artifact, not as a figure. Remove Caption, or set " +
                  "Decorative to false."
            : Anchor is not null
                ? $"The image has Decorative true and Anchor \"{Cut(Anchor)}\". An anchor names a place in the " +
                  "document's content, and a decorative image is written as an artifact, which is not part of " +
                  "that content (ISO 32000-1, 14.8.2.2). Remove Anchor, or set Decorative to false."
            : null;
        if (message is not null)
            throw new ArgumentException(message, paramName);
    }

    // The first 40 UTF-16 units, without a lone high surrogate at the cut.
    private static string Cut(string text) =>
        text.Length <= 40 ? text : text[..(char.IsHighSurrogate(text[39]) ? 39 : 40)] + "...";

    /// <summary>Creates a flow image element for the given image.</summary>
    /// <remarks>
    /// A null <paramref name="image"/> is refused here.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="image"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the image's own pixel width or height is not a positive number;
    /// a JPEG that declares a zero dimension loads as such an image. <c>ParamName</c> is
    /// <c>_img</c>. It is raised before <see cref="Width"/> and <see cref="Height"/> are checked.
    /// </exception>
    public LayoutImage(PdfImageXObject image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Image = image;
    }

    /// <summary>
    /// Loads an image from its bytes, reading the format from the first bytes, and creates the
    /// element for it, so the settings can follow in an object initializer.
    /// </summary>
    /// <param name="data">The whole file; see <see cref="FromBytes(byte[])"/> for the formats.</param>
    /// <remarks>
    /// <b>Empty data, and data that begins with no known signature, is refused</b>:
    /// <see cref="ArgumentException"/> for an empty array and <see cref="InvalidDataException"/>
    /// for an unknown signature, because a format that cannot be read from the data cannot be
    /// loaded. This loads as <see cref="FromBytes(byte[])"/> does, which calls it, so every other
    /// refusal, with its exception type and message, and the image are that method's. For a JPEG the
    /// image keeps a reference to <paramref name="data"/>, so <b>do not change the array</b> before
    /// the document is saved. The array has no bound here; see <see cref="FromBytes(byte[])"/>.
    /// <para>The settings are <c>init</c>-only, so they are set in an object initializer:
    /// <c>new LayoutImage(bytes) { AltText = "...", FitToPage = true }</c>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is empty.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromBytes(byte[])"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(byte[] data) : this(LoadBytes(data, (ImageLoadOptions?)null, null))
    {
    }

    /// <summary>
    /// Loads an image from its bytes as <see cref="LayoutImage(byte[])"/> does, with the choices of
    /// <see cref="ImageLoadOptions"/>.
    /// </summary>
    /// <param name="data">The whole file; see <see cref="FromBytes(byte[])"/>.</param>
    /// <param name="options">The options passed to the loader that reads the data.</param>
    /// <remarks>
    /// <b>Options for a loader that takes none are refused:</b> JPEG, BMP and GIF data with options
    /// that differ from <see cref="ImageLoadOptions.Default"/> throws <see cref="ArgumentException"/>
    /// with <c>ParamName</c> <c>options</c>, and an undefined enumeration member throws
    /// <see cref="ArgumentOutOfRangeException"/>. This is
    /// <see cref="FromBytes(byte[], ImageLoadOptions)"/>, which calls it. <b>Do not pass</b> options
    /// meant for one format when the data may be another.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="data"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="data"/> is empty, or the data is JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromBytes(byte[])"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(byte[] data, ImageLoadOptions options) : this(LoadBytes(data, options))
    {
    }

    /// <summary>
    /// Loads an image from its bytes as <see cref="LayoutImage(byte[])"/> does, with the choice a GIF
    /// offers in <see cref="GifLoadOptions"/>.
    /// </summary>
    /// <param name="data">The whole file; see <see cref="FromBytes(byte[])"/>.</param>
    /// <param name="options">The options passed to the GIF loader when the data is a GIF.</param>
    /// <remarks>
    /// <b>Options for a format that is not GIF are refused</b> unless they equal
    /// <see cref="GifLoadOptions.Default"/>: the call throws <see cref="ArgumentException"/> with
    /// <c>ParamName</c> <c>options</c>. This is <see cref="FromBytes(byte[], GifLoadOptions)"/>,
    /// which calls it. <b>Do not pass</b> options that differ from the default unless the data is
    /// a GIF.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="data"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="data"/> is empty, or the data is not a GIF and <paramref name="options"/>
    /// differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromBytes(byte[])"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(byte[] data, GifLoadOptions options) : this(LoadBytes(data, options))
    {
    }

    /// <summary>
    /// Reads a file once and loads the image in it as <see cref="LayoutImage(byte[])"/> does, so
    /// the settings can follow in an object initializer.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <remarks>
    /// <b>A file of more than 268,435,456 bytes (256 MiB), or an empty one, is refused</b>, as
    /// <see cref="FromFile(string)"/> refuses it; that method calls this constructor, and the
    /// bound, the read and the exceptions are described there.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty or contains a null character, or the file holds no bytes.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromFile(string)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(string path) : this(LoadFile(path, (ImageLoadOptions?)null, null))
    {
    }

    /// <summary>
    /// Reads a file once and loads the image in it as <see cref="LayoutImage(byte[], ImageLoadOptions)"/>
    /// does.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <param name="options">The options passed to the loader that reads the file.</param>
    /// <remarks>
    /// <b>Options for a loader that takes none are refused</b> as for
    /// <see cref="LayoutImage(byte[], ImageLoadOptions)"/>, after the file is read. This is
    /// <see cref="FromFile(string, ImageLoadOptions)"/>, which calls it. <b>Do not pass</b> options
    /// meant for one format when the file may be another.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="path"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="LayoutImage(string)"/>, or the file is JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromFile(string)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(string path, ImageLoadOptions options) : this(LoadFile(path, options))
    {
    }

    /// <summary>
    /// Reads a file once and loads the image in it as <see cref="LayoutImage(byte[], GifLoadOptions)"/>
    /// does.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <param name="options">The options passed to the GIF loader when the file is a GIF.</param>
    /// <remarks>
    /// <b>Options for a format that is not GIF are refused</b> as for
    /// <see cref="LayoutImage(byte[], GifLoadOptions)"/>. This is
    /// <see cref="FromFile(string, GifLoadOptions)"/>, which calls it. <b>Do not pass</b> options
    /// that differ from the default unless the file is a GIF.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="path"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="LayoutImage(string)"/>, or the file is not a GIF and
    /// <paramref name="options"/> differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromFile(string)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public LayoutImage(string path, GifLoadOptions options) : this(LoadFile(path, options))
    {
    }

    /// <summary>
    /// Reads a stream from its current position to its end and loads the image in it as
    /// <see cref="LayoutImage(byte[])"/> does, so the settings can follow in an object initializer.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <remarks>
    /// <b>A stream with more than 268,435,456 bytes (256 MiB) left, or none, is refused</b>, as
    /// <see cref="FromStream(Stream)"/> refuses it; that method calls this constructor, and the
    /// bound, the stream position after each outcome and the exceptions are described there.
    /// <b>The stream is not disposed or closed.</b>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The stream cannot be read, which includes a stream that has been disposed, or has no bytes
    /// left.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromStream(Stream)"/>.</exception>
    public LayoutImage(Stream stream) : this(LoadStream(stream, (ImageLoadOptions?)null, null))
    {
    }

    /// <summary>
    /// Reads a stream as <see cref="LayoutImage(Stream)"/> does and loads the image with the options
    /// of <see cref="LayoutImage(byte[], ImageLoadOptions)"/>.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <param name="options">The options passed to the loader that reads the stream.</param>
    /// <remarks>
    /// <b>Options for a loader that takes none are refused</b> as for
    /// <see cref="LayoutImage(byte[], ImageLoadOptions)"/>, after the stream is read in full, so the
    /// stream is consumed even then. This is <see cref="FromStream(Stream, ImageLoadOptions)"/>,
    /// which calls it. <b>Do not pass</b> options meant for one format when the stream may hold
    /// another.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>. A call
    /// with both null reports <paramref name="stream"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="LayoutImage(Stream)"/>, or the stream holds JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromStream(Stream)"/>.</exception>
    public LayoutImage(Stream stream, ImageLoadOptions options) : this(LoadStream(stream, options))
    {
    }

    /// <summary>
    /// Reads a stream as <see cref="LayoutImage(Stream)"/> does and loads the image with the options
    /// of <see cref="LayoutImage(byte[], GifLoadOptions)"/>.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <param name="options">The options passed to the GIF loader when the stream holds a GIF.</param>
    /// <remarks>
    /// <b>Options for a format that is not GIF are refused</b> as for
    /// <see cref="LayoutImage(byte[], GifLoadOptions)"/>, after the stream is read in full. This is
    /// <see cref="FromStream(Stream, GifLoadOptions)"/>, which calls it. <b>Do not pass</b> options
    /// that differ from the default unless the stream holds a GIF.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>. A call
    /// with both null reports <paramref name="stream"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="LayoutImage(Stream)"/>, or the stream does not hold a GIF and
    /// <paramref name="options"/> differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromStream(Stream)"/>.</exception>
    public LayoutImage(Stream stream, GifLoadOptions options) : this(LoadStream(stream, options))
    {
    }

    /// <summary>
    /// Loads an image from its bytes, reading the format from the first bytes, and creates the
    /// element for it.
    /// </summary>
    /// <param name="data">
    /// The whole file: PNG, JPEG, TIFF, BMP, GIF, JBIG2 with its 8-byte file header, or JPEG 2000
    /// as a JP2 file or as a bare codestream.
    /// </param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// <b>Data that is empty, or that begins with no signature listed here, is refused.</b>
    /// The call throws <see cref="ArgumentException"/> for an empty array and
    /// <see cref="InvalidDataException"/> for an unknown signature, because a format that cannot be
    /// read from the data cannot be loaded. The message of the second names the first eight bytes
    /// found, in hex. The signatures are the PNG signature, the JPEG start-of-image marker,
    /// <c>II</c> or <c>MM</c> followed by 42 for TIFF, <c>BM</c>, <c>GIF87a</c> and <c>GIF89a</c>,
    /// the JBIG2 file ID string, and for JPEG 2000 the 12-byte JP2 signature box or the
    /// start-of-codestream marker. The box is matched whole, length field included, so a JP2 file
    /// whose signature box declares a length above 12 and holds that many bytes is refused here
    /// although <see cref="JpxImageLoader"/> reads it. Data that ends before a signature does,
    /// with every byte agreeing so far, is refused with a message that says so.
    /// <para>The data then goes to the loader a caller would have called by hand, so a file loads
    /// to the same image as with <see cref="PngImageLoader"/>, <see cref="JpegImageLoader"/>,
    /// <see cref="TiffImageLoader"/>, <see cref="BmpImageLoader"/>, <see cref="GifImageLoader"/>,
    /// <see cref="Jbig2ImageLoader"/> or <see cref="JpxImageLoader"/>. What that loader refuses,
    /// and every limit it applies, is the loader's own: it reaches the caller with the same
    /// exception type and message, and the loader's documentation is where to read it. A JPEG is
    /// passed through as <c>/DCTDecode</c>, never decoded or re-encoded. The format is read from
    /// the data, not from a file name.</para>
    /// <para><b>These JPEG and JPEG 2000 inputs are refused</b> with <see cref="InvalidDataException"/>, the
    /// exception of the loader that reads them. For a JPEG (or a JPEG strip of a TIFF) the refused set is a frame
    /// type other than SOF0, SOF1 and SOF2, a precision other than 8 bits, and a component count other than 1, 3 and 4
    /// (<see cref="JpegImageLoader.Load(byte[])"/>). For JPEG 2000 it is a codestream whose <c>Rsiz</c> requires a
    /// Part 2 capability outside the JPX baseline set or sets bit 14 (extended capabilities through a CAP marker); a
    /// bare codestream or a JP2 file with no <c>jp2h</c> box whose channel count is not 1, 3 or 4; a JP2 file with a
    /// <c>jp2h</c> box whose colour channels, as <see cref="JpxImageLoader"/> defines them, are not as many as the
    /// components of the colour space it would write; a JP2 file none of whose readable <c>colr</c> boxes is an
    /// allowed colour specification (an ICC profile, CMYK, or an enumerated space of the JPX baseline list other
    /// than CIEJab); and a JP2 file with a colour channel deeper than 38 bits, as <see cref="JpxImageLoader"/> defines
    /// the colour channels (under the readings its class summary states) and reads the depths, which it does not for
    /// a file with a palette or a JPX <c>cmap</c> box, for a depth that only the
    /// codestream shows beside a usable <c>ihdr</c> box, or for an <c>ihdr</c> BPC of 255 with no <c>bpcc</c> box
    /// (<see cref="JpxImageLoader.Load(byte[])"/> lists the cases); and a JP2 file whose <c>bpcc</c> box has a
    /// number of entries other than its channel count. <b>Nothing else is promised to be refused.</b>
    /// The loaders do not check every requirement of ISO 32000-2, 7.4.9: a JP2 file with no <c>colr</c> box, for
    /// one, is written. A JP2 file with exactly one <c>colr</c> box that names an ICC profile or an enumerated colour
    /// space that is not sRGB, greyscale or CMYK, such as sYCC, is written with no <c>/ColorSpace</c>, so the colour
    /// specification in the file decides, when its colour channels are as many as the components of that space, and
    /// otherwise with the device name the channel count chooses if that name has as many components as the colour
    /// channels; with neither it is refused. A JP2 file whose colour channels differ in bit depth, or whose colour
    /// specifications PDF/A-2 does not allow, is not refused; the save reports it as
    /// <see cref="LayoutDiagnosticCode.JpxImageNotAllowedByPdfA"/> under a PDF/A-2 claim.</para>
    /// <para>Two kinds of data have no signature to read and are not loaded here. A JBIG2 stream in
    /// the embedded form used inside a PDF starts straight at its first segment, and CCITT Group 3
    /// and Group 4 data carries no header and needs its width, height and coding parameters. Load
    /// them with <see cref="Jbig2ImageLoader"/> and <see cref="CcittImageLoader"/> and pass the
    /// result to the constructor. Data that begins with the JBIG2 file ID string is handed to
    /// <see cref="Jbig2ImageLoader"/> as it is, whatever follows the string.</para>
    /// <para>For a JPEG the image keeps a reference to <paramref name="data"/>, not a copy.
    /// <b>Do not change the array</b> before the document is saved; the output holds whatever the
    /// array holds then.</para>
    /// <para>The array itself has no bound here. <see cref="TiffImageLoader"/> can allocate much
    /// more than the file holds before it refuses the file (#534), and this method reaches the
    /// same code.</para>
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(byte[])"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is empty.</exception>
    /// <exception cref="InvalidDataException">
    /// The data begins with no known signature or ends inside one, or the loader refuses it with the
    /// exception it documents.
    /// </exception>
    /// <exception cref="NotSupportedException">The loader does not support a variant of its format.</exception>
    public static LayoutImage FromBytes(byte[] data)
    => new(data);

    /// <summary>
    /// Loads an image from its bytes as <see cref="FromBytes(byte[])"/> does, with the choices of
    /// <see cref="ImageLoadOptions"/>.
    /// </summary>
    /// <param name="data">The whole file; see <see cref="FromBytes(byte[])"/>.</param>
    /// <param name="options">The options passed to the loader that reads the data.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// <b>The options go to the data's loader exactly as an explicit call passes them.</b> What
    /// a loader does with each member, including a member it ignores for some inputs, is that
    /// loader's behaviour and is not repeated here.
    /// <para><b>Options for a loader that takes none are refused.</b> JPEG, BMP and GIF are read by
    /// loaders with no <see cref="ImageLoadOptions"/>, so for them the call throws
    /// <see cref="ArgumentException"/> with <c>ParamName</c> <c>options</c> unless the options equal
    /// <see cref="ImageLoadOptions.Default"/>. A member that is not a defined
    /// <see cref="ImageBitDepth"/> or <see cref="ImageDecodeMode"/> value is refused with
    /// <see cref="ArgumentOutOfRangeException"/> for every format, after the signature is read.
    /// <b>Do not pass</b> options meant for one format when the data may be another: pass the
    /// default, or call <see cref="FromBytes(byte[])"/>. A GIF takes the options of
    /// <see cref="FromBytes(byte[], GifLoadOptions)"/>, not these.</para>
    /// <para>Everything else is as for <see cref="FromBytes(byte[])"/>.</para>
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(byte[], ImageLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="data"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="data"/> is empty, or the data is JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromBytes(byte[])"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// As for <see cref="FromBytes(byte[])"/>, and whatever the loader throws for the options it is
    /// given.
    /// </exception>
    public static LayoutImage FromBytes(byte[] data, ImageLoadOptions options)
    => new(data, options);

    /// <summary>
    /// Loads an image from its bytes as <see cref="FromBytes(byte[])"/> does, with the choice a GIF
    /// offers in <see cref="GifLoadOptions"/>.
    /// </summary>
    /// <param name="data">The whole file; see <see cref="FromBytes(byte[])"/>.</param>
    /// <param name="options">The options passed to the GIF loader when the data is a GIF.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// <b>Options for a format that is not GIF are refused unless they equal
    /// <see cref="GifLoadOptions.Default"/>.</b> Only <see cref="GifImageLoader"/> takes
    /// <see cref="GifLoadOptions"/>, so for any other format the call throws
    /// <see cref="ArgumentException"/> with <c>ParamName</c> <c>options</c>. For a GIF the options
    /// go to the loader as given; see <see cref="GifImageLoader.Load(byte[], GifLoadOptions)"/>.
    /// <b>Do not pass</b> options that differ from the default unless the data is a GIF. Everything
    /// else is as for <see cref="FromBytes(byte[])"/>.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(byte[], GifLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="data"/> or <paramref name="options"/> is <see langword="null"/>. A call with
    /// both null reports <paramref name="data"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="data"/> is empty, or the data is not a GIF and <paramref name="options"/>
    /// differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromBytes(byte[])"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public static LayoutImage FromBytes(byte[] data, GifLoadOptions options)
    => new(data, options);

    /// <summary>
    /// Reads a file once and loads the image in it as <see cref="FromBytes(byte[])"/> does.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// <b>A file of more than 268,435,456 bytes (256 MiB) is refused</b> with
    /// <see cref="InvalidDataException"/>. A file whose reported size is over the bound is refused
    /// before it is read. One that yields more than its size says, such as a device on Linux that
    /// reports 0 or a file that grows during the call, is refused once one byte past the bound has
    /// been read. Read it yourself and pass the bytes to
    /// <see cref="FromBytes(byte[])"/>, which has no bound of its own. An empty file is refused with
    /// <see cref="ArgumentException"/>. The file is opened for reading, allowing other readers, and
    /// closed before the call returns. An exception that <see cref="FileStream"/> throws for the
    /// path propagates unchanged, so whether another process's hold on the file blocks the read,
    /// and the <see cref="IOException"/> that reports it, are those of the platform. The format is
    /// read from the bytes, not from the extension. Everything else is as for
    /// <see cref="FromBytes(byte[])"/>.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(string)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty or contains a null character, or the file holds no bytes.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">
    /// The file is larger than the bound, begins with no known signature, or the loader refuses it,
    /// including the JPEG and JPEG 2000 data that <see cref="FromBytes(byte[])"/> lists.
    /// </exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public static LayoutImage FromFile(string path) => new(path);

    /// <summary>
    /// Reads a file once and loads the image in it as
    /// <see cref="FromBytes(byte[], ImageLoadOptions)"/> does.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <param name="options">The options passed to the loader that reads the file.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// The refusals for <paramref name="options"/> are those of
    /// <see cref="FromBytes(byte[], ImageLoadOptions)"/>, and the file's are those of
    /// <see cref="FromFile(string)"/>. The file is read before the options are checked against its
    /// format. A call with a null <paramref name="path"/> and null <paramref name="options"/>
    /// reports the path.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(string, ImageLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="FromFile(string)"/>, or the file is JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromFile(string)"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// As for <see cref="FromBytes(byte[], ImageLoadOptions)"/>.
    /// </exception>
    public static LayoutImage FromFile(string path, ImageLoadOptions options)
    => new(path, options);

    /// <summary>
    /// Reads a file once and loads the image in it as
    /// <see cref="FromBytes(byte[], GifLoadOptions)"/> does.
    /// </summary>
    /// <param name="path">The path of an image file.</param>
    /// <param name="options">The options passed to the GIF loader when the file is a GIF.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// The refusals for <paramref name="options"/> are those of
    /// <see cref="FromBytes(byte[], GifLoadOptions)"/>, and the file's are those of
    /// <see cref="FromFile(string)"/>.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(string, GifLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="path"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="FromFile(string)"/>, or the file is not a GIF and
    /// <paramref name="options"/> differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory of the path does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not read the file, or the path names a directory.
    /// </exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromFile(string)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromBytes(byte[])"/>.</exception>
    public static LayoutImage FromFile(string path, GifLoadOptions options)
    => new(path, options);

    /// <summary>
    /// Reads a stream from its current position to its end and loads the image in it as
    /// <see cref="FromBytes(byte[])"/> does.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// <b>A stream with more than 268,435,456 bytes (256 MiB) left is refused</b> with
    /// <see cref="InvalidDataException"/>. A seekable stream whose <c>Length</c> says so is refused
    /// before a byte is read. Every stream is also read in chunks and refused once one byte past
    /// the bound has arrived, so a stream whose length is wrong, or one that never ends, costs the
    /// call the chunks it read before the refusal. Read the bytes
    /// yourself and pass them to <see cref="FromBytes(byte[])"/> for a larger image. A stream with
    /// nothing left to read is refused with <see cref="ArgumentException"/>, and so is one whose
    /// <c>CanRead</c> is false, such as a disposed <see cref="MemoryStream"/>.
    /// <para>The stream need not be seekable. It is read from the position it is at, not from the
    /// start, so the bytes before the position take no part in the signature. After a successful
    /// call the position is the end of the stream. After a refusal it is: unchanged, when the
    /// call was refused before it read (a null argument, a stream that cannot be read), the
    /// stream had nothing left, or its <c>Length</c> showed it over the bound; one byte past the
    /// bound from where the call began, when the bound was found by reading; at the end of the
    /// stream, for any refusal that follows the read, such as an unknown signature, the options or
    /// the loader. An exception the stream itself throws propagates unchanged and leaves the
    /// position wherever the stream left it.</para>
    /// <para><b>The stream is not disposed or closed.</b> It belongs to the caller before and after
    /// the call, and the image holds no reference to it. Everything else is as for
    /// <see cref="FromBytes(byte[])"/>.</para>
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(Stream)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The stream cannot be read, which includes a stream that has been disposed, or has no bytes
    /// left.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The stream throws it, for a stream that is disposed but still reports <c>CanRead</c>.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// The stream is larger than the bound, begins with no known signature, or the loader refuses it,
    /// including the JPEG and JPEG 2000 data that <see cref="FromBytes(byte[])"/> lists.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// As for <see cref="FromBytes(byte[])"/>, or the stream throws it, for instance from a
    /// <c>Length</c> it does not support.
    /// </exception>
    public static LayoutImage FromStream(Stream stream)
    => new(stream);

    /// <summary>
    /// Reads a stream as <see cref="FromStream(Stream)"/> does and loads the image with the options
    /// of <see cref="FromBytes(byte[], ImageLoadOptions)"/>.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <param name="options">The options passed to the loader that reads the stream.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// The refusals for <paramref name="options"/> are those of
    /// <see cref="FromBytes(byte[], ImageLoadOptions)"/>, and the stream's are those of
    /// <see cref="FromStream(Stream)"/>. The stream is read in full before the options are checked
    /// against its format, so it is consumed even when the options are refused.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(Stream, ImageLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="FromStream(Stream)"/>, or the stream holds JPEG, BMP or GIF and
    /// <paramref name="options"/> differs from <see cref="ImageLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A member of <paramref name="options"/> is not a defined enumeration value.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// As for <see cref="FromStream(Stream)"/>, and whatever the loader throws for the options it is
    /// given.
    /// </exception>
    public static LayoutImage FromStream(Stream stream, ImageLoadOptions options)
    => new(stream, options);

    /// <summary>
    /// Reads a stream as <see cref="FromStream(Stream)"/> does and loads the image with the options
    /// of <see cref="FromBytes(byte[], GifLoadOptions)"/>.
    /// </summary>
    /// <param name="stream">A readable stream positioned at the first byte of the image file.</param>
    /// <param name="options">The options passed to the GIF loader when the stream holds a GIF.</param>
    /// <returns>An element with the default size, margins and alignment.</returns>
    /// <remarks>
    /// The refusals for <paramref name="options"/> are those of
    /// <see cref="FromBytes(byte[], GifLoadOptions)"/>, and the stream's are those of
    /// <see cref="FromStream(Stream)"/>. The stream is read in full before the options are checked
    /// against its format.
    /// <para><b>The result takes no object initializer</b>, because its settings are
    /// <c>init</c>-only. To set them, use the matching constructor
    /// <see cref="LayoutImage(Stream, GifLoadOptions)"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// As for <see cref="FromStream(Stream)"/>, or the stream does not hold a GIF and
    /// <paramref name="options"/> differs from <see cref="GifLoadOptions.Default"/>.
    /// </exception>
    /// <exception cref="IOException">Reading the stream fails.</exception>
    /// <exception cref="ObjectDisposedException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="InvalidDataException">As for <see cref="FromStream(Stream)"/>.</exception>
    /// <exception cref="NotSupportedException">As for <see cref="FromStream(Stream)"/>.</exception>
    public static LayoutImage FromStream(Stream stream, GifLoadOptions options)
    => new(stream, options);

    private static byte[] RefuseEmpty(byte[] data, string paramName) =>
        data.Length == 0 ? throw new ArgumentException("The image data is empty.", paramName) : data;

    // One path for every loading overload, shared by the constructors and so by the factories. Each
    // overload checks the source for null, then the options, then loads, as the factories always did.
    private static PdfImageXObject LoadBytes(byte[] data, ImageLoadOptions? image, GifLoadOptions? gif)
    {
        ArgumentNullException.ThrowIfNull(data);
        return ImageSource.Load(RefuseEmpty(data, nameof(data)), image, gif);
    }

    private static PdfImageXObject LoadBytes(byte[] data, ImageLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        return LoadBytes(data, options, null);
    }

    private static PdfImageXObject LoadBytes(byte[] data, GifLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        return LoadBytes(data, null, options);
    }

    private static PdfImageXObject LoadFile(string path, ImageLoadOptions? image, GifLoadOptions? gif) =>
        ImageSource.Load(ImageSource.ReadFile(path, ImageSource.MaxBytes), image, gif);

    private static PdfImageXObject LoadFile(string path, ImageLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        return LoadFile(path, options, null);
    }

    private static PdfImageXObject LoadFile(string path, GifLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        return LoadFile(path, null, options);
    }

    private static PdfImageXObject LoadStream(Stream stream, ImageLoadOptions? image, GifLoadOptions? gif)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ImageSource.Load(
            ImageSource.ReadAll(stream, ImageSource.MaxBytes, nameof(stream), "stream"), image, gif);
    }

    private static PdfImageXObject LoadStream(Stream stream, ImageLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        return LoadStream(stream, options, null);
    }

    private static PdfImageXObject LoadStream(Stream stream, GifLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        return LoadStream(stream, null, options);
    }

    private double _spaceAfter;

    /// <summary>
    /// The gap, in points, between this image and the element the document places after it. The
    /// default, 0, leaves none.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/>, so the exception is raised by the
    /// statement that set the value. The rule, the keep requests, where the gap is read and its
    /// removal in 3.0 are those of <see cref="Paragraph.SpaceAfter"/>. The gap follows the
    /// slot, which already holds the vertical <see cref="Margins"/>, so the two add.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    public double SpaceAfter
    {
        get => _spaceAfter;
        init => _spaceAfter = LayoutValidation.SpaceAfter(value);
    }
}
