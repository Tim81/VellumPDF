// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A single item in a <see cref="ListElement"/>, with optional nested children.
/// </summary>
/// <remarks>
/// Items nest to <see cref="MaxNestingDepth"/> levels laid out, through
/// <see cref="AddChild(ListItem)"/>.
/// The markers, the indent and the way a list is laid out at each level are on
/// <see cref="ListElement"/>; what the save does with an item below the second level that it
/// cannot lay out is on <see cref="Children"/>.
/// <para>An item holds one string, or a sequence of <see cref="TextRun"/>s that style and link
/// parts of it, as a <see cref="Paragraph"/> does; see <see cref="Runs"/>. Runs are drawn as the
/// <see cref="Paragraph"/> remarks describe, including that a run boundary draws a space only
/// where the text has one.</para>
/// </remarks>
public sealed class ListItem
{
    private List<ListItem>? _children;

    /// <summary>
    /// The deepest nesting a list lays out: an item at the top of a list is level 1, and an item
    /// below level <c>MaxNestingDepth</c> is skipped. The value is 100.
    /// </summary>
    /// <remarks>
    /// <b>An item below this level is skipped with the items under it, and reported.</b> The save
    /// does not throw, because a chain this deep saved before the levels were drawn. It reports
    /// <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/>, and
    /// <see cref="Document.StrictDiagnostics"/> refuses the save.
    /// <para><b>What the layout skips, and what it reports, is stated here once.</b> Levels 1 and 2
    /// are never skipped for a loop or for depth, because they were drawn before deeper levels
    /// were: an item that is its own child is drawn at both. At level 3 and below the layout skips,
    /// with everything under it, an item met again on its own path (a loop, which
    /// <see cref="AddChild(ListItem)"/> accepts), an item below this level, an item past the number
    /// a list draws below its second level, and an item it cannot lay out, and reports each skipped
    /// item once as <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/>, naming the reason.
    /// A list the document lays out as it was before the fixes <see cref="ListElement"/> names
    /// draws two levels. It reads the same items from the same walk: it reports the ones the layout
    /// would draw as <see cref="LayoutDiagnosticCode.ListIndentClampSkipped"/>, and the ones the
    /// layout skips as <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/>, so each item below
    /// the second level is reported once whichever layout the list gets. An unpaired surrogate in
    /// an embedded font is found only where text is measured, which that layout does not do, so
    /// there it counts the item, and everything under it, with the ones it did not draw.</para>
    /// <para>The layout takes the items below the second level after the decisions that were made
    /// without them: they never change which lists are laid out as their twin, which entries fit no
    /// page, or what is reported for the first two levels. Where an entry of the first two levels
    /// falls on a page does depend on what is drawn above it. A list whose layer of these items
    /// would take it past the continuation limit is laid out without the layer, and each item of it
    /// is reported once as <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/>. An item that
    /// fits no page is skipped with the items under it, and reported the same way.</para>
    /// <para><b>Do not pass</b> a chain deeper than this or a loop. 3.0 will throw
    /// <see cref="ArgumentException"/> from <see cref="AddChild(ListItem)"/>.</para>
    /// </remarks>
    public const int MaxNestingDepth = 100;

    /// <summary>The item's text.</summary>
    /// <remarks>
    /// <b>Never null.</b> A null passed to the string constructor is stored as an empty string and
    /// remembered; see the constructor for what the save does with it. White space is drawn as on
    /// <see cref="Paragraph"/>.
    /// <para>On an item built from runs this is the text of every run, concatenated in order and as
    /// stored, as <see cref="Paragraph.Text"/> is. Nothing is added at a run boundary and nothing
    /// is collapsed, whatever is drawn there.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the text holds an unpaired surrogate and is measured in an embedded
    /// font; see <see cref="TextStyle.FontRef"/>. A pair split between two runs that share one
    /// style instance is joined and does not throw. Below the second level the save skips such an
    /// item and reports it instead; see <see cref="Children"/>.
    /// </exception>
    public string Text { get; }

