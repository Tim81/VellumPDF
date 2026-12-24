// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>Which edge of a <see cref="RunningBand"/> a <see cref="BandRule"/> lies on.</summary>
public enum BandRulePosition
{
    /// <summary>On the band's top edge, where a footer's rule separates it from the page's content.</summary>
    Above,

    /// <summary>On the band's bottom edge, where a header's rule separates it from the page's content.</summary>
    Below,
}

/// <summary>
/// A horizontal line drawn along one edge of a <see cref="RunningBand"/>, across the page's content
/// width.
/// </summary>
/// <remarks>
/// <b>A width that is not a finite number of at least zero, a colour channel outside 0 to 1 and a
/// position the enumeration does not name are refused when the rule is built.</b> The constructor throws
/// <see cref="ArgumentOutOfRangeException"/>. A width of zero draws the thinnest line the device
/// renders.
/// <para>On a zoned band the line lies inside the band: with <see cref="BandRulePosition.Above"/> it
/// occupies <see cref="Width"/> points of the band, <see cref="EdgeGap"/> below its top edge, and with
/// <see cref="BandRulePosition.Below"/> as many above its bottom edge. The band keeps its text and its logos 1 point clear of it and refuses a height that cannot; see
/// <see cref="RunningBand"/>. On a string band the line is centred half its width inside the gap
/// and nothing checks the band's height against it, so a width beyond the band's height reaches past
/// the band. It runs from the content box's left edge to its right edge, which under
/// <see cref="Document.MirrorMargins"/> are the margins of the page's own side. It is drawn on every
/// page that has the band; a blank page a recto break inserts has no band and so no rule.</para>
/// </remarks>
public sealed class BandRule
{
    /// <summary>Creates a rule.</summary>
    /// <param name="position">The edge of the band the rule lies on.</param>
    /// <param name="width">The line width in points; 0.5 by default.</param>
    /// <param name="color">The line colour, or <see langword="null"/> for black.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> is not a finite number of at least zero, <paramref name="position"/>
    /// is not a named value, or a channel of <paramref name="color"/> is not a number from 0 to 1.
    /// </exception>
    public BandRule(BandRulePosition position, double width = 0.5, ColorRgb? color = null)
    {
        if (!Enum.IsDefined(position))
            throw new ArgumentOutOfRangeException(nameof(position), position, "The position is not a named value.");
        if (!double.IsFinite(width) || width < 0)
            throw new ArgumentOutOfRangeException(
                nameof(width), width,
                FormattableString.Invariant(
                    $"A rule's width must be a finite number of at least zero (was {width})."));
        Position = position;
        Width = width;
        Color = LayoutValidation.ValidateUnitColor(color ?? ColorRgb.Black, nameof(color));
    }

    /// <summary>The edge of the band the rule lies on.</summary>
    public BandRulePosition Position { get; }

    /// <summary>The line width in points.</summary>
    public double Width { get; }

    /// <summary>The line colour.</summary>
    public ColorRgb Color { get; }

    /// <summary>
    /// The distance in points between the line and the edge of the band that <see cref="Position"/>
    /// names; 0 by default, which puts the line on that edge.
    /// </summary>
    /// <remarks>
    /// <b>A gap that is not a finite number of at least zero is refused here</b> with
    /// <see cref="ArgumentOutOfRangeException"/>, because the line would lie outside the named edge or
    /// have no position.
    /// <para>The line moves into the band: up with <see cref="BandRulePosition.Below"/>, down with
    /// <see cref="BandRulePosition.Above"/>. On a header's <see cref="BandRulePosition.Below"/> rule and
    /// a footer's <see cref="BandRulePosition.Above"/> one that is away from the page's content. On a
    /// header's <see cref="BandRulePosition.Above"/> rule and a footer's
    /// <see cref="BandRulePosition.Below"/> one the named edge is on the page's side, and the line moves
    /// towards the content.</para>
    /// <para>A zoned band counts the gap with the rule. Its automatic height grows by exactly the gap,
    /// which moves the page's content by as much; its text and logos keep their size. A set
    /// <see cref="RunningBand.Height"/> keeps the content where it is and takes the gap from the band,
    /// and the save throws <see cref="InvalidOperationException"/> naming the band where the height
    /// cannot hold the text, the rule, its clearance and the gap.</para>
    /// <para>A string band moves the line and nothing else, and nothing checks it. <b>Do not pass</b> a
    /// gap that takes the line of a string band across its text or out of the band.</para>
    /// <para>Under a PDF/A-2 claim the save throws <see cref="InvalidOperationException"/> for a gap
    /// that puts a coordinate beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least zero.</exception>
    public double EdgeGap
    {
        get => _edgeGap;
        init
        {
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(value), value,
                    FormattableString.Invariant(
                        $"A rule's edge gap must be a finite number of at least zero (was {value})."));
            _edgeGap = value;
        }
    }

    private readonly double _edgeGap;
}
