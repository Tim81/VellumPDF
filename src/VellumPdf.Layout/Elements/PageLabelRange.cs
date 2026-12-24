// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// How a run of pages is numbered in a viewer's page box: a style, an optional prefix and the
/// number of the first page (ISO 32000-2, 12.4.2). A range lasts until the next one starts. With
/// <see cref="ContinueNumbering"/> the first number follows the page before instead.
/// </summary>
/// <remarks>
/// <b>A bad style, first number or prefix is refused by the constructor.</b> An undefined
/// <see cref="PdfPageLabelStyle"/> and a first number below 1 throw
/// <see cref="ArgumentOutOfRangeException"/>. A prefix with an unpaired surrogate, or one longer
/// than 16,382 characters, throws <see cref="ArgumentException"/>; 16,382 UTF-16 characters are the
/// most that fit the 32,767 bytes ISO 19005-2, 6.1.13 allows a string, which the library applies to
/// the prefix whatever the conformance level. A first number whose own label, prefix included,
/// would be longer than 32,767 characters throws <see cref="ArgumentOutOfRangeException"/> too,
/// naming <c>firstNumber</c>. With no prefix, a letter label is refused from 851,943 up (it is
/// <c>(number - 1) / 26 + 1</c> characters, so 851,942 is accepted at exactly 32,767), and a
/// Roman-numeral label from 32,767,001 up (one <c>M</c> per thousand, then the numeral for the
/// last three digits, so 32,767,000 is accepted and 32,766,888 is not). A decimal label has at
/// most 10 digits, so it stays within the limit. A prefix lowers both limits: each of its
/// characters takes one from the label, which is 26 numbers for letters and 1,000 for Roman
/// numerals.
/// <para>Where a range starts is not set here. <see cref="Document.PageLabel"/> starts one at the
/// first page and <see cref="PageBreak.PageLabel"/> at the page the next element lands on. One
/// instance may be used in several places, because it never changes, and in several documents
/// unless a band it carries uses an embedded font; see <see cref="Header"/>.</para>
/// <para>A range can carry its own <see cref="Header"/> and <see cref="Footer"/>, or say it has none
/// with <see cref="NoHeader"/> and <see cref="NoFooter"/>, for the pages it labels. A range that sets
/// none of the four draws the document's bands, which are <see cref="Document.Header"/> and
/// <see cref="Document.Footer"/>.</para>
/// <para><b>Do not give a range a first number so large that a later page's label passes 32,767
/// characters.</b> The constructor checks the first page's label only. A save refuses a later
/// page whose label is too long, with <see cref="InvalidOperationException"/> naming the page,
/// when a running band shows it as <c>{page}</c>; the document cannot be saved again, because the
/// layout had started.</para>
/// <para><see cref="ContinueNumbering"/> has refusals of its own, at its setter and at the save.</para>
/// </remarks>
public sealed class PageLabelRange
{
    /// <summary>Creates a range.</summary>
    /// <remarks>
    /// <b>Every argument is checked here.</b> See the type for what is refused. A
    /// <paramref name="prefix"/> of <see langword="null"/> or an empty string is no prefix, and a
    /// <see cref="PdfPageLabelStyle.None"/> style with no prefix labels its pages with the empty
    /// string. The prefix is written as the label dictionary's <c>/P</c> string, and is never
    /// scanned for <c>{page}</c>: a running band prints a page's label as it is.
    /// </remarks>
    /// <param name="style">How the numeric part is written.</param>
    /// <param name="prefix">Text put before the numeric part.</param>
    /// <param name="firstNumber">The number of the range's first page; 1 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a member of
    /// <see cref="PdfPageLabelStyle"/>, <paramref name="firstNumber"/> is below 1, or the first
    /// page's label would be longer than 32,767 characters.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> holds an unpaired surrogate or
    /// is longer than 16,382 characters.</exception>
    public PageLabelRange(PdfPageLabelStyle style, string? prefix = null, int firstNumber = 1)
    {
        if (!Enum.IsDefined(style))
            throw new ArgumentOutOfRangeException(nameof(style), style, "The numbering style is not a defined value.");
        if (firstNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(firstNumber), firstNumber, "The first number of a label range must be 1 or more.");
        if (prefix is not null)
        {
            if (prefix.Length > PageLabelTable.MaxPrefixLength)
                throw new ArgumentException(
                    $"A label prefix has {prefix.Length} characters; the limit is {PageLabelTable.MaxPrefixLength}.", nameof(prefix));
            for (var i = 0; i < prefix.Length; i++)
            {
                if (char.IsHighSurrogate(prefix[i]) && i + 1 < prefix.Length && char.IsLowSurrogate(prefix[i + 1]))
                    i++;
                else if (char.IsSurrogate(prefix[i]))
                    throw new ArgumentException($"A label prefix holds an unpaired surrogate at index {i}.", nameof(prefix));
            }
        }

        try
        {
            _ = PageLabelFormatter.Format(style, prefix, firstNumber);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(
                nameof(firstNumber), firstNumber, "The label of the range's first page would be longer than 32767 characters.");
        }

        Style = style;
        Prefix = prefix;
        FirstNumber = firstNumber;
    }