    /// <summary>Optional text style; when null, the item inherits one.</summary>
    /// <remarks>
    /// On a top-level item, null means the list's <see cref="ListElement.DefaultStyle"/>, then
    /// <see cref="TextStyle.Default"/>. On a child, null means the parent item's style after that
    /// same fallback. Refusals on size, leading, font and text colour are on
    /// <see cref="TextStyle"/> and are raised from the save.
    /// <para>An item that resolves to no style of its own does not take
    /// <see cref="Document.SetDefaultFont"/>. The font is then Helvetica, which is not embedded.
    /// While <see cref="Document.Conformance"/> is not
    /// <see cref="VellumPdf.Document.PdfConformance.None"/> the save reports the element as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/> in <see cref="Document.Diagnostics"/> and
    /// still saves; only <see cref="Document.StrictDiagnostics"/> refuses it. <b>Do not leave the
    /// style out</b> of an element in a PDF/A or PDF/UA document; give it a style with an embedded
    /// font. A later major version refuses an element that falls back to Helvetica under either
    /// claim.</para>
    /// <para>On an item built from runs this styles the marker and the children that set no style
    /// of their own, and none of this item's runs, because each run has its own style. The marker
    /// of a child item takes its own style, or its parent's. A run is a link only through its own
    /// style's link, as on <see cref="ListItem(IEnumerable{TextRun})"/>; a link in this style links
    /// the marker, and the marker and text of a child that inherits it.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style's size or leading is refused, or a channel of its text
    /// colour is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/>
    /// and <see cref="TextStyle.Color"/>. It is not raised for an item below the second level,
    /// which the save skips and reports; see <see cref="Children"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item below the second level.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when text in this style holds an unpaired surrogate and is measured in
    /// an embedded font; see <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item below the second level.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from here, when <see cref="Document.StrictDiagnostics"/> is set and text of the element is
    /// written as glyph 0, or the document has a conformance claim and the element writes Helvetica
    /// or another Standard 14 font; the save reports them as
    /// <see cref="LayoutDiagnosticCode.NotdefGlyph"/> and
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>.
    /// </exception>
    public TextStyle? Style { get; init; }

    /// <summary>
    /// Optional per-element language override (BCP 47 / RFC 5646, e.g. <c>"en-US"</c>).
    /// When set and the document is tagged, written as <c>/Lang</c> on the struct element.
    /// </summary>
    /// <remarks>
    /// The string is not validated: it is trimmed and written, so an ill-formed tag reaches the
    /// file. An empty or whitespace-only string is not written, and nothing is written when the
    /// document is not tagged.
    /// <para>Do not pass a tag that is not well-formed BCP 47. A later major version will refuse
    /// one.</para>
    /// </remarks>
    public string? Language { get; init; }

    /// <summary>
    /// A name that a link or an outside reference can jump to: the save adds a named destination at
    /// the first line of this list item, its marker line, whether the item is in the list or one of
    /// its children. <see langword="null"/>, the default, adds none.
    /// </summary>
    /// <remarks>
    /// The rule, the refusals and the position are those of <see cref="Paragraph.Anchor"/>. An anchor
    /// on an item below the second level that the layout draws is placed where the item is, and a
    /// link to it resolves. <b>An anchor on an item the layout does not draw is refused</b> with
    /// <see cref="InvalidOperationException"/> from the save, and so is a link to it. When the
    /// document can tell before it lays anything out, the refusal comes first and the document
    /// stays saveable: that is an item below the second level in a document that lays every list
    /// out as it was before the fixes <see cref="ListElement"/> names, a loop's repeat, an item
    /// below <see cref="MaxNestingDepth"/> levels, and an item whose style or font the walk
    /// refuses.
    /// Otherwise the refusal comes after the layout, as "never placed", and the document cannot be
    /// saved again: an item whose marker has no room, a fault only the build finds (an unpaired
    /// surrogate in an embedded font), an item that fits no page, an item past the number a list
    /// draws, the layer of a list that would take it to the continuation limit, and every item of a
    /// list laid out as its twin for a reason found during the layout.
    /// <para>A <see cref="TextStyle.LinkAnchor"/> or a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/> names an anchor; the refusals and
    /// their limits are on <see cref="TextStyle.LinkAnchor"/>. A reference prints the page this
    /// item is on.</para>
    /// </remarks>
    /// <inheritdoc cref="Paragraph.Anchor" path="/exception"/>
    public string? Anchor
    {
        get => _anchor;
        init => _anchor = AnchorNames.Validate(value);
    }

