// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A single item in a <see cref="ListElement"/>, with optional nested children.
/// </summary>
/// <remarks>
/// A list draws two levels by default: an item reached only as a child of a child is not laid out
/// or drawn, so nothing it holds makes the save throw, and the list says so. With
/// <see cref="Document.DrawNestedListLevels"/> on, a list the document lays out with the new layout
/// draws every level to <see cref="MaxNestingDepth"/> and refuses what it cannot draw, as it does
/// for the first two levels; <see cref="LayoutContext.DrawNestedListLevels"/> says which lists
/// those are. <b>Where a member of this type says an item below the second level is "not laid out"
/// or that a fault there is "not raised", it describes a list that draws two levels</b>; see
/// <see cref="Children"/>.
/// <para>An item holds one string, or a sequence of <see cref="TextRun"/>s that style and link
/// parts of it, as a <see cref="Paragraph"/> does; see <see cref="Runs"/>. Runs are drawn as the
/// <see cref="Paragraph"/> remarks describe, including that a run boundary draws a space only
/// where the text has one.</para>
/// </remarks>
public sealed class ListItem
{
    private List<ListItem>? _children;

    /// <summary>
    /// The deepest nesting a list draws with <see cref="Document.DrawNestedListLevels"/> on: an
    /// item
    /// at the top of a list is level 1, and an item below level <c>MaxNestingDepth</c> is refused.
    /// The value is 100.
    /// </summary>
    /// <remarks>
    /// <b>A chain below this level is refused from the save</b> when the document lays the list out
    /// with every level; <see cref="LayoutContext.DrawNestedListLevels"/> says when that is.
    /// <see cref="Document.Save(System.IO.Stream)"/> throws <see cref="InvalidOperationException"/>
    /// naming the item and its level, as it does for an item that is its own ancestor and for more
    /// than 100,000 items below the second level of one list. <see cref="AddChild(ListItem)"/>
    /// accepts all three, so the refusal comes from the save and not from the call. A list that
    /// draws two levels reads none of them and is not refused.
    /// <para><b>Do not pass</b> a chain deeper than this, a loop or a list that large with the
    /// setting on. 3.0 will throw <see cref="ArgumentException"/> from
    /// <see cref="AddChild(ListItem)"/>.</para>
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
    /// style instance is joined and does not throw. It is not raised for an item reached only as a
    /// child of a child in a list that draws two levels.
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
    /// the marker, and the marker and text of a child that inherits it, with the exceptions for a
    /// marker that <see cref="TextStyle.LinkUri"/> names.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style's size or leading is refused, or a channel of its text
    /// colour is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/>
    /// and <see cref="TextStyle.Color"/>. It is not raised for an item reached only as a
    /// child of a child in a list that draws two levels.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item reached only as a child of a child.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when text in this style holds an unpaired surrogate and is measured in
    /// an embedded font; see <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item reached only as a child of a child.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from here, when <see cref="Document.StrictDiagnostics"/> is set and text of the element is
    /// written as glyph 0, or the document has a conformance claim and the element writes Helvetica
    /// or another Standard 14 font; the save reports them as
    /// <see cref="LayoutDiagnosticCode.NotdefGlyph"/> and
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>.
    /// It is also raised then, under PDF/A-2a, for a private-use character with no
    /// <see cref="VellumPdf.Layout.Elements.TextRun.ActualText"/>
    /// (<see cref="VellumPdf.Layout.LayoutDiagnosticCode.PrivateUseWithoutActualText"/>).
    /// </exception>
    public TextStyle? Style { get; init; }

    /// <summary>
    /// Optional per-element language override, a language tag such as <c>"en-US"</c>. A file with no
    /// conformance claim is PDF 2.0, where ISO 32000-2, 14.9.2.2 names BCP 47; the PDF 1.7 file of a
    /// PDF/A-2 or PDF/UA-1 claim takes RFC 3066 (ISO 32000-1, 14.9.2.2).
    /// When set and the document is tagged, written as <c>/Lang</c> on the struct element.
    /// </summary>
    /// <remarks>
    /// The string is trimmed and written as given, so a value that is not a language tag reaches the
    /// file. A tag is a first subtag of 1 to 8 ASCII letters (A to Z, either case), then subtags of 1 to 8 ASCII
    /// letters or digits (0 to 9), each after a hyphen; no registry is read. <b>Under PDF/A-2a or PDF/UA-1
    /// the save reports such a value</b> as <see cref="LayoutDiagnosticCode.LanguageNotATag"/> when the save writes it, and <see cref="Document.StrictDiagnostics"/>
    /// refuses the save. An item below the second list level is not written while <see cref="Document.DrawNestedListLevels"/> is off, so a value there is not reported. The check runs only under a claim: a save without one is PDF 2.0, which names
    /// BCP 47, and nothing is checked. Under PDF/UA-1 a link in the item's marker stands in the
    /// <c>Lbl</c>, outside the element that carries the language, so its <c>Link</c> element carries
    /// it too. An
    /// empty or whitespace-only string is not written and is not reported, and nothing is written when the
    /// document is not tagged.
    /// <para><b>A lone UTF-16 surrogate is written as U+FFFD.</b> A <c>/Lang</c> value that holds
    /// one is written as UTF-16BE (ISO 32000-2, 7.9.2.2.1), which it cannot be part of, so the save
    /// writes U+FFFD in its place.</para>
    /// <para>Do not pass a value that is not a language tag, or a lone surrogate. A later major
    /// version will refuse them.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.
    /// It is written, and so refused, only in a tagged document.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// property, before any layout, when <see cref="Document.StrictDiagnostics"/> is set, the document claims
    /// <see cref="VellumPdf.Document.PdfConformance.PdfA2a"/> or
    /// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, and the value the save writes is not a language
    /// tag; the save reports it as <see cref="LayoutDiagnosticCode.LanguageNotATag"/>.
    /// </exception>
    public string? Language { get; init; }