    /// <summary>How the numeric part of a label is written.</summary>
    public PdfPageLabelStyle Style { get; }

    /// <summary>Text put before the numeric part, or <see langword="null"/> for none.</summary>
    public string? Prefix { get; }

    /// <summary>The first number given to the constructor.</summary>
    /// <remarks>
    /// <b>Nothing is refused here.</b> It is the number of the range's first page, unless
    /// <see cref="ContinueNumbering"/> is set: such a range keeps 1 here, and the number it gets
    /// depends on where it starts and is not stored in the range.
    /// </remarks>
    public int FirstNumber { get; }

    private bool _continueNumbering;

    /// <summary>
    /// Whether the first page of the range gets the number after that of the page before it, in
    /// place of <see cref="FirstNumber"/>. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <b>Setting it on a range whose first number is not 1 is refused</b> by the setter, with
    /// <see cref="ArgumentException"/>: the two say different things about the first page. A given
    /// <c>firstNumber: 1</c> cannot be told from the default, and is accepted.
    /// <para><b>The save refuses it on <see cref="Document.PageLabel"/></b>, before any layout, with
    /// <see cref="InvalidOperationException"/>: that range starts at the first page. The document
    /// can be saved once the range is changed. A range on a <see cref="PageBreak.PageLabel"/> whose
    /// page is the first page is not refused, and starts at 1.</para>
    /// <para><b>The save also refuses a continued number that cannot be written</b>, with
    /// <see cref="InvalidOperationException"/>: one above <see cref="int.MaxValue"/>, or one whose
    /// label, prefix included, would be longer than 32,767 characters, whether or not a band prints
    /// it. The same holds for a later page of the range whose label is too long, when it is printed.
    /// The layout has started by then, so the document cannot be saved again. A range that a later
    /// one on the same page replaces is checked too, although it labels no page.</para>
    /// <para>The style, prefix and bands are this range's own; only the number goes on. The count is
    /// of pages, so the blank page a <see cref="PageBreak.Recto"/> break inserts takes a number, and
    /// a <see cref="PdfPageLabelStyle.None"/> range before, which shows none, still counts its
    /// pages. When two ranges start on one page the later one applies, and if it continues, it goes
    /// on from the page before both. With no range before, the number is the page's own, counted from
    /// the first page of the document. <c>{rangepages}</c> still counts the pages of this range alone.
    /// <c>{page}</c>, page references, a table of contents, an index and the file's
    /// <c>/PageLabels</c> show the same number. An instance used in two places continues at each
    /// from the page before it.</para>
    /// <para><b>Do not print</b> <c>{rangepages}</c> as the total next to <c>{page}</c> in a run of
    /// numbers that covers more than one range: the second range would print a page number above its
    /// own total. No token gives the total of such a run.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this setter when <see cref="FirstNumber"/> is not 1 and this is
    /// <see langword="true"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this setter; see the remarks.
    /// </exception>
    public bool ContinueNumbering
    {
        get => _continueNumbering;
        init
        {
            if (value && FirstNumber != 1)
                throw new ArgumentException(
                    FormattableString.Invariant(
                        $"ContinueNumbering cannot be set on a range whose firstNumber is {FirstNumber}: a range that continues takes its first number from the page before it. Leave firstNumber out, or leave ContinueNumbering false."),
                    nameof(ContinueNumbering));
            _continueNumbering = value;
        }
    }

    private RunningBand? _header;
    private RunningBand? _footer;
    private bool _noHeader;
    private bool _noFooter;

