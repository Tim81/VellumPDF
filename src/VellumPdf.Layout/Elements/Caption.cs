// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>Where a <see cref="Caption"/> sits against the element it describes.</summary>
/// <remarks>
/// <b>Do not switch exhaustively over this enumeration.</b> A later release can add members.
/// Each element that takes a caption accepts one placement or two, and refuses the other when the
/// placement is set; see its <c>CaptionPlacement</c> property.
/// </remarks>
public enum CaptionPlacement
{
    /// <summary>The caption is drawn above the element it describes.</summary>
    Before = 0,

    /// <summary>The caption is drawn below the element it describes.</summary>
    After = 1,
}

/// <summary>
/// The caption of a table, a list or an image, set with the <c>Caption</c> property of that
/// element. It holds text runs as a <see cref="Paragraph"/> does.
/// </summary>
/// <remarks>
/// <b>A caption is not an element of its own.</b> It is laid out by the element it belongs to,
/// at the width that element gives it, and it cannot be added to a <see cref="Document"/>.
/// Whether a document holds one is decided where it is set: an element refuses a caption whose
/// text is empty or white space only, and a placement it does not support, from the
/// <c>init</c> accessor that receives it, with <see cref="ArgumentException"/>.
/// <para>In a tagged document a table holds the caption as its first or last structure child
/// (ISO 32000-1, Table 337), a list as its first (Table 336), and an image's caption follows
/// the image as the next sibling, because 32000-1 gives a figure no containment rule. The
/// caption's text is in a <c>P</c> inside a <c>Caption</c> element. An untagged document draws the
/// same text and writes no structure.</para>
/// <para><b>A caption is kept with what it describes.</b> It never stands alone on a page, and
/// a table or list that splits across pages shows it once, with the first part when it is placed
/// before and with the last part when it is placed after.</para>
/// <para><b>What must fit on one page with a caption.</b> The save throws
/// <see cref="InvalidOperationException"/>, naming the caption, when the element's own vertical
/// margins, the caption, its gap and the first piece of the element do not fit the content height
/// of an empty page. The caption's lines on their own must also fit that height less the
/// element's vertical margins. The first piece is, for a table, the repeated header rows and the
/// first data row as the table places it under them, which is the whole row when it fits an
/// empty page under the header rows and otherwise its padding and its first line, and, with the
/// caption placed after the rows, the last data row in place of the first. For a list it is the
/// first item as the list renderer places it, which is its marker and the first line of its text,
/// whichever is taller. For an image it is the image's height, and with
/// <see cref="LayoutImage.FitToPage"/> what is left for it, so a fitted image is refused when its
/// margins, the caption and the gap leave no height. A table row that fits an empty page whole
/// under the header rows and not with the caption is refused and not cut. A list whose first item
/// does not fit is refused, and never drawn without a part of that item. The layout finds this,
/// so it comes after the layout has started, and the document cannot be saved again.</para>
/// </remarks>
public sealed class Caption
{
    private readonly List<TextRun> _runs;
    private Paragraph? _body;
    private double _spacing = DefaultSpacing;

    /// <summary>The gap used when <see cref="Spacing"/> is not set: 6 points, half the size of the
    /// default font.</summary>
    internal const double DefaultSpacing = 6;

    /// <summary>Creates a caption from one run of text.</summary>
    /// <remarks>
    /// A null <paramref name="text"/> is refused here. A text that is empty or white space only is
    /// accepted here and refused by the element it is set on; see the type remarks. A null
    /// <paramref name="style"/> is <see cref="TextStyle.Default"/>. The style's size, font and
    /// colour are refused from the save, as a paragraph's are.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save of a document that holds the caption, not from this constructor: for a
    /// style whose font size, font or colour a paragraph's style is refused for, and, before any
    /// layout, for a style that links under a PDF/UA-1 claim, sets two links, or links to a name no
    /// element holds. The message names the caption.
    /// </exception>
    public Caption(string text, TextStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        _runs = [new TextRun(text, style ?? TextStyle.Default)];
    }