    /// <summary>
    /// A name that a link or an outside reference can jump to: the save adds a named destination at
    /// the first line of this list item, its marker line, whether the item is in the list or one of
    /// its children. <see langword="null"/>, the default, adds none.
    /// </summary>
    /// <remarks>
    /// The rule, the refusals and the position are those of <see cref="Paragraph.Anchor"/>. An item
    /// below the second level is drawn only in a list laid out with every level
    /// (<see cref="LayoutContext.DrawNestedListLevels"/>), where its anchor is placed at the item
    /// and a link to it resolves.
    /// <para><b>When a check runs depends on what it needs.</b> A check that needs only the item
    /// graph runs before any layout, for every list the document may draw with the new layout:
    /// an anchor held twice, whether by two elements, by one item that a list draws twice, or by
    /// one item that two lists hold. A check that needs placement runs after the layout: an anchor
    /// that was never placed, which is how a list that became its twin during the layout (it holds
    /// an entry no page holds, at any level, or the continuation limit chooses it) shows that it
    /// did not draw the item. A document refused after the layout cannot be saved again. A list
    /// the document knows to be a twin before the layout (the setting is off, a renderer of
    /// yours holds it, or every list of the document is laid out as its twin) gets the checks of
    /// the setting off, which are those of 2.3.3: it knows the item is not drawn, so a link to
    /// its anchor is refused before the layout, and the anchor itself after it.</para>
    /// <para>The anchor of a run of the item, <see cref="TextRun.Anchor"/>, follows the same
    /// rule: an item below the second level that is not drawn leaves its runs' anchors unplaced,
    /// and a list the document knows to be its twin refuses a link to them before the layout.</para>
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
    /// <b>A list draws two levels, and the items below them are not drawn</b>, unless the document
    /// sets <see cref="Document.DrawNestedListLevels"/> and lays the list out with the new layout;
    /// <see cref="LayoutContext.DrawNestedListLevels"/> says which lists those are. A child's own
    /// <see cref="Children"/> are then neither laid out nor drawn, so a child of a child is absent
    /// from the document, and a list the document draws from its first item reports that once as
    /// <see cref="LayoutDiagnosticCode.NestedListLevelsNotDrawn"/>, which
    /// <see cref="Document.StrictDiagnostics"/> refuses. The save looks one level below the second
    /// for that, and no deeper, so nothing about a loop or a deep chain is read for that report. The save does look
    /// at the items below the second level for one more thing, in a list the document draws from
    /// its first item: a null text or a null child on such an item is reported as
    /// <see cref="LayoutDiagnosticCode.NullGrandchildText"/> or
    /// <see cref="LayoutDiagnosticCode.NullGrandchild"/>, and
    /// <see cref="Document.StrictDiagnostics"/> refuses the save. Any other content there is not
    /// reported. A list that starts at a later item, or that a renderer of yours lays out and does
    /// not draw, reports nothing, and its items are left for a list that does report. The save
    /// visits each item below the first level of a list it reports once, however many lists and
    /// second-level items reach it, so that walk is linear in the items and child links you built
    /// there. That is the walk, not the output: a list laid out with every level draws a shared item each time it is
    /// reached, so n items that share one child with n children of its own draw more than n × n items, and such a list
    /// with more than 100,000 items below its second level is refused (<see cref="Document.DrawNestedListLevels"/>).
    /// Under PDF/A-2a or PDF/UA-1 a second walk reads each item's <see cref="Language"/>, and
    /// every level of <see cref="Children"/> when <see cref="Document.DrawNestedListLevels"/> is on, including
    /// in a list the layout then draws as two levels. It keeps its
    /// own stack and expands an item once, so a loop or a chain of 100,000 items does not overflow
    /// it. For a loop, a chain of 100,000 items and 40 levels of shared children, the save does what
    /// it did before the walk existed, with the setting on and off. An item with a null text, or a null child, is counted once in the save, under the
    /// first such list, in drawing order, that reaches it.
    /// <para><b>A list laid out with every level draws every level</b>, to
    /// <see cref="MaxNestingDepth"/> levels, and tolerates nothing below the second: a null text, a
    /// null child, a size or colour that is not finite, an unpaired surrogate in an embedded font,
    /// a loop and a chain that is too deep are refused from the save, as a fault is at the first
    /// two levels (a loop at the first two levels is drawn, as before, and two levels hold no chain
    /// too deep), and the list does not report them. <b>A list laid out as it was before the fixes
    /// <see cref="ListElement"/> names refuses none of them</b> and draws two levels. The markers,
    /// indents and numbering of every level are on <see cref="ListElement"/>.</para>
    /// <para>In an <see cref="ListStyle.Unordered"/> list a child is marked with U+25E6, the white
    /// bullet, when its font encodes it, and otherwise with the en dash. Symbol and ZapfDingbats,
    /// and an embedded font that has neither glyph, keep U+25E6 and draw what the font draws for a
    /// character it lacks: for the Standard 14 fonts it is written as the character code for
    /// <c>?</c> and recorded in <see cref="Document.TextEncodingWarnings"/>. When the document
    /// draws the list the marker is not listed in <see cref="Document.Diagnostics"/>, because it is
    /// the library's text and not yours, so <see cref="Document.StrictDiagnostics"/> does not
    /// refuse a list for it.</para>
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
    /// deeper than that, a child of a child, in a list that draws two levels, the text is never
    /// laid out and the list renders.</para>
    /// <para><b>Do not pass a null text.</b> On a child of a child in a list that draws two levels
    /// it is
    /// accepted today and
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
    /// raised for an item reached only as a child of a child.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the text holds an unpaired surrogate and is measured in an
    /// embedded font; see <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item reached only as a child of a child.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style's size or leading is refused, or a channel of its text
    /// colour is not finite; see <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/>
    /// and <see cref="TextStyle.Color"/>. It is not raised for an item reached only as a
    /// child of a child in a list that draws two levels, except that with <see
    /// cref="Document.StrictDiagnostics"/> set, a null
    /// <paramref name="text"/> there throws it; see
    /// <see cref="LayoutDiagnosticCode.NullGrandchildText"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// It is not raised for an item reached only as a child of a child.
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
    /// a <see cref="Paragraph"/>. With <see cref="Document.KeepSpacesInTheirRun"/> set the space
    /// belongs to the run it is written in. The marker is drawn in <see cref="Style"/>, and when that is
    /// null, in the style <see cref="Style"/> says is inherited, so set it to the style of the runs
    /// for a marker that matches them: <c>new ListItem(runs) { Style = style }</c>.</para>
    /// <para>The style of a run that draws no text, one that is empty or holds only white space,
    /// is not checked by the save: a size or colour it would refuse on a run that draws text does
    /// not throw here. With <see cref="Document.KeepSpacesInTheirRun"/> a run of white space alone that stands
    /// between two words is checked.</para>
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
    /// reached only as a child of a child.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style of a run that draws text has its size or leading
    /// refused, or a channel of its text colour is not finite; see
    /// <see cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/> and
    /// <see cref="TextStyle.Color"/>. It is not raised for an item reached only as a child of a
    /// child.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when a run's style holds a <see cref="VellumPdf.Fonts.Standard14"/>
    /// value the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>. It is not raised for an item reached only as a child of a
    /// child.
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
    /// Children of <paramref name="child"/> are ignored; see <see cref="Children"/>.
    /// <para>A null <paramref name="child"/> is not refused by this call, because the call cannot
    /// know where this item will sit in the list. It is not added: <see cref="Children"/> never holds
    /// a null. When this item is top-level the save throws <see cref="ArgumentNullException"/>
    /// naming <c>child</c> when it lays the list out. When this item is itself another item's
    /// child, or deeper, in a list that draws two levels, its children are never laid out and the
    /// list renders.</para>
    /// <para><b>Do not pass a null child.</b> Held by a child item it is skipped today and reported
    /// as <see cref="LayoutDiagnosticCode.NullGrandchild"/>, which
    /// <see cref="Document.StrictDiagnostics"/> refuses. 3.0 will throw
    /// <see cref="ArgumentNullException"/> from this call whatever the position.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this call, when <paramref name="child"/> is <see langword="null"/> and this item is laid
    /// out as a top-level item. <c>ParamName</c> is <c>child</c>. It is not raised when this item is
    /// itself another item's child in a list that draws two levels, whose own children are never
    /// laid out. A list laid out with every level refuses the null there too.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this call, when <see cref="Document.StrictDiagnostics"/> is
    /// set and <paramref name="child"/> is <see langword="null"/> on an item that is another
    /// item's child, or deeper; see <see cref="LayoutDiagnosticCode.NullGrandchild"/>.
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
    /// of a child, and that is never laid out in a list that draws two levels.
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