    /// <summary>
    /// The header drawn on the pages of this range instead of <see cref="Document.Header"/>, or
    /// <see langword="null"/> (the default) to draw the document's.
    /// </summary>
    /// <remarks>
    /// <b>What the band holds is refused by the setter; what needs the document is refused by the
    /// save, and two cases only after the layout.</b> The setter throws
    /// <see cref="ArgumentException"/> for a band whose <see cref="RunningBand.Template"/> is
    /// <see langword="null"/> or holds an unpaired surrogate, and when <see cref="NoHeader"/> is already
    /// <see langword="true"/> (the setter that runs second reports the conflict, so an object
    /// initializer fails at whichever of the two it lists last). It throws
    /// <see cref="ArgumentOutOfRangeException"/> for a string band whose style names a
    /// <see cref="VellumPdf.Fonts.Standard14"/> value the enumeration does not define, has a font size
    /// that is not a finite number of at least 5e-6, or has a colour channel that is not a number from
    /// 0 to 1, as <see cref="BandZone"/> does for a run, and for a band whose
    /// <see cref="RunningBand.EffectiveHeight"/> is not a finite number of at least 5e-6, the floor a
    /// run's font size has. A zoned band's runs were checked when its zones were built.
    /// The save, before any layout, throws <see cref="InvalidOperationException"/> naming the range for
    /// a zoned band whose logos do not fit or whose height cannot hold its
    /// text, rule and edge gap; for a band set in a Standard 14 font that can draw text
    /// while the document claims PDF/A or PDF/UA; and for a band that has text and whose style links
    /// to a URI under a PDF/UA-1 claim. The check reads the template, so a template with any character
    /// that is not white space is refused even when the draw would write no link over it, such as a
    /// <c>{chapter}</c> that resolves to nothing or a zero-width character; a band of only white
    /// space, which the document's band draws no link over either, is not refused. A style that
    /// links to an anchor is refused as the document's band is, and so is a
    /// <see cref="VellumPdf.Layout.Core.TextStyle.FallbackFonts"/> entry that another document
    /// embedded. That property says what else the save refuses about a chain, and when. When any
    /// range has a header, the
    /// save also throws <see cref="ArgumentException"/> if <see cref="Document.Header"/> has a
    /// height that is negative or not finite, because the largest of the heights is what every page
    /// reserves. A cut text is reported and, in strict mode,
    /// refused as for the document's band; see <see cref="RunningBand.Template"/>, which also says what
    /// a token the band does not replace costs.
    /// <para>Two refusals come after the layout, because they need the text the document draws. A band
    /// set in an embedded font that another document made throws <see cref="ArgumentException"/>
    /// whose <see cref="ArgumentException.ParamName"/> is <c>handle</c>. A
    /// <see cref="RunningBand.ChapterToken"/> band whose chapter title holds an unpaired surrogate,
    /// measured in an embedded font, throws the encoder's <see cref="ArgumentException"/>, whose
    /// <see cref="ArgumentException.ParamName"/> is <c>s</c> and which names no font handle. The
    /// setter raises neither, and the document cannot be saved again once either has been
    /// raised.</para>
    /// <para>The height reserved for a header on every page, whatever its range, is the largest
    /// <see cref="RunningBand.EffectiveHeight"/> over <see cref="Document.Header"/> and the header of
    /// every range the document holds, a range that a later range on the same page replaces
    /// included. A header shorter than that is drawn where a header of its own height is always
    /// drawn, from the top margin down, and the rest is empty space between it and the text area.
    /// Where a page breaks therefore never depends on its range. When a range's height ties the
    /// document's, the document's band sets the reserve. When two ranges tie, a message that names the
    /// band that sets the reserve names the one whose range is set first: <see cref="Document.PageLabel"/>,
    /// then the breaks in the order they were added.</para>
    /// <para>A band is drawn on a page of this range as the document's header is: the tokens
    /// <c>{page}</c> and <c>{pages}</c>, and <c>{rangepages}</c> and <c>{chapter}</c> when the band
    /// asks for them, the cut of an overlong text and its report, and the artifact marking of a
    /// tagged document, with its <c>Subtype</c> under
    /// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, are the document's band's. A range that
    /// sets only a footer keeps the document's header.</para>
    /// <para><b>A band set in an embedded font ties the range to the document that owns the
    /// font</b>, as it does any style with that font: a document that did not register the font
    /// refuses the band at the save, as described above. A range with such a band is not for use
    /// in a second document. <b>Do not pass</b> a band you expect to leave the text area as it is:
    /// the largest height wins, so a band taller than the document's grows the reserve of every
    /// page.</para>
    /// <para>The same instance used at two places is two ranges that each restart their numbers and
    /// each count their own pages, and both draw this header.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this setter, not from the save, for a null template, a template that holds an
    /// unpaired surrogate, or when <see cref="NoHeader"/> is <see langword="true"/>. Raised from the
    /// save, before any layout, when <see cref="Document.Header"/> has a negative or non-finite height
    /// and a range holds a header, and, with <c>ParamName</c> <c>FallbackFonts</c>, for an entry
    /// another document embedded. Raised after the layout, with <c>ParamName</c> <c>handle</c>, when the
    /// band's font is an embedded one that another document made, and, with <c>ParamName</c> <c>s</c>
    /// and no handle named, when its chapter title holds an unpaired surrogate in an embedded font.
    /// The document cannot be saved again after either.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this setter when a string band's font is a Standard 14 value the enumeration does
    /// not define, its font size is not a finite number of at least 5e-6, a channel of its colour is
    /// not a number from 0 to 1, or the band's <see cref="RunningBand.EffectiveHeight"/> is not a
    /// finite number of at least 5e-6.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, before
    /// any layout, for what needs the document; see the remarks. The document can be saved once it is
    /// fixed.
    /// </exception>
    public RunningBand? Header
    {
        get => _header;
        init
        {
            if (value is not null)
            {
                RequireDrawable(value, nameof(Header));
                if (_noHeader) throw Conflict(nameof(Header), nameof(NoHeader));
            }

            _header = value;
        }
    }