    /// <summary>Creates a caption from a sequence of runs.</summary>
    /// <remarks>
    /// A run may link, carry an anchor or be a page reference, and is read before the layout as a
    /// paragraph's run is. A null sequence, or a null run in it, is refused here. An empty sequence
    /// is accepted here and refused by the element the caption is set on.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> is <see langword="null"/> or contains <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save of a document that holds the caption, not from this constructor, for
    /// the reasons the other constructor lists, and for a run anchor another element already holds.
    /// The message names the caption.
    /// </exception>
    public Caption(IEnumerable<TextRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        _runs = [.. runs];
        for (var i = 0; i < _runs.Count; i++)
        {
            if (_runs[i] is null)
                throw new ArgumentNullException(nameof(runs), $"The run at index {i} is null.");
        }
    }

    /// <summary>The runs of the caption, in order.</summary>
    /// <remarks>Possibly empty, which an element refuses; see the type remarks.</remarks>
    public IReadOnlyList<TextRun> Runs => _runs;

    /// <summary>The text of every run, concatenated in order.</summary>
    public string Text => string.Concat(_runs.Select(r => r.Text));

    /// <summary>How the caption's lines are aligned in the width it is given.</summary>
    /// <remarks>
    /// The default is <see cref="HorizontalAlignment.Left"/>. <b>A value that is not a member of
    /// the enumeration is refused:</b> this <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/> naming <c>Alignment</c>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    public HorizontalAlignment Alignment
    {
        get => _alignment;
        init => _alignment = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(Alignment), value, "The caption alignment is not a member of HorizontalAlignment.");
    }

    private HorizontalAlignment _alignment = HorizontalAlignment.Left;

    /// <summary>
    /// The gap, in points, between the caption and the element it describes. The default is 6, half
    /// the size of <see cref="TextStyle.Default"/>, which sets a caption off from a table or a
    /// list without the two reading as separate blocks.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/> naming <c>Spacing</c>. Negative zero is
    /// accepted and means 0. The gap is part of the space the caption reserves, so it counts in
    /// whether the caption and the element fit together on a page.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the gap takes the room the element and its caption need on an empty
    /// page; see the remarks of <see cref="Caption"/>.
    /// </exception>
    public double Spacing
    {
        get => _spacing;
        init => _spacing = double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(Spacing), value, "A caption's Spacing must be finite and not negative.");
    }

    // The paragraph the renderers lay out. Built once, on first use, because Alignment is an init
    // property and so is not known while the constructor runs. Every layout of the caption reads
    // this one object, which is also the owner the navigation walk registers run anchors under.
    internal Paragraph Body => _body ??= new Paragraph(NumberPrefix is { Count: > 0 } prefix ? [.. prefix, .. _runs] : _runs)
    {
        Alignment = _alignment,
    };

    // The hook for numbering a caption: runs drawn before the caption's own, in the same paragraph
    // and so in the same marked content. Null for every caption today, which leaves the bytes of an
    // unnumbered caption as they are. Setting it drops the paragraph built so far.
    internal IReadOnlyList<TextRun>? NumberPrefix
    {
        get => _numberPrefix;
        set
        {
            _numberPrefix = value;
            _body = null;
        }
    }

    private IReadOnlyList<TextRun>? _numberPrefix;

    // Whether the caption's text is empty or white space by char.IsWhiteSpace, with no page
    // reference, whose label is known only to the layout. A character that is not white space and
    // shows nothing, U+200B for one, is not blank here.
    internal bool IsBlank()
    {
        foreach (var run in _runs)
        {
            if (run.IsReference) return false;
            foreach (var c in run.Text)
                if (!char.IsWhiteSpace(c)) return false;
        }

        return true;
    }

    /// <summary>
    /// The one check every element applies to a caption it receives, raised from its
    /// <c>init</c> accessor. A null caption means none.
    /// </summary>
    internal static Caption? Validate(Caption? caption, string property)
    {
        if (caption is not null && caption.IsBlank())
            throw new ArgumentException(
                "A caption must hold at least one character that is not white space, because it " +
                "would draw nothing and be tagged as an empty Caption element.",
                property);
        return caption;
    }

    /// <summary>
    /// The check every element applies to a placement it receives: a value the enumeration does not
    /// name is refused, and so is the one placement the element does not support.
    /// </summary>
    internal static CaptionPlacement ValidatePlacement(
        CaptionPlacement value, CaptionPlacement refused, bool refuseIt, string property, string reason)
    {
        if (value is not (CaptionPlacement.Before or CaptionPlacement.After))
            throw new ArgumentOutOfRangeException(property, value, "The caption placement is not Before or After.");
        if (refuseIt && value == refused)
            throw new ArgumentException(reason, property);
        return value;
    }
}