    private string? _anchor;

    /// <summary>The nested child items, or null if this item has no children.</summary>
    /// <remarks>
    /// Every level is laid out and drawn, to <see cref="MaxNestingDepth"/>; the markers and the
    /// indent of each level are on <see cref="ListElement"/>.
    /// <para><b>An item below the second level that the layout cannot lay out is skipped, with
    /// everything under it, and reported.</b> The save does not throw for it, because a list nested
    /// past two levels saved before the levels were drawn. A null text is reported as
    /// <see cref="LayoutDiagnosticCode.NullGrandchildText"/> and a null child as
    /// <see cref="LayoutDiagnosticCode.NullGrandchild"/>. A style whose size or text colour is
    /// refused, text with an unpaired surrogate in an embedded font and a font the document cannot
    /// draw are reported as <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/>, as is an item
    /// past the number a list draws below its second level, which is 100,000, an item below
    /// <see cref="MaxNestingDepth"/> levels, and a loop; see <see cref="MaxNestingDepth"/>.
    /// <see cref="Document.StrictDiagnostics"/> refuses all of them. An item of the first two levels
    /// with the same fault throws from the save, as <see cref="ListItem(string, TextStyle?)"/>
    /// describes.</para>
    /// <para>Only a list the document draws from its first item reports. A list that starts at a
    /// later item, or that a renderer of yours lays out and does not draw, reports nothing, and
    /// its items are left for a list that does report. The save visits each item below the first
    /// level of a list it reports once for a null, however many lists and second-level items reach
    /// it, so that work is linear in the items and child links you built there. An item with a null
    /// text, or a null child, is counted once in the save, under the first such list, in drawing
    /// order, that reaches it. An item under two parents, or twice under one, is drawn under
    /// each.</para>
    /// <para>A list laid out as it was before the fixes <see cref="ListElement"/> names does not
    /// draw below its second level; what it reports for the items there is on
    /// <see cref="MaxNestingDepth"/>.</para>
    /// <para>In an <see cref="ListStyle.Unordered"/> list a child is marked with U+25E6, the
    /// white bullet, when its font encodes it, and otherwise with the en dash. Symbol and
    /// ZapfDingbats, and an embedded font that has neither glyph, keep U+25E6 and draw what the
    /// font draws for a character it lacks; see <see cref="ListElement"/> for every level.</para>
    /// </remarks>
    public IReadOnlyList<ListItem>? Children => _children;

    /// <summary>Creates a list item with the given text and optional style.</summary>
    /// <remarks>
    /// A null <paramref name="style"/> is stored; <see cref="Style"/> says which style the item
    /// then inherits. An empty string is not null and is accepted.
    /// <para>A null <paramref name="text"/> is not refused by this call, because the call cannot
    /// know where the item will sit. <see cref="Text"/> becomes an empty string and the item is
    /// marked. On a top-level item, or a child of one, the save throws
    /// <see cref="ArgumentNullException"/> naming <c>text</c> when it lays the list out. On an item
    /// deeper than that the item is skipped and the list renders.</para>
    /// <para><b>Do not pass a null text.</b> Below the second level it is accepted today and
    /// reported as <see cref="LayoutDiagnosticCode.NullGrandchildText"/>, which
    /// <see cref="Document.StrictDiagnostics"/> refuses. 3.0 will throw
    /// <see cref="ArgumentNullException"/> from this constructor whatever the position.
    /// <see cref="ListElement.Add(string, TextStyle?)"/> has no such leniency: its item is always
    /// top-level, so it throws from the call.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when <paramref name="text"/> is <see langword="null"/> and the item is
    /// laid out as a top-level item or as a child of one. <c>ParamName</c> is <c>text</c>. It is not
    /// raised for an item below the second level.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the text holds an unpaired surrogate and is measured in an
    /// embedded font; see <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item below the second level.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style's size or leading is refused, or a channel of its text
    /// colour is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/>
    /// and <see cref="TextStyle.Color"/>. It is not raised for an item below the second level,
    /// except that with <see cref="Document.StrictDiagnostics"/> set, a null
    /// <paramref name="text"/> there, or a fault that
    /// <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/> reports, throws it; see
    /// <see cref="LayoutDiagnosticCode.NullGrandchildText"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item below the second level.
    /// </exception>
    public ListItem(string text, TextStyle? style = null)
    {
        HasNullText = text is null;
        Text = text ?? string.Empty;
        Style = style;
    }