    /// <summary>
    /// The footer drawn on the pages of this range instead of <see cref="Document.Footer"/>, or
    /// <see langword="null"/> (the default) to draw the document's.
    /// </summary>
    /// <remarks>
    /// <b>The rules, the refusals and the reserve are those of <see cref="Header"/>, for the
    /// footer.</b> The largest <see cref="RunningBand.EffectiveHeight"/> over
    /// <see cref="Document.Footer"/> and every range's footer is reserved at the bottom of every
    /// page, and a shorter footer is drawn from the bottom margin up.
    /// </remarks>
    /// <inheritdoc cref="Header" path="/exception"/>
    public RunningBand? Footer
    {
        get => _footer;
        init
        {
            if (value is not null)
            {
                RequireDrawable(value, nameof(Footer));
                if (_noFooter) throw Conflict(nameof(Footer), nameof(NoFooter));
            }

            _footer = value;
        }
    }

    /// <summary>
    /// Whether the pages of this range draw no header, not even <see cref="Document.Header"/>. The
    /// default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <b>Setting it together with <see cref="Header"/> is refused</b> by the setter that runs
    /// second, with <see cref="ArgumentException"/>. Setting it to <see langword="false"/> never
    /// conflicts. The space a header would take is still reserved, so the text area is the same on
    /// every page; see <see cref="Header"/>. A range with this set ignores the document's header
    /// whatever its height, and the document's header still counts toward the reserve.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <see cref="Header"/> is already set and this is <see langword="true"/>.
    /// </exception>
    public bool NoHeader
    {
        get => _noHeader;
        init
        {
            if (value && _header is not null) throw Conflict(nameof(NoHeader), nameof(Header));
            _noHeader = value;
        }
    }

    /// <summary>
    /// Whether the pages of this range draw no footer, not even <see cref="Document.Footer"/>. The
    /// default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <b>The rules are those of <see cref="NoHeader"/>, for <see cref="Footer"/>.</b>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <see cref="Footer"/> is already set and this is <see langword="true"/>.
    /// </exception>
    public bool NoFooter
    {
        get => _noFooter;
        init
        {
            if (value && _footer is not null) throw Conflict(nameof(NoFooter), nameof(Footer));
            _noFooter = value;
        }
    }

    private static ArgumentException Conflict(string setting, string other) =>
        new($"{setting} cannot be set on a range that also sets {other}: a range draws a band or none, not both.", setting);

    // What the band's own members decide, so a range cannot hold a band that the save could only
    // refuse once it had laid the document out. The text and style are read by the check a zone's
    // runs go through, so the setter and BandZone refuse the same input.
    private static void RequireDrawable(RunningBand band, string paramName)
    {
        if (!band.IsZoned)
        {
            if (band.Template is null)
                throw new ArgumentException("The band's template is null, so it cannot be drawn.", paramName);
            BandZone.CheckText(band.Template, band.Style, "the band", paramName);
        }

        // The floor a run's font size has (BandZone.CheckText). The canvas never writes the height
        // itself, only coordinates derived from it, so 5e-6 is a convention, not a point where the
        // band stops drawing.
        var height = band.EffectiveHeight;
        if (!(height >= 5e-6) || !double.IsFinite(height))
            throw new ArgumentOutOfRangeException(
                paramName, height,
                FormattableString.Invariant($"A range band's height must be a finite number of at least 5e-6 (was {height})."));
    }
}