    /// <summary>
    /// Creates a list item from a sequence of runs, each with its own style. <see cref="Style"/>
    /// styles the marker and the children without a style, not the runs.
    /// </summary>
    /// <remarks>
    /// <b>A null sequence, a null run and a run with a null style are refused here.</b> The first
    /// two throw <see cref="ArgumentNullException"/> and the third <see cref="ArgumentException"/>;
    /// <c>ParamName</c> is <c>runs</c> and the message of the last two names the index of the run.
    /// <see cref="TextRun"/> stores a null style, and a paragraph saves one on a run that draws no
    /// text; this constructor refuses it whatever the run's text, so an empty run needs a style
    /// too. The refusal is made here, whatever place the item later takes in a list. An empty
    /// sequence is accepted and builds an item with one empty run, as an empty string does. The
    /// sequence is copied: changing it afterwards changes nothing. A <see langword="null"/>
    /// literal binds to the string constructor, not to this one.
    /// <para>Each run is drawn in its own style. A run is a link only through its own style's
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/>, or as a
    /// <see cref="TextRun.PageReference(string, TextStyle)"/>. The annotation covers that run and
    /// also a space that opens the next run, because the space belongs to the run before it, as in
    /// a <see cref="Paragraph"/>. The marker is drawn in <see cref="Style"/>, and when that is
    /// null, in the style <see cref="Style"/> says is inherited, so set it to the style of the runs
    /// for a marker that matches them: <c>new ListItem(runs) { Style = style }</c>.</para>
    /// <para>The style of a run that draws no text, one that is empty or holds only white space,
    /// is not checked by the save: a size or colour it would refuse on a run that draws text does
    /// not throw here.</para>
    /// <para>A tagged document gets one structure element for the item content, and
    /// <see cref="Language"/> applies to all of it. <b>Per-run language is not written.</b> Do not
    /// build an item from runs in other languages expecting each to be marked as such.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> is <see langword="null"/> or contains <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A run's <see cref="TextRun.Style"/> is <see langword="null"/>. It is also raised from
    /// <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// constructor, when a run's text holds an unpaired surrogate and is measured in an embedded
    /// font; see <see cref="TextStyle.FontRef"/>. A pair split between two runs that share one
    /// style instance is joined and does not throw. The save does not raise it for an item
    /// below the second level.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style of a run that draws text has its size or leading
    /// refused, or a channel of its text colour is not finite; see
    /// <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/> and
    /// <see cref="TextStyle.Color"/>. It is not raised for an item below the second level.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when a run's style holds a <see cref="VellumPdf.Fonts.Standard14"/>
    /// value the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>. It is not raised for an item below the second level.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public ListItem(IEnumerable<TextRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        _runs = TextRunList.Copy(runs, nameof(runs), TextStyle.Default);
        Text = TextRunList.Concat(_runs);
    }

    /// <summary>The runs the item's text is drawn from, in order.</summary>
    /// <remarks>
    /// Never empty and never holds a null. An item built from runs returns them, each with its own
    /// style. An item built from a string returns one run of its text in <see cref="Style"/>, or
    /// in <see cref="TextStyle.Default"/> when that is null; that run does not show the style the
    /// item inherits from the list, which the list applies when it is laid out. The list is a
    /// read-only view of a copy: changing the sequence the constructor was given does not change
    /// it, and a cast of this property cannot change it either.
    /// <para><b>Per-run language is not written.</b> Every run is part of the one structure
    /// element of the item, and <see cref="Language"/> is the only language it carries.</para>
    /// </remarks>
    public IReadOnlyList<TextRun> Runs =>
        _runs?.AsReadOnly() ?? [new TextRun(Text, Style ?? TextStyle.Default)];

    private readonly List<TextRun>? _runs;

    /// <summary>
    /// The runs the content is drawn from: the item's own, or its text in
    /// <paramref name="inherited"/>, the style a string-built item takes from the list or its
    /// parent.
    /// </summary>
    internal IReadOnlyList<TextRun> ContentRuns(TextStyle inherited) =>
        _runs ?? [new TextRun(Text, inherited)];

    /// <summary>
    /// The runs the item was built from, or null for an item built from a string. It is the list
    /// itself, not a copy, so a caller must not change it; it exists so that a walk over every
    /// run allocates nothing. Removed in 3.0 (#688), with the check of what a list can draw.
    /// </summary>
    internal IReadOnlyList<TextRun>? OwnRuns => _runs;

    /// <summary>True when the constructor was given a null text.</summary>
    internal bool HasNullText { get; }

    /// <summary>Adds a nested child item. Returns this item.</summary>
    /// <remarks>
    /// Nothing is refused for where the child sits. A child that is this item, or holds this item
    /// below it, or a chain deeper than <see cref="MaxNestingDepth"/>, is accepted here and cut
    /// when the list is laid out; see <see cref="MaxNestingDepth"/>.
    /// <para>A null <paramref name="child"/> is not refused by this call, because the call cannot
    /// know where this item will sit in the list. It is not added: <see cref="Children"/> never holds
    /// a null. When this item is top-level the save throws <see cref="ArgumentNullException"/>
    /// naming <c>child</c> when it lays the list out. When this item is itself another item's
    /// child, or deeper, the save skips the null and reports it.</para>
    /// <para><b>Do not pass a null child.</b> Held by a child item it is skipped today and reported
    /// as <see cref="LayoutDiagnosticCode.NullGrandchild"/>, which
    /// <see cref="Document.StrictDiagnostics"/> refuses. 3.0 will throw
    /// <see cref="ArgumentNullException"/> from this call whatever the position.</para>
    /// <para><b>Do not pass</b> a child that makes a loop, or that puts an item below
    /// <see cref="MaxNestingDepth"/> levels. The save reports
    /// <see cref="LayoutDiagnosticCode.NestedListItemSkipped"/> and strict mode refuses it. 3.0
    /// will throw <see cref="ArgumentException"/> from this call.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when <paramref name="child"/> is <see langword="null"/> and this item is laid
    /// out as a top-level item. <c>ParamName</c> is <c>child</c>. It is not raised when this item is
    /// itself another item's child, whose null is skipped and reported.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, when <see cref="Document.StrictDiagnostics"/> is
    /// set and <paramref name="child"/> is <see langword="null"/> on an item that is another
    /// item's child, or deeper; see <see cref="LayoutDiagnosticCode.NullGrandchild"/>. It is also
    /// raised, with that setting, for a loop or a chain deeper than <see cref="MaxNestingDepth"/>.
    /// </exception>
    public ListItem AddChild(ListItem child)
    {
        if (child is null)
        {
            HasNullChild = true;
            return this;
        }

        _children ??= [];
        _children.Add(child);
        return this;
    }

    /// <summary>True when <see cref="AddChild(ListItem)"/> was given a null.</summary>
    internal bool HasNullChild { get; private set; }

    /// <summary>Adds a nested child item with the given text and optional style. Returns this item.</summary>
    /// <remarks>
    /// Creates the child with <see cref="ListItem(string, TextStyle?)"/> and adds it, so a null
    /// <paramref name="text"/> is handled as that constructor handles it, and the same advice
    /// applies. <b>Do not pass a null text.</b>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when <paramref name="text"/> is <see langword="null"/> and this item is laid
    /// out as a top-level item, which makes the new item a child. <c>ParamName</c> is <c>text</c>. It
    /// is not raised when this item is itself another item's child, which makes the new item a child
    /// of a child, which the save skips.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when the text holds an unpaired surrogate and is measured in an embedded
    /// font; see <see cref="TextStyle.FontRef"/>.
    /// It is raised only when this item is laid out as a top-level item.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when the style's size or leading is refused, or a channel of its text colour
    /// is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/> and
    /// <see cref="TextStyle.Color"/>. It is raised only when this item is laid out as a top-level
    /// item. With <see cref="Document.StrictDiagnostics"/> set it is also raised for a null
    /// <paramref name="text"/> on an item that is itself another item's child; see
    /// <see cref="LayoutDiagnosticCode.NullGrandchildText"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value the
    /// enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// It is raised only when this item is laid out as a top-level item.
    /// </exception>
    public ListItem AddChild(string text, TextStyle? style = null)
        => AddChild(new ListItem(text, style));
}
