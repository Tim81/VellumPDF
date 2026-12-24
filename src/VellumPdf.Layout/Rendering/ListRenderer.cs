// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Renders a <see cref="ListElement"/> by expanding each item into a marker paragraph
/// and a content paragraph, then paginating item-by-item.
/// The marker is drawn in the gutter (left of the indent); the content is indented.
/// Nested items get an additional indent level.
/// </summary>
/// <remarks>
/// A list draws two levels, and every level when <see cref="Document.DrawNestedListLevels"/> is
/// on and the document lays the list out with the new layout; see
/// <see cref="LayoutContext.DrawNestedListLevels"/> and <see cref="ListItem.Children"/>.
/// <para><b>In a tagged document the pieces of a split list are one <c>L</c></b>, and an item that a
/// page end cuts is one <c>LI</c> with one <c>LBody</c>. A piece joins them, and a tagged save
/// refuses what was drawn, by the rules <see cref="ParagraphRenderer"/> states for the pieces of a
/// paragraph.</para>
/// </remarks>
public sealed class ListRenderer : IRenderer, IPageBreakSource, IKeepSource, IPlacementSource, IContinuationTwin, IDeferredRefusal, ISpaceAfterSource
{
    private readonly ListElement _list;

    // A list is placed two ways. The new layout gives an entry's text a width where the indent left
    // it none (#476) and moves an entry that does not fit what is left of a page whole to the next
    // one (#685). The twin is the layout it had before both: no gutter narrowed, no entry moved.
    // The document uses the new layout only for a call it addresses to this instance, once it has
    // decided the continuation limit (#686). Under any other context, for a list that holds an
    // entry no page holds, and for every list of a document that holds a renderer of the caller's,
    // an entry whose font it cannot draw or an element after a list near the limit
    // (ListLayoutRun), the list lays out as its twin. The twin, the delegation below and
    // everything that exists for them are 2.x compatibility devices, removed in 3.0 (#688), which
    // lays a list out one way.
    //
    // Which entries a layout reads is the rule on Layout (#691), for the list and for its twins.
    // The document's own calls lay out the list or the twin Unclamped returns, and the calls a
    // renderer of the caller's makes lay out the held twin.
    /// <summary>
    /// The list laid out as it was before the clamp and the moving of entries: no gutter is
    /// narrowed, so an entry whose text has no width keeps its marker and loses its text, and no
    /// entry is moved. The same object on every call.
    /// </summary>
    internal ListRenderer Unclamped()
    {
        _twin ??= new ListRenderer(_list, _startItem, _partialContentOverrideAtStart) { _unclamped = true, _resumed = _resumed, _origin = Origin };

        // The entries that fit no page are known once this list has built its entries in this
        // save, which the twin is asked for only after. The entries the clamp would have narrowed
        // the twin counts itself, from the same gutters.
        _twin._unplaceable = UnplaceableThisSave();
        return _twin;
    }

    // The twin for a call the document did not make, which a renderer of the caller's holds. It is
    // a separate instance so that its entries and its placement are the ones a list that the
    // document never called would have, and so that nothing the document placed reaches it.
    // Removed in 3.0 (#688), with the twin.
    private ListRenderer HeldTwin() =>
        _heldTwin ??= new ListRenderer(_list, _startItem, _partialContentOverrideAtStart) { _unclamped = true, _resumed = _resumed, _origin = Origin };

    private bool[]? UnplaceableThisSave() =>
        _built is { } built && built.Save == ListLayoutRun.CurrentSave ? built.Unplaceable : null;

    IRenderer IContinuationTwin.Twin() => Unclamped();

    // Whether the words of the entries end where 2.3.3 ended them. Removed in 3.0 (#688).
    private bool _splitAs233;

    // An upper bound on the continuations of the placement the document is about to make, from the
    // entries it lays out, wrapped as that layout wraps them. 0 where there is no copy to place
    // instead: a start item counts entries of this version's split. Removed in 3.0 (#688).
    internal long LinesAt(LayoutContext context)
    {
        // A piece keeps the entries of the layout that made it, so none is built for it here.
        if (_isPiece || _startItem != 0 || _partialContentOverrideAtStart is not null) return 0;

        var laid = ListLayoutRun.Current is { AllAsTwin: true } && !_unclamped ? Unclamped() : this;
        var area = context.Area.Deflate(_list.Margins);
        if (area.IsEmpty) return 0;

        var items = laid.EnsureBuilt(
            area.Width, context.DrawNestedListLevels, context.BreakLongWordsAtPlaces, context.KeepSpacesInTheirRun).Items;
        return laid.UnitBound(area.Width, items) + (_list.Caption is null ? 0 : 2);
    }

    internal ListRenderer? SplitAs233Copy() =>
        _isPiece || _startItem != 0 || _partialContentOverrideAtStart is not null
            ? null
            : new ListRenderer(_list)
            {
                _unclamped = true,
                _splitAs233 = true,
                _origin = Origin,
                // What this list would report: why the document lays every list out as its twin, where
                // it does, and else the limit.
                _handoff = ListLayoutRun.Current is { AllAsTwin: true } run ? AllListsFor(run) : TwinPlacement.Limit,
                _unplaceable = UnplaceableThisSave(),
            };

    Exception? IDeferredRefusal.Refusal => _built?.DeepRefusal;

    // One entry of the flattened list: the marker and the text paragraph of an item or a child.
    // Clamped is set when BuildItems narrowed the gutter. MarkerStyle is the style the entry's
    // marker is set in, which the entry's drawability reads together with its runs. ClampCounted is
    // set on the twin for an entry BuildItems counted in ClampSkipped, so that an entry whose
    // marker is also cut at a page end is not counted a second time as a move.
    private readonly record struct Entry(
        ParagraphRenderer Marker,
        ParagraphRenderer Content,
        ListItem Item,
        bool Clamped,
        TextStyle MarkerStyle,
        bool ClampCounted = false,
        int Level = 1);

    // One build of the entries, with every count and verdict that is read from them. A layout that
    // finds the entries built in another save replaces the whole object, and never changes the
    // one it replaces, because the pieces an earlier layout returned still hold it.
    private sealed class Built(
        long save,
        bool atPlaces,
        bool ownRunSpaces,
        List<Entry> items,
        int indentClamped,
        int clampSkipped,
        ReferenceReads? reads,
        bool nested = false,
        int levelsNotDrawn = 0,
        Exception? deepRefusal = null)
    {
        // The value of LayoutContext.BreakLongWordsAtPlaces the entries are bound to.
        internal bool AtPlaces { get; } = atPlaces;

        // And of LayoutContext.KeepSpacesInTheirRun.
        internal bool OwnRunSpaces { get; } = ownRunSpaces;

        // The value of LayoutContext.DrawNestedListLevels the entries were built under, which every
        // later layout of this build, and of the pieces that share it, must carry.
        internal bool Nested { get; } = nested;

        // The number of items of the second level that hold children, in a list that draws two
        // levels: with the setting off, and a twin whatever the setting. The piece that starts the
        // list reports it once. Zero in a list drawn with every level.
        internal int LevelsNotDrawn { get; } = levelsNotDrawn;

        // What the build of the levels below the second refused, kept until the list is known not
        // to be laid out as its twin: the twin reads two levels and refuses nothing below them.
        internal Exception? DeepRefusal { get; set; } = deepRefusal;

        // The labels of the page references the entries were built from, or null when they hold
        // none. A layout that finds one of them changed builds the entries again, so the gutter and
        // the wrap are those of the label the list now holds.
        internal ReferenceReads? Reads { get; } = reads;

        // The save that built the entries, as a number and not the run, so that a renderer a caller
        // keeps does not keep the document of that save alive.
        internal long Save { get; } = save;

        internal List<Entry> Items { get; } = items;

        // The number of entries whose gutter BuildItems clamped, which Draw reports when it draws
        // the list from its first entry.
        internal int IndentClamped { get; } = indentClamped;

        // On the twin, the number of entries the clamp would have narrowed, counted from the same
        // gutters. The piece that starts the list reports it, with the entries the twin places
        // where the new layout would have moved them, as ListIndentClampSkipped when the document
        // chose the twin for a reason that gives the twin's placement a report.
        internal int ClampSkipped { get; } = clampSkipped;

        // Whether the entries have been tried on an empty page, and what that found. When any
        // entry fits no page the list lays out as its twin (WholeAsMain). Unplaceable marks the
        // entries that fit none, by index, and the twin reports them from Draw.
        internal bool PlaceabilityKnown { get; set; }

        internal bool WholeAsMain { get; set; }

        internal bool[]? Unplaceable { get; set; }
    }

    // The entries of the list as the save in progress built them. Shared by the pieces a split
    // returns, which carry the entries they continue.
    private Built? _built;

    // True on a piece a split returns. A piece continues the entries of the layout that made it, so
    // it never builds its own.
    private bool _isPiece;

    // The elements this piece shares with the other pieces of its list in a tagged document, and
    // its place among them. Null until the list is split.
    private SplitListTags? _tags;
    private int _pieceNumber;

    // Pagination window
    private readonly int _startItem;
    private int _endItem;   // exclusive

    // When non-null, the content renderer for _startItem is replaced with this
    // overflow renderer (carries the mid-item state from the previous page).
    private readonly ParagraphRenderer? _partialContentOverrideAtStart;

    private LayoutBox _occupied;

    // The caption of the list, in the piece that starts it and in no other. Set by LayOut, which
    // lays the entries out below it, and carried to the piece that is drawn.
    private CaptionBlock? _caption;

    // True on the twin Unclamped returns, and on every piece a split of it hands on: BuildItems
    // then leaves every gutter as it was before the clamp existed and Layout moves no entry, so the
    // twin lays the list out as it was laid out without either.
    private bool _unclamped;

    // Why a list is the twin, as far as the document is concerned. A twin that a caller's renderer
    // holds, one that the caller laid out before the save, and one a continuation probe lays out
    // were not placed by the document and report nothing. AllLists is the document-wide rule of
    // ListLayoutRun with the causes that applied added as bits: the document held an entry it
    // cannot draw, an element after a list near the limit, or a renderer of the caller's.
    private enum TwinPlacement : byte
    {
        Held = 0,
        Document,
        Limit,
        AllLists = 8,
    }

    private const byte AllListsFont = 1;
    private const byte AllListsNearLimit = 2;
    private const byte AllListsRenderer = 4;

    // How the document placed this twin, read from the context of the last Layout and carried by
    // the pieces a split hands on. Document is a list the document placed as its twin without
    // deciding it: a list that holds an entry no page holds, which reports its dropped entries.
    // Limit is the continuation limit's decision, and the AllLists values the document-wide rules
    // of ListLayoutRun, with a bit for each rule that applied (an entry in a font the document
    // cannot draw, an element after a list near the limit, a renderer of the caller's); all of
    // them report ListIndentClampSkipped by the rule LayoutDiagnosticCode.ListIndentClampSkipped
    // states.
    private TwinPlacement _placement;

    // What the list that built this twin tells it before each call: how that list was called. Set
    // by LayOutAsTwin, and read by the twin's own Layout.
    private TwinPlacement _handoff;

    // On the twin of a list the document placed (not Held or Document), the number of entries this
    // piece began that the new layout would have moved to the next page, and the twin placed where
    // they fell. Every Layout of the piece sets it again, so a measuring pass and a drawing pass
    // leave one count, and Draw reads it on the piece the document draws, which is once per
    // placement. Removed in 3.0 (#688), with the twin.
    private int _moveSites;

    // Whether the layout that made this renderer or piece began at the list's first entry. A
    // renderer built to start at a later entry reports no skipped clamp or move, as it reports no
    // ListIndentClamped, because the document never walked the entries before it. The pieces a
    // split returns carry the answer of the layout that made them. Removed in 3.0 (#688), with the
    // twin.
    private bool _fromFirstEntry;

    // A start past the last entry draws nothing, and a negative one is refused when the list has
    // entries, so neither names a first drawn entry for the anchor. Start 0 is the list's own top,
    // which is where an empty list's anchor has always been.
    private bool DrawsAnEntryOrIsTheStart(Built built) =>
        _startItem == 0 || (_startItem > 0 && _startItem < built.Items.Count);

    // Set on the overflow a split makes, and carried by what is made from it: a renderer the caller
    // built, and the split pieces and twins made from it, are not resumed, so they report the
    // list's anchor at the first entry they draw, which is entry _startItem (#825).
    private bool _resumed;

    // The renderer a caller built that this one is a split, overflow or twin of; null on that one
    // itself. A start past the first entry places the anchor only when the plan walked that
    // renderer (#825).
    private ListRenderer? _origin;

    private ListRenderer Origin => _origin ?? this;

    // The twin Unclamped hands out, built once so the measuring and the drawing pass place the same
    // object.
    private ListRenderer? _twin;

    // Set when the last Layout call was answered by a twin: because the context was not one the
    // document addressed to this list, because an entry of the list fits no page, or because the
    // document keeps every list as its twin. The document draws and asks for placements on the
    // instance it called, so Draw and ReportPlacements hand the call on to it. It is the twin
    // Unclamped returns for a call the document made, and the held twin for any other.
    private ListRenderer? _delegate;

    // On a piece a split hands on, set when the piece takes the placement of the call that made it
    // (_placement) and does not read it again from the context. A piece the document calls itself
    // is addressed to the document whether or not the list it came from was, so reading the
    // context turns a piece of a held list into a placed one. Held then stays what the call that
    // made the piece said, and is not confused with a twin nobody handed a placement.
    private bool _placementInherited;

    // The entries of this list that fit no page, by index, as the list that handed the call to
    // this twin found them in this save. Carried by splits, which share the entries. Null when
    // that list has not found any, which includes a twin the document placed with no such list.
    private bool[]? _unplaceable;

    // The twin for a call the document did not address to this list, where a renderer of the
    // caller's holds it. Built once, like _twin.
    private ListRenderer? _heldTwin;

    // The height Layout offered each item it visited, indexed by the item's offset from the start
    // item. Draw offers the same height: it lays the item out a second time, a paragraph's line
    // count is a floor of the height it is given, and Bottom - y can come out one rounding step
    // short of the height Layout tracked, which drops the item's last line. Null until Layout has
    // run on this renderer or the one it was split from.
    private List<double>? _offered;
    // The value Layout read, which Draw's re-layout of the entries reads again.
    private bool _fitExact;

    // The y each visited item starts at, indexed like _offered. It is where an item's anchor lands.
    private List<double>? _tops;

    // The anchored runs whose lines Layout placed, with the entry each belongs to. It is read from
    // the entry's content renderer as Layout leaves it and kept here, because that renderer is
    // shared by every piece of the list and is laid out again by the probes and by Draw, so what it
    // holds when the placements are reported is not what this piece placed. Null when no placed
    // line holds an anchor.
    internal List<(int Entry, ParagraphRenderer.PlacedRunAnchor Anchor)>? _runAnchors;

    /// <summary>Creates a renderer for the list, optionally starting at <paramref name="startItem"/> for pagination.</summary>
    /// <remarks>
    /// <paramref name="startItem"/> counts each child as an entry after its parent, so a start of 1
    /// on a list whose first item has children begins at that item's first child. With
    /// <see cref="LayoutContext.DrawNestedListLevels"/> on it counts every level, in the order the
    /// list draws them; the twin counts two. A negative start
    /// throws <see cref="ArgumentOutOfRangeException"/> from <see cref="Layout"/> only when the
    /// area is not empty and the list has items. An empty area returns
    /// <see cref="LayoutResult.Nothing()"/> first. A start past the last entry returns
    /// <see cref="LayoutResult.Full"/> occupying no height. A negative start on an empty list also
    /// returns <see cref="LayoutResult.Full"/> occupying no height, and <see cref="Draw"/> then
    /// throws <see cref="ArgumentOutOfRangeException"/>.
    /// A null <paramref name="list"/> is refused here. A renderer that starts after the first
    /// entry still clamps an entry's gutter, and does not report that; see
    /// <see cref="LayoutDiagnosticCode.ListIndentClamped"/>. When the document lays it out as its
    /// twin it reports no skipped clamp or move either, see
    /// <see cref="LayoutDiagnosticCode.ListIndentClampSkipped"/>.
    /// <para><b>The list's caption is drawn only by a renderer that starts at the first entry.</b>
    /// With a later start it is not drawn, and under <see cref="Document.CaptionNumbering"/> that
    /// placement takes no number and advances no count, and a
    /// <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> to it is refused by the save.
    /// Two renderers of one list that both draw its
    /// caption are refused when it is numbered; see <see cref="Elements.CaptionNumbering"/>.</para>
    /// <para><b>An anchored list started at an entry from 1 on is placed at the first entry this
    /// renderer draws,</b> when this renderer is one the document is given, or a piece the document
    /// splits from one. For such a start the document drops the report of a renderer it was not
    /// given, such as one inside an <see cref="IRenderer"/> of yours, and of a piece you split off a
    /// renderer of yours and add, so the destination stays with a renderer it was given, if there
    /// is one; a piece you split off and add is refused as before. At start 0 nothing changed: a
    /// renderer inside one of yours still places the destination. An instance you both add and
    /// wrap is one the document was given, so its report counts wherever it is drawn first.
    /// <b>A start past the last entry places none,</b> so <see cref="Document.Save(Stream)"/> throws
    /// <see cref="InvalidOperationException"/> saying the anchor was never placed.</para>
    /// <para>Do not pass a start outside the list's entries, which count each child after its
    /// parent. 3.0 will throw from this constructor.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="list"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(Stream)"/>, not from this call, for an anchored list
    /// whose start is past the last entry.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from <see cref="Layout"/>, when <paramref name="startItem"/> is negative, the
    /// list has items, and the area is not empty. On an empty list it is raised from
    /// <see cref="Draw"/> instead.
    /// </exception>
    public ListRenderer(ListElement list, int startItem = 0)
    {
        ArgumentNullException.ThrowIfNull(list);
        _list = list;
        _startItem = startItem;
    }

    // Explicit, because the renderer is a public class and an implicit member would be public API.
    // The mode belongs to the element, so a renderer added through Document.Add(IRenderer) honours
    // it as well.
    PageBreakMode IPageBreakSource.BreakBefore => _list.BreakBefore;

    // Explicit, because a public renderer would otherwise gain a public member. The gap belongs to
    // the element, so a renderer added through Document.Add(IRenderer) honours it as well.
    double ISpaceAfterSource.SpaceAfter => _list.SpaceAfter;

    bool IKeepSource.KeepWithNext => _list.KeepWithNext;

    bool IKeepSource.KeepTogether => _list.KeepTogether;

    // Explicit, as above. The list's anchor is its first placed line and an item's anchor is the
    // line it starts on, so a piece reports an item only when that item starts in it: the item a
    // continuation resumes began on an earlier page and was reported there, and the pieces that
    // follow report from the item they start at.
    void IPlacementSource.ReportPlacements(PlacementSink sink)
    {
        // The document asks the instance it called, and a list the twin laid out is that twin's.
        // Removed in 3.0 (#688).
        if (_delegate is { } delegated)
        {
            ((IPlacementSource)delegated).ReportPlacements(sink);
            return;
        }

        if (_built is not { } built) return;

        // The destination is the top of the unit, so a caption placed before the items is in view.
        if (!_resumed && DrawsAnEntryOrIsTheStart(built) && _list.Anchor is { } listAnchor)
            sink.ReportAnchor(_list, listAnchor, WithCaption(_occupied), walkedOrigin: _startItem > 0 ? Origin : null);
        _caption?.ReportPlacements(sink);

        for (var i = _startItem; i < _endItem; i++)
        {
            if (i == _startItem && _partialContentOverrideAtStart is not null) continue;
            if (built.Items[i].Item.Anchor is not { } anchor) continue;
            sink.ReportAnchor(
                built.Items[i].Item, anchor, new LayoutBox(_occupied.X, _tops![i - _startItem], _occupied.Width, 0));
        }

        if (_runAnchors is not { } placed) return;
        foreach (var (entry, runAnchor) in placed)
            sink.ReportRunAnchor(runAnchor.Run, built.Items[entry].Item, runAnchor.Name, runAnchor.Box);
    }

    // The anchored runs on the lines of this entry's content that the last Layout of its renderer
    // placed.
    private static void CollectRunAnchors(
        ParagraphRenderer content, int entry, ref List<(int Entry, ParagraphRenderer.PlacedRunAnchor Anchor)>? into)
    {
        foreach (var placed in content.RunAnchorsPlaced())
            (into ??= []).Add((entry, placed));
    }

    internal ListElement Element => _list;

    /// <summary>
    /// Whether a renderer made with this start item draws the list's caption: only the one that
    /// starts at the first item does. Read by the caption numbering before any layout, so it
    /// states what <see cref="Layout"/> does with the caption and must change with it.
    /// </summary>
    internal bool DrawsCaptionAtStart => _startItem == 0 && _partialContentOverrideAtStart is null;

    private ListRenderer(ListElement list, int startItem, ParagraphRenderer? partialContentOverride)
    {
        _list = list;
        _startItem = startItem;
        _partialContentOverrideAtStart = partialContentOverride;
    }

    // ── Phase 1: Layout ───────────────────────────────────────────────────────

    /// <summary>Paginates the list item-by-item, splitting at item boundaries on overflow; handles mid-item splits by chaining content overflow renderers.</summary>
    /// <remarks>
    /// See the constructor for a negative or past-end start. Overflow splits at an item, or
    /// mid-item when a paragraph does. An item whose marker or text does not fit what is left of a
    /// page moves whole to the next page; see <see cref="ListElement"/>.
    /// <para><b>The two fixes of #476 and #685, the clamp of an entry's text width and the moving
    /// of entries, apply only to a list the document lays out itself.</b> A list laid out through a
    /// context the document did not build for this instance is laid out as it was before them, with
    /// no gutter narrowed and no entry moved. That is a context from the public
    /// <see cref="LayoutContext"/> constructor, one from <see cref="LayoutContext.WithArea"/>, and
    /// the one a renderer of yours passes on or makes when it lays a <see cref="ListRenderer"/> out
    /// from its own <see cref="IRenderer.Layout"/>. Neither fix changes the page-continuation
    /// limit's verdict on the entries it reads, which the rule below names. A list that holds
    /// an entry no page holds is laid out that way too, so is a list the document would otherwise
    /// take past that limit, and so is every list of a document that holds a renderer of yours, a
    /// font it cannot draw, or an element after a list that can need about as many continuations
    /// as the limit allows; see <see cref="ListElement"/>,
    /// <see cref="LayoutDiagnosticCode.ListEntryPartDropped"/> and
    /// <see cref="LayoutDiagnosticCode.ListIndentClampSkipped"/>, which says when such a list
    /// reports. A list that your renderer holds reports neither: the document did not place it.
    /// That holds for the pieces of the list too, when your renderer returns the list's own result
    /// and the document calls a piece itself.</para>
    /// <para><b>A list is laid out from the items it holds in the save that lays it out, except a
    /// piece a split returned, which keeps the entries of the layout that made it.</b> The entries
    /// are built for a save and for each kind of call, from the items the list holds then, at the
    /// width of the first layout of that kind in that save, and every later layout of that kind in
    /// the save uses them: the measuring pass, the drawing pass and a second placement of the same
    /// renderer. The kinds are the document's own calls, and the calls a renderer of yours makes
    /// through a context the document did not build for the list. Another call to <c>Save</c>, on
    /// this document or another, builds them again, so a renderer you reuse draws what a new
    /// renderer for the same list draws: an item or a child added since is laid out and drawn, text
    /// that wraps differently at the new width wraps there, and an item that a new renderer's save
    /// refuses, such as one with a null text or a size or colour the layout refuses, makes this
    /// save throw as well. A piece reads the entries of the layout that made it, whichever save
    /// lays it out, so an item added since is not in it. <b>Do not</b> keep a piece across saves,
    /// add one to a document after the list changed, or rely on what a layout made outside any
    /// save reads: 3.0 keeps no layout state between calls (#696). A child whose layout for
    /// a placement answers <see cref="LayoutResult.Outcome.Nothing"/> draws nothing there.</para>
    /// <para><b>A document that holds a renderer of yours lays every list out as it was before the
    /// fixes.</b> That is any renderer that is not one of this library's own, added with
    /// <see cref="Document.Add(IRenderer)"/>, wherever it sits and whether or not it holds a list.
    /// A <see cref="ListRenderer"/>, a <see cref="ParagraphRenderer"/> or another renderer this
    /// library ships is the library's own, and so is the barcode renderer. The document decides
    /// this once, from what was added, before it lays anything out, so the pass that counts pages
    /// for a header or footer and the pass that draws lay each list out the same way. The library
    /// cannot read where your renderer starts or what it lays out, and a list that moved ahead of
    /// it can change whether the document saves. A list the document places this way reports
    /// <see cref="LayoutDiagnosticCode.ListIndentClampSkipped"/> as that code describes, naming
    /// this cause. <b>Do not</b> rely on where a list lands in such a document: 3.0 lays a list
    /// out one way, whatever called it (#688).</para>
    /// <para>With <see cref="ListElement.Caption"/> set, the renderer that starts the list lays the
    /// caption out at the list's content width, reserves its height and gap above the first entry,
    /// and draws it, on the twin and under a renderer of yours as well. The first entry moves to
    /// the next page with the caption when the two do not fit together, and a call at the top of a
    /// page that cannot hold them answers <see cref="LayoutResult.Outcome.Nothing"/>, which the
    /// save refuses. Do not rely on which message the refusal gives; the remarks of
    /// <see cref="Caption"/> say why. Every later piece is laid out without it.</para>
    /// <para>When the document calls this method, the exceptions it lists reach you from the
    /// save. A list added with <see cref="Document.Add(ListElement)"/> never starts at a negative
    /// item, so <see cref="ArgumentOutOfRangeException"/> reaches the save only from a renderer
    /// you construct with a negative start and add yourself.</para>
    /// <para><b>A page reference in an item is read when the entries are built, and the entries are
    /// built again when a label they read has changed.</b> The gutter, the wrap and the position of
    /// the text are then those of the label the list now holds, as for the same text written as a
    /// literal. A reference laid out outside a save is refused with
    /// <see cref="InvalidOperationException"/> naming the anchor.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The start item is negative, the list has items, and the area is not empty. The parameter
    /// name is <c>startItem</c>, the name of the constructor parameter.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An item's <see cref="TextStyle.FontSize"/> or <see cref="TextStyle.Color"/> is refused; see
    /// those members.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Text this method measures in an embedded font holds an unpaired surrogate; see
    /// <see cref="TextStyle.FontRef"/>. It is also raised, by <see cref="VellumPdf.Canvas.PdfCanvas"/>,
    /// when a <c>NaN</c> or negative-infinity <see cref="ListElement.Indent"/> or a non-finite edge of
    /// <see cref="ListElement.Margins"/> would be written; see <see cref="Document"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// An item holds a page reference and this method runs outside a save; see the remarks.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// An item has a null child or a null text where it is drawn; see <see cref="ListItem"/>.
    /// </exception>
    public LayoutResult Layout(LayoutContext context)
    {
        _fitExact = context.FitExactHeights;
        // Removed in 3.0 (#688), which lays a list out one way under every context. A context the
        // document did not address to this instance gets the twin, which is what the list was
        // before the fixes, and so does every list once the document's scan found a cause
        // (ListLayoutRun). The pieces a split of the twin returns are twins, so the rest of the
        // placement is as well.
        if (!_unclamped)
        {
            var run = ListLayoutRun.Current;
            if (run is { AllAsTwin: true }) return LayOutAsTwin(context, AllListsFor(run));
            if (context.ModeFor(this) == ContinuationMode.Twin || !IsCalledByDocument(context))
                return LayOutAsTwin(context, TwinPlacement.Document);
        }

        _delegate = null;
        return LayOut(context);
    }

    private static TwinPlacement AllListsFor(ListLayoutRun run) =>
        (TwinPlacement)((byte)TwinPlacement.AllLists
            | (run.FoundUndrawable ? AllListsFont : 0)
            | (run.FoundNearTheLimit ? AllListsNearLimit : 0)
            | (run.FoundCallerRenderer ? AllListsRenderer : 0));

    // The 207 of a list the document-wide rule turned into its twin names every cause that applied.
    private static string AllListsMessage(TwinPlacement placement)
    {
        var causes = new List<string>(3);
        var bits = (byte)placement & ~(byte)TwinPlacement.AllLists;
        if ((bits & AllListsFont) != 0) causes.Add("a list entry in a font it cannot draw");
        if ((bits & AllListsNearLimit) != 0)
            causes.Add(
                "an element after a list that can need about as many page continuations as one element may use");
        if ((bits & AllListsRenderer) != 0) causes.Add("a renderer of yours");
        var named = causes.Count == 1
            ? causes[0]
            : string.Join(", ", causes.GetRange(0, causes.Count - 1)) + " and " + causes[^1];
        return "The document holds " + named + ", so this list was laid out as it was before two fixes, and "
            + "an entry of it that they would have changed was left as it was: the text of an entry was not "
            + "given a width, or an entry that does not fit what is left of a page was not moved to the next page.";
    }

    // The 209 of a list that draws two levels. With the setting off that is the reason. With it on
    // the list was laid out as its twin, and the message names why where the document knows.
    private string LevelsNotDrawnMessage(bool setting)
    {
        if (!setting)
            return "A list holds items below its second level, which are not drawn because "
                + "Document.DrawNestedListLevels is off.";

        var why = _placement switch
        {
            TwinPlacement.Limit => "the continuation limit chose that layout",
            TwinPlacement.Document => "an entry of the list fits no page",
            TwinPlacement.Held => "a renderer of yours lays the list out",
            _ => AllListsReasons(_placement),
        };
        return "A list holds items below its second level, which are not drawn: it was laid out as it was "
            + "before the fixes ListElement names, which draws two levels, because " + why + ".";
    }

    private static string AllListsReasons(TwinPlacement placement)
    {
        var causes = new List<string>(3);
        var bits = (byte)placement & ~(byte)TwinPlacement.AllLists;
        if ((bits & AllListsFont) != 0) causes.Add("a list entry is in a font the document cannot draw");
        if ((bits & AllListsNearLimit) != 0)
            causes.Add("an element after a list can need about as many page continuations as one element may use");
        if ((bits & AllListsRenderer) != 0) causes.Add("the document holds a renderer of yours");
        return causes.Count == 0 ? "the document chose that layout" : string.Join(" and ", causes);
    }

    private const string LimitMessage =
        "Laying the list out with the text of its entries given a width, or with the entries that do not fit "
        + "moved to the next page, would have taken more page continuations than one element may use, so the "
        + "list was laid out as it was before both, and an entry of it that they would have changed was left "
        + "as it was.";

    // The twin lays the list out and this instance answers for it afterwards: the document draws
    // and asks for placements on the instance it called, and a Full result names no renderer. The
    // twin reports only for a list the document placed, so a list a caller's renderer holds, which
    // this instance is told apart from by the context, is handed over as held.
    // Removed in 3.0 (#688).
    private LayoutResult LayOutAsTwin(LayoutContext context, TwinPlacement placement)
    {
        // A call the document makes and a call a renderer of the caller's makes lay out two
        // instances, so each builds the entries for its own kind of call and neither reads what
        // the other placed.
        var twin = IsCalledByDocument(context) ? Unclamped() : HeldTwin();
        _delegate = twin;
        twin._handoff = IsCalledByDocument(context) && context.IsAddressedByDocument(this)
            ? placement
            : TwinPlacement.Held;

        // A piece laid out as its twin still shares its list's elements.
        (twin._tags, twin._pieceNumber) = (_tags, _pieceNumber);
        return twin.Layout(context);
    }

    // Whether the document called this instance with the context in the save in progress, which is
    // the one thing that tells the document's own call from a renderer of the caller's that holds
    // the list. The session names the instance the document called, in probes as well. A context
    // that a renderer of the caller's kept from an earlier save still names the instance, and its
    // save is not this one, so it is not the document's call.
    private bool IsCalledByDocument(LayoutContext context) =>
        context.Session is { } session && ReferenceEquals(session.Called, this)
            && session.Save == ListLayoutRun.CurrentSave;

    // The context of a child that this list lays out in its own mode: the new layout hands a child
    // a context addressed to it, and the twin hands it the one a narrowed area gives, which is what
    // the twin did before the document addressed anything.
    private LayoutContext ChildContext(LayoutContext context, ParagraphRenderer child, LayoutBox area) =>
        _unclamped ? context.WithArea(area) : context.Address(this, child, area);

    // The box a piece answers with: the entries' box, and the caption above it when the piece shows
    // one.
    private LayoutBox WithCaption(LayoutBox body) =>
        _caption is { } caption ? new LayoutBox(body.X, caption.Y, body.Width, body.Bottom - caption.Y) : body;

    private const string CaptionDoesNotFit =
        "The list's caption and its first item do not fit the content height of an empty page " +
        "together.";

    // The entries of the save in progress, built on the first call that needs them.
    private Built EnsureBuilt(double areaWidth, bool nested, bool atPlaces, bool ownRunSpaces)
    {
        if (_built is null || _built.Save != ListLayoutRun.CurrentSave
            || (_built.Reads is { } reads && !reads.IsCurrent()))
        {
            _built = BuildItems(areaWidth, nested, atPlaces, ownRunSpaces);
        }

        return _built;
    }

    private LayoutResult LayOut(LayoutContext context)
    {
        var area = context.Area.Deflate(_list.Margins);
        _caption = null;
        if (area.IsEmpty) return LayoutResult.Nothing();

        // How the document placed this instance is read on every call, for the pieces the call
        // returns. A twin the document called itself was chosen by its limit decision; one a list
        // handed the call to carries what that list was told.
        if (_unclamped)
        {
            _placement = context.IsPlacedAsTwin(this) ? TwinPlacement.Limit
                : _handoff != TwinPlacement.Held ? _handoff
                : _placementInherited ? _placement
                : context.IsAddressedByDocument(this) ? TwinPlacement.Document
                : TwinPlacement.Held;
        }

        // The entries are built from the items the list holds now, at the width of the first layout
        // of this save, and kept for the rest of it. A layout in another save builds them again
        // and replaces them, so nothing an earlier save placed is drawn. A piece continues the
        // entries of the layout that made it.
        if (!_isPiece) EnsureBuilt(area.Width, context.DrawNestedListLevels, context.BreakLongWordsAtPlaces, context.KeepSpacesInTheirRun);

        var built = _built!;
        if (built.Nested != context.DrawNestedListLevels)
            throw new InvalidOperationException(
                "A list renderer, or a piece it was split into, was first laid out with "
                + "LayoutContext.DrawNestedListLevels = " + (built.Nested ? "true" : "false")
                + " in this save and cannot be laid out with the other value, because its entries belong "
                + "to one setting. Lay the list out under contexts that carry one value.");
        var items = built.Items;

        // BuildItems bound every entry to one value, so a layout that carries the other one is
        // refused at the first entry, whichever entries it goes on to read.
        if ((built.AtPlaces != context.BreakLongWordsAtPlaces || built.OwnRunSpaces != context.KeepSpacesInTheirRun) && items.Count > 0)
            items[0].Marker.Bind(context.BreakLongWordsAtPlaces, context.KeepSpacesInTheirRun);
        _moveSites = 0;
        _runAnchors = null;

        // The caption belongs to the piece that starts the list. Its room is the largest page the
        // layout knows of, so a caption that fits a page and not what is left of this one moves on
        // with the first entry, and one that fits no page is refused. The entries get the area
        // below it and the gap.
        var entriesArea = area;
        if (_list.Caption is { } captionElement && _startItem == 0 && _partialContentOverrideAtStart is null)
        {
            var page = (context.FreshPageArea ?? context.Area).Deflate(_list.Margins).Height;
            var block = CaptionBlock.Measure(
                captionElement, area.X, area.Width, Math.Max(page, area.Height), context.BreakLongWordsAtPlaces,
                context.KeepSpacesInTheirRun);
            if (block is null)
                return context.AtPageTop
                    ? LayoutResult.Nothing("The list's caption does not fit the content height of an empty page.")
                    : LayoutResult.Nothing();

            _caption = block.PlaceAt(area.Y);
            area = new LayoutBox(area.X, area.Y + block.Reserve, area.Width, area.Height - block.Reserve);
            if (!(area.Height > 0)) return NothingWithCaption(context);
        }

        if (!_isPiece) _fromFirstEntry = _startItem == 0 && _partialContentOverrideAtStart is null;
        if (items.Count == 0)
        {
            _endItem = 0;
            _occupied = area.WithHeight(0);
            return LayoutResult.Full(WithCaption(_occupied));
        }

        // Before anything indexes by the start. A negative start would also throw from items[i], an
        // ArgumentOutOfRangeException with ParamName "index"; this check documents the start item
        // as the cause (#556).
        ArgumentOutOfRangeException.ThrowIfNegative(_startItem, "startItem");

        if (!_unclamped)
        {
            // An entry no page holds is placed where it falls, as it always was, and moving the
            // entries around it would change what is drawn of it. So the whole list keeps that
            // layout, and the twin reports the entry.
            if (!built.PlaceabilityKnown) TryEntriesOnAnEmptyPage(context, entriesArea, built);
            if (built.WholeAsMain) return LayOutAsTwin(context, TwinPlacement.Document);

            // A list laid out with every level is refused for what it cannot draw below the second,
            // once the document has decided that it is not laid out as its twin, which the limit
            // can still choose from the report below; see DeferredRefusal. A list laid out as its
            // twin, for whatever reason, reads two levels and is not refused. A call made after
            // that decision raises it here.
            if (built.DeepRefusal is { } refusal
                && context.Session is { Probing: false, Mode: not ContinuationMode.Undecided })
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(refusal).Throw();

            // The list lays out its new way, which can differ from its twin's, so the document
            // decides before it uses this result (#686). The bound covers both layouts.
            if (context.Session is { Mode: ContinuationMode.Undecided, Probing: false } session)
                session.Report(this, UnitBound(area.Width, items) + (_caption is null ? 0 : 2));
        }

        // Walk items and accumulate height, handling overflow.
        var y = area.Y;
        var remaining = area.Height;
        // One entry per item this call visits, indexed by i - _startItem. Sizing it to the whole list
        // allocated the full item count on every page, which is quadratic over a long list.
        var offered = new List<double>();
        var tops = new List<double>();
        List<(int Entry, ParagraphRenderer.PlacedRunAnchor Anchor)>? runAnchors = null;

        // Only a twin the document placed reports what it gave up, so any other twin does not look
        // for the entries the new layout would have moved.
        var countsMoves = _unclamped && _placement is not (TwinPlacement.Held or TwinPlacement.Document);
        var moveSites = 0;

        for (var i = _startItem; i < items.Count; i++)
        {
            offered.Add(remaining);
            tops.Add(y);
            var itemArea = new LayoutBox(area.X, y, area.Width, remaining);
            var entry = items[i];

            // For the first item, use the partial content override if present.
            var contentRenderer = (i == _startItem && _partialContentOverrideAtStart is not null)
                ? _partialContentOverrideAtStart
                : entry.Content;
            var markerRenderer = entry.Marker;

            // Layout both marker and content at the same Y (side-by-side).
            var markerResult = markerRenderer.Layout(ChildContext(context, markerRenderer, itemArea));

            // The text of a clamped entry was discarded before the clamp, so an entry whose marker
            // has no room was placed by that outcome: both Nothing, which splits the list before
            // the entry or, at a page top, refuses it. Giving the text a width must not turn that
            // refusal into a save that draws the text and drops the marker.
            var contentResult = entry.Clamped && markerResult.Status == LayoutResult.Outcome.Nothing
                ? LayoutResult.Nothing()
                : contentRenderer.Layout(ChildContext(context, contentRenderer, itemArea));

            // An entry is placed when its marker and its content are both placed. When one of them
            // is not, because the marker returned Nothing or only some of its lines, or the content
            // returned Nothing, the entry moves whole to the next page, as an entry does when
            // neither fits. Every entry fits a page of its own here, because a list that holds one
            // that does not was handed to the twin above. At the top of a page nothing is gained by
            // moving it, and an entry that cannot be drawn keeps the part that fits, as it always
            // has; Draw reports the part that does not. Text that has no width is not a part that
            // did not fit: it is discarded, as it always was, and the clamp reports the entries it
            // can give a width. The twin moves no entry.
            var moves = !_unclamped
                && PartUnplaced(markerResult, contentResult, contentRenderer, area.Width)
                && !(i == _startItem && context.AtPageTop);

            // The twin places where it falls an entry the new layout moves. It is counted in the
            // piece the entry begins in. A page top moves nothing, and an entry whose marker and
            // text are both Nothing splits the list before it in both layouts, which PartUnplaced
            // reads as placed. An entry the clamp would have narrowed is counted as a clamp and
            // never as a move as well: its text has no width here, but PartUnplaced also reads a
            // marker that is cut at the page end, without looking at the text. An entry whose
            // marker or text the new layout would draw in a font the document cannot draw is not
            // counted: that makes the save throw, so the twin gives nothing up for it. A
            // continuation piece is laid out at a page top, so the page-top term covers it and it
            // needs no term of its own.
            if (countsMoves && !entry.ClampCounted
                && !(i == _startItem && context.AtPageTop)
                && PartUnplaced(markerResult, contentResult, contentRenderer, area.Width)
                && !DrawingWouldThrow(ListLayoutRun.Current, entry.MarkerStyle, entry.Item))
                moveSites++;

            // A caption makes a first entry that does not fit what is left under it: its marker and
            // its first line of text have different heights and the shorter one fits. On the new
            // layout an entry moves, except at a page top, where it would be placed anyway and the
            // other part dropped; as the twin, it never moves and is placed where it falls. A list
            // with a caption is new API, so none of that drops what it holds: the list answers
            // Nothing, which moves it to the next page or, at a page top, refuses it. The entry is
            // read as this renderer places it, not re-derived. A list without a caption keeps its
            // layout (#685).
            if (i == _startItem && _caption is not null
                && PartUnplaced(markerResult, contentResult, contentRenderer, area.Width))
                return NothingWithCaption(context);

            if ((markerResult.Status == LayoutResult.Outcome.Nothing
                && contentResult.Status == LayoutResult.Outcome.Nothing) || moves)
            {
                // Nothing fits
                if (i == _startItem)
                    return NothingWithCaption(context);

                // Commit what fit so far
                _endItem = i;
                _moveSites = moveSites;
                _occupied = area.WithHeight(area.Height - remaining);
                _offered = offered;
                _tops = tops;
                _runAnchors = runAnchors;
                var tags = _tags ?? new SplitListTags();
                var overflow = new ListRenderer(_list, i)
                {
                    _tags = tags,
                    _pieceNumber = _pieceNumber + 1,
                    _resumed = true,
                    _origin = Origin,
                    _built = built,
                    _isPiece = true,
                    _unclamped = _unclamped,
                    _placement = _placement,
                    _placementInherited = _unclamped,
                    _fromFirstEntry = _fromFirstEntry,
                    _unplaceable = _unplaceable,
                };
                var split = new ListRenderer(_list, _startItem, _partialContentOverrideAtStart)
                {
                    _resumed = _resumed,
                    _origin = Origin,
                    _built = built,
                    _isPiece = true,
                    _unclamped = _unclamped,
                    _placement = _placement,
                    _placementInherited = _unclamped,
                    _fromFirstEntry = _fromFirstEntry,
                    _unplaceable = _unplaceable,
                    _endItem = i,
                    _tags = tags,
                    _pieceNumber = _pieceNumber,
                    _moveSites = moveSites,
                    _occupied = _occupied,
                    _caption = _caption,
                    _offered = offered,
                    _fitExact = _fitExact,
                    _tops = tops,
                    _runAnchors = runAnchors,
                };
                return LayoutResult.Partial(WithCaption(_occupied), split, overflow);
            }

            // The entry is placed here. A content that answered Nothing placed no line, and an anchor
            // on one of its lines is refused after the layout as never placed.
            if (contentResult.Status != LayoutResult.Outcome.Nothing)
                CollectRunAnchors(contentRenderer, i, ref runAnchors);

            // Item height = max of marker/content occupied height
            var itemH = Math.Max(
                markerResult.OccupiedArea?.Height ?? 0,
                contentResult.OccupiedArea?.Height ?? 0);

            if (contentResult.Status == LayoutResult.Outcome.Partial)
            {
                // Content is split mid-item. The split renderer draws item i partially.
                // The overflow renderer resumes item i from where the content left off.
                _endItem = i + 1;
                _moveSites = moveSites;
                var usedH = area.Height - remaining + itemH;
                _occupied = area.WithHeight(usedH);
                _offered = offered;
                _tops = tops;
                _runAnchors = runAnchors;

                // The overflow for item i carries the content's OverflowRenderer.
                var contentOverflow = (ParagraphRenderer)contentResult.OverflowRenderer!;

                var tags = _tags ?? new SplitListTags();
                var overflowList = new ListRenderer(_list, i, contentOverflow)
                {
                    _tags = tags,
                    _pieceNumber = _pieceNumber + 1,
                    _resumed = true,
                    _origin = Origin,
                    _built = built,
                    _isPiece = true,
                    _unclamped = _unclamped,
                    _placement = _placement,
                    _placementInherited = _unclamped,
                    _fromFirstEntry = _fromFirstEntry,
                    _unplaceable = _unplaceable,
                };

                var split = new ListRenderer(_list, _startItem, _partialContentOverrideAtStart)
                {
                    _resumed = _resumed,
                    _origin = Origin,
                    _built = built,
                    _isPiece = true,
                    _unclamped = _unclamped,
                    _placement = _placement,
                    _placementInherited = _unclamped,
                    _fromFirstEntry = _fromFirstEntry,
                    _unplaceable = _unplaceable,
                    _endItem = i + 1,
                    _tags = tags,
                    _pieceNumber = _pieceNumber,
                    _moveSites = moveSites,
                    _occupied = _occupied,
                    _caption = _caption,
                    _offered = offered,
                    _fitExact = _fitExact,
                    _tops = tops,
                    _runAnchors = runAnchors,
                };
                return LayoutResult.Partial(WithCaption(_occupied), split, overflowList);
            }

            y += itemH;
            remaining -= itemH;
        }

        _endItem = items.Count;
        _moveSites = moveSites;
        _occupied = area.WithHeight(area.Height - remaining);
        _offered = offered;
        _tops = tops;
        _runAnchors = runAnchors;
        return LayoutResult.Full(WithCaption(_occupied));
    }

    // Nothing, for the first entry of a list that has a caption: the reason names the caption,
    // which the document reads only when the retry at the top of a page answers Nothing as well.
    private LayoutResult NothingWithCaption(LayoutContext context) =>
        _caption is not null && context.AtPageTop
            ? LayoutResult.Nothing(CaptionDoesNotFit)
            : LayoutResult.Nothing();

    // An upper bound on the page continuations a placement of this list can take, in either
    // layout, from its start item: the number of units it holds, an entry or one wrapped line of
    // its text, whichever is more for that entry.
    //
    // Every Partial the list returns consumes at least one unit. A split before an entry has
    // placed at least one whole entry, and a split inside an entry has placed at least one of its
    // lines, because ParagraphRenderer only splits when maxLines is positive. An entry that moves
    // to the next page leaves the entries before it as the piece that ends. The piece that ends
    // the list consumes at least one more. A Nothing the document retries on the next page can
    // only come first: the document offers a page top the area the retry was offered and the list
    // answers the same height the same way, so the call after a Nothing or a Partial, which is at a
    // page top, is neither. So continuations are at most one Nothing plus the Partial count, and
    // the Partial count is at most the units less one. The twin's entries hold no more units than
    // these: an entry whose text the clamp widened has a line or more here and none there, and an
    // entry the clamp left alone is the same in both.
    private long UnitBound(double areaWidth, List<Entry> items)
    {
        // Wrapping an entry here is what its layout does first, at the width it would use, and the
        // wrap refuses nothing that BuildItems has not already refused, so it cannot raise a
        // refusal the layout would not.
        long units = 0;
        for (var i = _startItem; i < items.Count; i++)
            units += Math.Max(1, items[i].Content.LineCountAt(areaWidth));
        return units;
    }

    // Lays each entry's marker and text out on a page of its own and records whether both place.
    // An entry that fits no page, because a line of its marker or of its text is taller than a
    // page, makes the whole list lay out as its twin: where such an entry falls is where it was
    // always placed, and moving the entries around it would show fewer of its lines than before.
    // A context the document built names the page a Nothing is retried on, which is that page.
    // Removed in 3.0 (#688), with the twin that keeps such a list as it was.
    //
    // This reads every entry before the first is placed, and the layout reads them one at a time,
    // as the twin does. A refusal the layout raises for an entry it reaches late, and not for one
    // before it (a style, a surrogate), would then come first here and replace the refusal the
    // twin raises where it raised it. So a refusal in this walk makes the list lay out as the
    // twin, whose own walk raises it where it always did.
    private void TryEntriesOnAnEmptyPage(LayoutContext context, LayoutBox area, Built built)
    {
        built.PlaceabilityKnown = true;
        if (context.FreshPageArea is not { } fresh) return;

        var page = fresh.Deflate(_list.Margins);
        var freshArea = new LayoutBox(area.X, page.Y, area.Width, page.Height);
        var items = built.Items;

        // The twin's entries are the first two levels, so what it is told of the entries no page
        // holds is indexed by them.
        var coreBefore = 0;
        for (var i = 0; i < _startItem && i < items.Count; i++)
            if (items[i].Level < 3) coreBefore++;

        bool EntryFits(Entry entry)
        {
            // A paragraph keeps where its last layout put it, and Draw reads that when the
            // layout it makes for itself answers Nothing. An entry that is not placed where
            // the list lays it out must be drawn as it was, so the page of its own that is
            // tried here leaves no trace.
            var markerWas = entry.Marker.Placement;
            var contentWas = entry.Content.Placement;
            var markerFits = entry.Marker.Layout(ChildContext(context, entry.Marker, freshArea)).Status
                == LayoutResult.Outcome.Full;

            // Text with no width is discarded, not unplaced, as PartUnplaced reads it.
            var contentFits = entry.Content.Layout(ChildContext(context, entry.Content, freshArea)).Status
                != LayoutResult.Outcome.Nothing
                || entry.Content.LineCountAt(area.Width) == 0;
            entry.Marker.RestorePlacement(markerWas);
            entry.Content.RestorePlacement(contentWas);
            return markerFits && contentFits;
        }

        // The first two levels decide whether the list is the twin, whatever is below them. A
        // refusal there is left to the twin, which raises it where it always did.
        try
        {
            var core = coreBefore;
            var coreCount = 0;
            foreach (var e in items)
                if (e.Level < 3) coreCount++;
            for (var i = _startItem; i < items.Count; i++)
            {
                if (items[i].Level >= 3) continue;
                if (!EntryFits(items[i]))
                {
                    (built.Unplaceable ??= new bool[coreCount])[core] = true;
                    built.WholeAsMain = true;
                }

                core++;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
        {
            built.Unplaceable = null;
            built.WholeAsMain = true;
        }

        if (built.WholeAsMain) return;

        // An entry below them that fits no page makes the list the twin too. Every one of them is
        // tried, whatever an earlier one refused, because the twin refuses nothing; the first
        // refusal is kept for the list that is not the twin.
        Exception? trial = null;
        List<int>? refused = null;
        for (var i = _startItem; i < items.Count; i++)
        {
            if (items[i].Level < 3) continue;
            try
            {
                if (!EntryFits(items[i])) built.WholeAsMain = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
            {
                trial ??= ex;
                (refused ??= []).Add(i);
            }
        }

        if (built.WholeAsMain || trial is null) return;

        // The refusal is raised once the document has decided that the list is not the twin. The
        // call that reports to the document, and the probes of the limit, lay the list out before
        // that, so the entries that cannot be laid out are left out of them.
        built.DeepRefusal ??= trial;
        for (var r = refused!.Count - 1; r >= 0; r--) items.RemoveAt(refused[r]);
    }

    // True when exactly one side of an entry is not placed: the marker did not get all its lines,
    // or the text got none although it has a width. Both Nothing is the case that splits the list
    // before the entry, and text with no width is discarded, not unplaced.
    private static bool PartUnplaced(
        LayoutResult marker, LayoutResult content, ParagraphRenderer contentRenderer, double areaWidth)
    {
        var markerNothing = marker.Status == LayoutResult.Outcome.Nothing;
        var contentNothing = content.Status == LayoutResult.Outcome.Nothing;
        if (markerNothing && contentNothing) return false;

        return marker.Status != LayoutResult.Outcome.Full
            || (contentNothing && contentRenderer.LineCountAt(areaWidth) != 0);
    }

    // ── Phase 2: Draw ─────────────────────────────────────────────────────────

    /// <summary>Draws each item's marker and content, building the tagged L → LI → Lbl/LBody hierarchy when tagging is enabled.</summary>
    /// <remarks>See <see cref="IRenderer.Draw"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The start item is negative and the list has no items, which <see cref="Layout"/> accepts;
    /// see the constructor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A style of an item sets <see cref="TextStyle.LinkAnchor"/>, and the layout in progress holds
    /// no element or run with that anchor, or, under PDF/UA-1, a tagged link has no description; see
    /// <see cref="ParagraphRenderer.Draw"/>. An item style with
    /// <see cref="TextStyle.FallbackFonts"/> is refused here as it is there.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A position written here is <c>NaN</c> or infinite, which
    /// <see cref="VellumPdf.Canvas.PdfCanvas"/> refuses (<c>ParamName</c> is null). A
    /// <see cref="TextStyle.FallbackFonts"/> entry of an item style that belongs to another document
    /// is refused too, with <c>ParamName</c> <c>FallbackFonts</c>.
    /// </exception>
    public void Draw(DrawContext ctx)
    {
        // The document draws the instance it called. When the twin laid the list out, this
        // instance answers with the twin's drawing. Removed in 3.0 (#688).
        if (_delegate is { } delegated)
        {
            delegated.Draw(ctx);
            return;
        }

        if (_built is not { } built) return;
        var items = built.Items;

        // Only the piece that starts the list, drawn through the document's context, takes part in
        // the walk, so a list that is measured and never drawn, or that starts at a later item,
        // leaves the items it did not report for the list that does.
        if (_startItem == 0 && _partialContentOverrideAtStart is null && ctx.Diagnostics is { } sink)
        {
            ReportBelowSecondLevel(sink);
            if (built.LevelsNotDrawn > 0)
                sink.Report(
                    LayoutDiagnosticCode.NestedListLevelsNotDrawn,
                    0,
                    LevelsNotDrawnMessage(built.Nested),
                    built.LevelsNotDrawn,
                    perElement: true);
            if (built.IndentClamped > 0)
                sink.Report(
                    LayoutDiagnosticCode.ListIndentClamped,
                    0,
                    "A list indent left an entry's text no width beside its gutter, so the text was given a width, that of its widest word or the room right of its marker, and may overprint the marker.",
                    built.IndentClamped,
                    perElement: true);
        }

        // The twin of a list the document placed reports what it gave up, from each piece that gave
        // something up: the piece that starts the list holds the entries whose gutter the clamp
        // would have narrowed, and a piece holds the entries it begins that the new layout would
        // have moved. The document adds the counts of one list's pieces together.
        if (_placement is not (TwinPlacement.Held or TwinPlacement.Document) && ctx.Diagnostics is { } skipSink)
        {
            var startsList = _startItem == 0 && _partialContentOverrideAtStart is null;
            var skipped = (_fromFirstEntry ? _moveSites : 0) + (startsList ? built.ClampSkipped : 0);
            if (skipped > 0)
                skipSink.Report(
                    LayoutDiagnosticCode.ListIndentClampSkipped,
                    0,
                    _placement == TwinPlacement.Limit ? LimitMessage : AllListsMessage(_placement),
                    skipped,
                    perElement: true);
        }

        // _occupied is already the margin-deflated area from Layout; do not deflate again.
        var area = _occupied;
        var y = area.Y;

        // Tagged PDF: build L → LI → (Lbl + LBody → P) hierarchy.
        // Each ParagraphRenderer draws tagged content using ParentStructElem so the
        // struct elems nest correctly instead of registering at the document root.
        // A list that a page end splits is one L, and an item it splits is one LI and one LBody
        // (#285). A piece drawn out of turn starts elements of its own.
        PdfStructElem? listElem = null;
        SplitTags? listTags = null;
        PdfStructElem? continued = null;
        if (ctx.Tagged)
        {
            listTags = SplitTags.For(_tags?.List, ctx);
            continued = listTags?.Continued(ctx, null, _pieceNumber);
            listElem = continued ?? new PdfStructElem("L");

            // ISO 14289-1, 7.6 requires ListNumbering on the L of an ordered list, and only a
            // PDF/UA-1 claim makes the omission a breach, so every other save keeps its bytes (#515;
            // writing it in every tagged save is a 3.0 change).
            if (continued is null && ctx.Conformance == VellumPdf.Document.PdfConformance.PdfUA1)
                listElem.ListNumbering = ListNumberingOf(_list.Style);
        }

        // The caption comes first, in the content stream and as the first child of L.
        _caption?.Draw(ctx, listElem);

        var partDropped = 0;

        // The children are laid out again here in the mode this list was laid out in. The twin was
        // laid out as the twin, and a list the document addressed was laid out the new way.
        var childMode = _unclamped ? ContinuationMode.Twin : ContinuationMode.New;
        for (var i = _startItem; i < _endItem; i++)
        {
            var marker = items[i].Marker;
            var baseContent = items[i].Content;

            // On a continuation page the start item resumes mid-content; its marker
            // was already drawn on the page where the item began, so suppress it here
            // (otherwise the bullet/number would repeat at the top of every page).
            var isContinuation = i == _startItem && _partialContentOverrideAtStart is not null;
            var content = isContinuation ? _partialContentOverrideAtStart! : baseContent;
            marker.DescribedBy = baseContent;

            // Re-layout to get the occupied heights at the current y position, offering the height
            // Layout offered. Bottom - y is the same height up to a rounding step, and one step is
            // enough to drop a line (#556); the fallback is for a renderer Layout never ran on.
            var offeredHeight = _offered is { } o ? o[i - _startItem] : area.Bottom - y;
            var itemArea = new LayoutBox(area.X, y, area.Width, offeredHeight);
            var markerResult = isContinuation ? null : marker.Layout(LayoutContext.Addressed(itemArea, marker, childMode, marker.AtPlaces, _fitExact, marker.OwnRunSpaces));
            var markerH = markerResult?.OccupiedArea?.Height ?? 0;
            var contentResult = content.Layout(LayoutContext.Addressed(itemArea, content, childMode, content.AtPlaces, _fitExact, content.OwnRunSpaces));

            // A paragraph that answers Nothing keeps where its last layout that placed lines put
            // them, and Draw reads that. The lines of a layout that did not place anything for
            // this entry are not drawn, whatever an earlier layout of the paragraph placed.
            if (markerResult is { Status: LayoutResult.Outcome.Nothing }) marker.ClearPlacement();
            if (contentResult.Status == LayoutResult.Outcome.Nothing) content.ClearPlacement();
            if (markerResult is not null
                && (PartUnplaced(markerResult, contentResult, content, area.Width)
                    || (_unplaceable is { } unplaceable && unplaceable[i])))
                partDropped++;

            var itemH = Math.Max(markerH, contentResult.OccupiedArea?.Height ?? 0);

            // A clamped entry whose line does not fit where it is placed has its text dropped, as
            // it was when the text had no width. Its paragraph has been wrapped, so drawing it
            // would write an empty text object where that left none (#685).
            var placedWithoutText = items[i].Clamped && contentResult.Status == LayoutResult.Outcome.Nothing;
            if (_runAnchors is not null)
                RefuseRunAnchorsNotDrawn(i, items[i].Item, content, contentResult.Status, placedWithoutText);

            if (ctx.Tagged && listElem is not null)
            {
                // The parts of an item that a page end cuts share its elements, where the list's
                // own element is shared.
                var cut = isContinuation || contentResult.Status == LayoutResult.Outcome.Partial;
                var shared = cut && listTags is not null ? _tags : null;
                var resumed = isContinuation && continued is not null && shared?.Entry == i;

                // LI groups the label and body for one list item.
                var liElem = resumed ? shared!.Item! : new PdfStructElem("LI");
                if (!resumed) listElem.AddChild(liElem);

                // Lbl: the marker (bullet or number) — omitted on a continuation, and for a marker
                // that is not drawn as text.
                if (!isContinuation && marker.Shape is null)
                {
                    var lblElem = new PdfStructElem("Lbl");
                    liElem.AddChild(lblElem);
                    marker.StructType = "P";
                    marker.ParentStructElem = lblElem;
                }

                // LBody: the item content paragraph
                var lbodyElem = resumed ? shared!.Body! : new PdfStructElem("LBody");
                if (!resumed)
                {
                    liElem.AddChild(lbodyElem);
                    shared?.Cut(i, liElem, lbodyElem);
                }

                content.StructType = "P";
                content.ParentStructElem = lbodyElem;

                // The entries are shared by every placement of this renderer, so the holder is set
                // for this draw only.
                content.Tags = shared?.Paragraph;
                content.PieceNumber = shared?.Paragraph.Next ?? 0;

                if (!isContinuation)
                    DrawMarker(marker, ctx);
                if (!placedWithoutText) content.Draw(ctx);

                // Reset for safety (layout/draw may be called multiple times in pagination)
                if (!isContinuation)
                {
                    marker.StructType = "P";
                    marker.ParentStructElem = null;
                }
                content.StructType = "P";
                content.ParentStructElem = null;
                content.Tags = null;
            }
            else
            {
                if (!isContinuation)
                    DrawMarker(marker, ctx);
                if (!placedWithoutText) content.Draw(ctx);
            }

            y += itemH;
        }

        if (listElem is not null)
        {
            if (continued is null) ctx.RegisterStructElemTree(listElem);
            listTags?.Drew(ctx, null, listElem, _pieceNumber);
        }

        // An entry reaches this count only at the top of a page that cannot hold both its marker
        // and its text, or in the list laid out as it was before entries moved. A twin that a
        // caller's renderer holds reports nothing: the document did not place that list.
        if (partDropped > 0 && ctx.Diagnostics is { } dropSink
            && (!_unclamped || _placement != TwinPlacement.Held))
            dropSink.Report(
                LayoutDiagnosticCode.ListEntryPartDropped,
                0,
                "A list entry was placed with its marker or its text not drawn, because it does not fit where it falls and was not moved to the next page.",
                partDropped,
                perElement: true);
    }

    // The drawing lays an entry out again, and where that leaves out a line the layout placed (#556),
    // or draws a clamped entry without its text, an anchored run on the line has no destination.
    // Only a run the navigation plan holds in this entry's item has a destination to lose: the
    // run of a list that a renderer of yours draws is ignored, as it is everywhere else, so it is
    // not refused here either. With no plan, which is a draw outside a document's layout, no name
    // was registered and none is refused. The layout had started, so the document cannot be saved
    // again.
    internal void RefuseRunAnchorsNotDrawn(
        int entry, ListItem item, ParagraphRenderer content, LayoutResult.Outcome status, bool withoutText)
    {
        if (ListLayoutRun.Current?.Navigation is not { } plan) return;
        var drawn = status != LayoutResult.Outcome.Nothing && !withoutText;
        if (FirstNotDrawn(_runAnchors!, entry, drawn, content.StartLine, content.EndLine, plan, item) is { } name)
            throw new InvalidOperationException(
                $"The anchor \"{name}\" on a run of a list item was never placed, because the line " +
                "it is on was laid out and then left out when the list entry was drawn. " +
                "The layout has already run, so this document cannot be saved again; create a new Document " +
                "and give the anchor to a run on a line that is drawn.");
    }

    // The name of the first anchored run of entry that the layout placed and the drawing did not
    // draw: the lines drawn are start up to end, or none when the entry was drawn without text. A
    // run that plan does not hold in item is not read.
    internal static string? FirstNotDrawn(
        List<(int Entry, ParagraphRenderer.PlacedRunAnchor Anchor)> placed, int entry, bool drawn, int start, int end,
        NavigationPlan? plan = null, ListItem? item = null)
    {
        foreach (var (at, anchor) in placed)
        {
            if (at != entry) continue;
            if (drawn && anchor.Line >= start && anchor.Line < end) continue;
            if (plan is not null && !plan.HoldsRun(anchor.Run, anchor.Name, item!)) continue;
            return anchor.Name;
        }

        return null;
    }

    // A marker is text the library wrote, not the caller's: a '?' it substitutes, such as the
    // nested unordered marker in a Standard 14 font, is not a character the caller can change. What
    // came before it is accounted for first, so the marker's own substitutions are the ones
    // skipped.
    private static void DrawMarker(ParagraphRenderer marker, DrawContext ctx)
    {
        ctx.Diagnostics?.SyncEncodingWarnings(ctx.Canvas, report: true);
        marker.Draw(ctx);
        ctx.Diagnostics?.SyncEncodingWarnings(ctx.Canvas, report: false);
    }

    // A child's own children are neither laid out nor drawn, so a defect in them saves. The walk
    // visits each item below the first level once per save, so this list reports only the nulls
    // that no list drawn before it, and no earlier child of this one, already reached.
    private void ReportBelowSecondLevel(LayoutDiagnosticSink sink)
    {
        long nullText = 0, nullChild = 0;
        foreach (var item in _list.Items)
        {
            if (item.Children is not { } children) continue;
            foreach (var child in children)
            {
                if (!child.HasNullChild && child.Children is null) continue;
                var (text, nulls) = sink.ListWalk.Visit(child);
                nullText += text;
                nullChild += nulls;
            }
        }

        if (nullText > 0)
            sink.Report(
                LayoutDiagnosticCode.NullGrandchildText,
                0,
                "A list item below the second level has a null text and is not drawn.",
                (int)Math.Min(nullText, int.MaxValue),
                perElement: true);
        if (nullChild > 0)
            sink.Report(
                LayoutDiagnosticCode.NullGrandchild,
                0,
                "A list item below the first level was given a null child, which is not drawn.",
                (int)Math.Min(nullChild, int.MaxValue),
                perElement: true);
    }

    // ── Item building ─────────────────────────────────────────────────────────

    /// <summary>
    /// The widest whitespace-delimited word across <paramref name="runs"/>. This is the width below
    /// which <see cref="ParagraphRenderer"/> stops wrapping and starts hard-breaking words at
    /// glyph granularity, which is the behaviour the gutter must not introduce.
    /// </summary>
    /// <remarks>
    /// A word that continues over a run boundary is one word, as the paragraph's own wrap reads it,
    /// so its width is the sum of its pieces. Consecutive pieces in one style instance are measured
    /// as one string, because the paragraph draws them as one piece and a surrogate pair split
    /// between them is whole there.
    /// </remarks>
    private static double WidestWord(IReadOnlyList<TextRun> runs, bool as233)
    {
        // With as233, a word also ends at U+202F and U+2007, as the copy of a list that splits as
        // 2.3.3 did wraps it, so that its gutter is 2.3.3's (#687).
        //
        // A no-break space is not a separator here, because it is not one to the wrap this bound
        // exists to predict: ParagraphRenderer.NormaliseWhitespace excludes U+00A0, U+202F and
        // U+2007 from the whitespace it collapses (#562), so a run joined by one is a single token
        // to WordWrap. Both read the one definition, NoBreakSpaces.IsNoBreakSpace. Splitting on it,
        // which String.Split does through char.IsWhiteSpace, understates the widest token and lets
        // the widened gutter hard-break a word the caller's own indent would not have.
        // The set lives in code points written as escapes, in NoBreakSpaces: an invisible literal
        // U+00A0 inverts the predicate if any tool normalises it.
        var widest = 0.0;
        var wordWidth = 0.0;
        var inWord = false;
        TextStyle? pieceStyle = null;
        var piece = new System.Text.StringBuilder();

        void FlushPiece()
        {
            if (piece.Length == 0) return;
            wordWidth += pieceStyle!.MeasureString(piece.ToString());
            piece.Clear();
        }

        void EndWord()
        {
            FlushPiece();
            if (inWord && wordWidth > widest) widest = wordWidth;
            wordWidth = 0;
            inWord = false;
        }

        var replaced = false;
        foreach (var run in runs)
        {
            // A run with ActualText is a piece of its own in the wrap, so it is one here.
            if (replaced || run.ActualText is not null)
            {
                FlushPiece();
                pieceStyle = null;
            }

            replaced = run.ActualText is not null;
            var text = run.Text;
            for (var i = 0; i < text.Length; i++)
            {
                if ((as233 ? text[i] != '\u00A0' : !NoBreakSpaces.IsNoBreakSpace(text[i])) && char.IsWhiteSpace(text[i]))
                {
                    EndWord();
                    continue;
                }

                if (!ReferenceEquals(pieceStyle, run.Style))
                {
                    FlushPiece();
                    pieceStyle = run.Style;
                }

                piece.Append(text[i]);
                inWord = true;
            }
        }

        EndWord();
        return widest;
    }

    /// <summary>
    /// Narrows a gutter that would leave an entry's text no width to the one that gives the text
    /// exactly the width of its widest word.
    /// </summary>
    /// <remarks>
    /// The gutter is changed only when <paramref name="areaWidth"/> minus it is zero or negative
    /// (the text would be discarded), the entry's own marker starts inside the area, and the text
    /// has a word to measure. In every other case it is returned as given, which is what keeps a
    /// width that is positive but short of the widest word, a <c>NaN</c> gutter and an entry with
    /// no measurable word on their earlier output. The new gutter is never left of
    /// <paramref name="markerInset"/>, so the content does not start left of its own marker.
    /// </remarks>
    internal static bool TryClampGutter(
        double areaWidth, double gutter, double markerInset, double widestWord, out double clamped)
    {
        clamped = gutter;

        // Written so that a NaN in any operand makes a test false and leaves the gutter alone.
        if (!(areaWidth - gutter <= 0)) return false;
        var room = areaWidth - markerInset;
        if (!(room > 0) || !(widestWord > 0)) return false;

        // The paragraph deflates the area by the gutter, so it sees areaWidth - g, which is not
        // always the widest word again once g = areaWidth - widest has been rounded: one step short
        // makes WordWrap read the word as wider than the line and hard-break it.
        if (widestWord >= room)
        {
            clamped = markerInset;
            return true;
        }

        // The result is never left of markerInset, so no clamp is needed after the loop. The word
        // is narrower than room = fl(areaWidth - markerInset), so fl(areaWidth - word) is at least
        // fl(areaWidth - BitDecrement(room)), which is at least markerInset: the exact difference
        // sits one spacing of room above it, and rounding moves it by at most half that. The loop
        // steps only while g is above markerInset, and a double above one steps down to it at
        // worst.
        var g = areaWidth - widestWord;
        while (g > markerInset && areaWidth - g < widestWord) g = Math.BitDecrement(g);
        clamped = g;
        return true;
    }

    // Whether everything an entry would draw can be drawn in the document: its marker, which is
    // set in the style the entry inherits, and each run that holds text (ListLayoutRun.CanDraw
    // says what that asks of a style). A run with no text draws nothing, so its style is not read.
    // A white-space-only run is read although it may yield no fragment, so this is stricter than
    // the draw, in the safe direction. An item built from a string has one run, in the style it
    // inherits, so that style is the only one to read. This chooses the layout the document uses.
    // Removed in 3.0 (#688), which refuses such a font where the style is built.
    private static bool CanDrawEntry(ListLayoutRun? run, TextStyle markerStyle, ListItem item)
    {
        if (!ListLayoutRun.CanDraw(run, markerStyle)) return false;
        if (item.OwnRuns is not { } runs) return item.HasNullText || ListLayoutRun.CanDrawText(run, markerStyle, item.Text);

        for (var i = 0; i < runs.Count; i++)
        {
            // A reference draws its label, whatever the label turns out to be.
            if (!runs[i].HoldsText) continue;
            if (runs[i].Style is not { } style || !ListLayoutRun.CanDraw(run, style)) return false;
            if (!runs[i].IsReference
                && !ListLayoutRun.CanDrawText(run, style, runs[i].Text, replaced: runs[i].ActualText is not null))
            {
                return false;
            }
        }

        return true;
    }

    // Whether drawing the entry in the new layout would draw text in a font the document cannot
    // draw, which makes the save throw: its marker, a word of the tokens ParagraphRenderer places
    // for its runs, or a page reference, which draws its label in its own style. That is the wrap's
    // own reading of which style each piece of text is drawn in, so a run the wrap draws nothing
    // for does not count. It measures nothing, so it records no glyph, and the width the clamp
    // gives the text does not change which styles the wrap places. Asked only for the entries the
    // 207 count would otherwise count. With KeepSpacesInTheirRun it does not look at a run of
    // spaces alone, which is then drawn too, so the count can hold one entry too many. Removed in 3.0 (#688), with the twin.
    private static bool DrawingWouldThrow(ListLayoutRun? run, TextStyle markerStyle, ListItem item) =>
        !ListLayoutRun.CanDraw(run, markerStyle)
        || (item.OwnRuns is { } runs
            && ParagraphRenderer.DrawsWordInStyle(runs, style => !ListLayoutRun.CanDraw(run, style)));

    /// <summary>
    /// Whether any entry of <paramref name="list"/> holds something the document cannot draw. It
    /// reads the entries BuildItems builds, in the styles it builds them in, and allocates nothing.
    /// </summary>
    /// <remarks>
    /// A null text stops nothing here: the layout refuses it where it reaches it, and a list that
    /// is refused is refused whatever this says. Removed in 3.0 (#688).
    /// </remarks>
    internal static bool HoldsUndrawableEntry(ListElement list, ListLayoutRun run, bool everyLevel = false)
    {
        var defaultStyle = list.DefaultStyle ?? TextStyle.Default;
        var items = list.Items;
        var walk = everyLevel ? new ListItemWalk() : null;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var itemStyle = item.Style ?? defaultStyle;
            if (!CanDrawEntry(run, itemStyle, item)) return true;
            if (item.Children is not { } children) continue;
            if (walk is not null)
            {
                // With every level drawn, an entry of any level counts.
                walk.Begin(item, itemStyle);
                while (walk.Next(out var node))
                {
                    if (!CanDrawEntry(run, node.Style, node.Item)) return true;
                    walk.Accept(node);
                }

                continue;
            }

            for (var c = 0; c < children.Count; c++)
            {
                if (!CanDrawEntry(run, children[c].Style ?? itemStyle, children[c])) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The times this thread built the entries of a list, which a test reads to see that a piece of
    /// a list does not build them again. Removed in 3.0 (#688), with the twin.
    /// </summary>
    [ThreadStatic]
    internal static int BuildCalls;

    // The Table 347 value of a list style, and null for Unordered: one L holds every level, and its
    // bullet differs by level while Table 347's default None is true of all of them. The styles that
    // name a value draw it at every level, so one value holds for the whole L. A value ListStyle does
    // not name draws the bullet, so it is null too.
    internal static string? ListNumberingOf(ListStyle style) => style switch
    {
        ListStyle.OrderedDecimal => "Decimal",
        ListStyle.OrderedAlpha => "LowerAlpha",
        ListStyle.OrderedRoman => "LowerRoman",
        ListStyle.OrderedUpperAlpha => "UpperAlpha",
        ListStyle.OrderedUpperRoman => "UpperRoman",
        ListStyle.UnorderedDisc => "Disc",
        ListStyle.UnorderedCircle => "Circle",
        ListStyle.UnorderedSquare => "Square",
        ListStyle.UnorderedNone => "None",
        _ => null,
    };

    // The most items below the second level one list draws; see ListItemWalk.
    internal const int MaxItemsBelowSecondLevel = ListItemWalk.MaxItemsBelowSecondLevel;

    // The markers an unordered list gives each level below the first: the marker, then the ones
    // that stand in for it where the entry's font cannot encode it. Level 1 is the bullet
    // ListElement.FormatMarker gives. The levels cycle with period three, so level 4 is the
    // bullet again. A marker no font in the list can encode is the first of its row, as before.
    private static readonly string[][] UnorderedMarkers =
    [
        ["\u2022"],
        ["\u25E6", "\u2013"],
        ["\u25AA", "\u2022"],
    ];

    internal static string UnorderedMarker(int level, TextStyle style)
    {
        var row = UnorderedMarkers[(level - 1) % UnorderedMarkers.Length];
        foreach (var marker in row)
            if (CanEncode(style.FontRef, marker[0])) return marker;
        return row[0];
    }

    // The shape a marker of this list takes in place of text: none for UnorderedNone, and a path for
    // a shape style whose character the font that would draw it does not have. Null draws the text.
    internal static ListMarkerShape? MarkerShape(ListStyle list, TextStyle style, string marker) => list switch
    {
        ListStyle.UnorderedNone => ListMarkerShape.None,
        ListStyle.UnorderedDisc when !DrawsGlyph(style, marker[0]) => ListMarkerShape.Disc,
        ListStyle.UnorderedCircle when !DrawsGlyph(style, marker[0]) => ListMarkerShape.Circle,
        ListStyle.UnorderedSquare when !DrawsGlyph(style, marker[0]) => ListMarkerShape.Square,
        _ => null,
    };

    // With a fallback chain the emitter draws a character in the first font of the chain that
    // covers it, and in the primary when none does.
    private static bool DrawsGlyph(TextStyle style, char c) =>
        CanEncode(style.HasChain ? FontPieces.FirstFont(style, c.ToString()) : style.FontRef, c);

    // The width the gutter rules give a marker. A path takes the advance of the Helvetica bullet.
    private static double MarkerWidth(TextStyle style, string marker, ListMarkerShape? shape) => shape switch
    {
        null => style.MeasureString(marker),
        ListMarkerShape.None => 0,
        _ => ParagraphRenderer.ShapeAdvance * style.FontSize,
    };

    // Whether the font draws the character as itself. PdfCanvas.ShowText writes every Standard 14
    // font through WinAnsiEncoding, and the character it cannot write is drawn as '?' and recorded
    // in Document.TextEncodingWarnings. That is the right test for the twelve fonts that declare
    // /Encoding /WinAnsiEncoding. Symbol and ZapfDingbats declare none and read the byte through
    // their built-in encodings (ISO 32000-2, Annex D, Tables D.5 and D.6), where the WinAnsi bytes
    // of the bullet (0x95) and the en dash (0x96) are not defined, so for them no marker is one the
    // font draws as itself: the first of the row is kept, and drawn and warned about as it was
    // before. An embedded font
    // draws glyph 0 for a character it has no glyph for. The glyph is looked up without adding it
    // to the subset.
    private static bool CanEncode(FontReference font, char c) =>
        font.IsEmbedded
            ? font.Embedded.PeekGlyphId(c) != 0
            : font.Standard14 is not (Standard14.Symbol or Standard14.ZapfDingbats)
                && WinAnsiEncoding.TryGetByte(c, out _);

    // The marker's inset is where its marker starts and the gutter is where the item's text starts,
    // both measured from the list's left edge: the marker of level n starts at (n - 1) * indent.
    // The expressions at the first two levels are the ones the list has always used, because for a
    // non-finite indent `0 * indent` and `1 * indent` are not the values they replace.
    internal static double MarkerInset(int level, double indent) =>
        level == 1 ? 0 : level == 2 ? indent : (level - 1) * indent;

    internal static double UnwidenedGutter(int level, double indent) =>
        level == 1 ? indent : level == 2 ? indent * 2 : level * indent;

    private static double WidenedGutter(int level, double indent, double markerWidth) =>
        level == 1 ? Math.Max(indent, markerWidth)
        : level == 2 ? Math.Max(indent * 2, indent + markerWidth)
        : Math.Max(level * indent, MarkerInset(level, indent) + markerWidth);

    private Built BuildItems(double areaWidth, bool nested, bool atPlaces, bool ownRunSpaces)
    {
        BuildCalls++;
        var result = new List<Entry>();
        ReferenceReads? reads = null;
        int indentClamped = 0, clampSkipped = 0;
        int levelsNotDrawn = 0;
        Exception? deepRefusal = null;
        var indent = _list.Indent;
        var defaultStyle = _list.DefaultStyle ?? TextStyle.Default;

        // With every level drawn the items below the first come from one walk. The twin, and the
        // list with the setting off, expand two levels below, as the list always did.
        var every = nested && !_unclamped;
        var walk = every ? new ListItemWalk() : null;

        for (var i = 0; i < _list.Items.Count; i++)
        {
            var item = _list.Items[i];
            if (item.HasNullText)
                throw new ArgumentNullException("text", "A list item has a null text.");
            var itemStyle = item.Style ?? defaultStyle;
            var contentRuns = PageReferences.Effective(item.ContentRuns(itemStyle), ref reads);
            var markerText = _list.FormatMarker(i + 1);
            var markerShape = MarkerShape(_list.Style, itemStyle, markerText);
            var markerWidth = MarkerWidth(itemStyle, markerText, markerShape);

            // The marker paragraph has zero margins and the content paragraph is indented by
            // _list.Indent, so a marker wider than the indent overprints the item text -- at
            // Helvetica 10pt with the default 20pt indent, the first ordered-roman marker to do
            // that is item 27, "xxvii." at 22.22pt (item 24's "xxiv." is exactly 20pt and still
            // abuts). Widen the gutter to fit the marker, per item rather than per list: widening
            // the whole list to its widest marker would move items 1 through 26, which already
            // render correctly, and leave only a ragged left edge from item 27 on as the cost of
            // the fix.
            var gutter = Math.Max(indent, markerWidth);

            // The bound is the point where ParagraphRenderer stops wrapping and starts
            // hard-breaking words, because a gutter that leaves too little does not overprint,
            // it shreds. ParagraphRenderer.Layout drops the text entirely at a non-positive
            // width, and the zero-margin marker paragraph always fits, so ListRenderer.Layout
            // never bails on the caller's behalf. Measured on a 60pt-wide page with a 58.88pt
            // marker, which leaves 1.12pt: item 38's two-letter text became one glyph per line
            // and pushed the following paragraph 360pt down the page. Widening only while the
            // widest word still fits keeps the fix from introducing a hard break that today's
            // indent does not have, and where it cannot, today's indent and the overprint it
            // carries are the lesser harm.
            var widest = WidestWord(contentRuns, _splitAs233);
            if (areaWidth - gutter < widest)
            {
                gutter = indent;
            }

            // An indent that leaves the content no width at all discards the text and keeps the
            // marker, because ParagraphRenderer.Layout returns Nothing for a non-positive width.
            // Only that case is changed; a width that is positive but short of the widest word
            // keeps the hard-breaking it has always had. That Nothing is also why no run's style
            // was read: the wrap and the line-height walk come after it. Giving the text a width
            // starts them, so an entry is clamped only when every run that holds text passes the
            // walk's checks (a finite font size, a finite colour). The content paragraph has no tab
            // stops, so the leader and stop checks cannot fire, and a null style is refused by
            // ListItem; a surrogate the wrap refuses in an embedded font is one WidestWord has
            // already measured.
            // The twin asks the same question and only counts the answer, which is what it reports
            // when the document chose it. The gutter test comes first because it is the one that
            // fails for almost every entry.
            var wouldClamp = TryClampGutter(areaWidth, gutter, 0, widest, out var clampedGutter)
                && LayoutValidation.AreRunStylesAccepted(contentRuns);
            var clamped = !_unclamped && wouldClamp;
            var clampCounted = false;
            if (clamped)
            {
                gutter = clampedGutter;
                indentClamped++;
            }
            else if (wouldClamp && !DrawingWouldThrow(ListLayoutRun.Current, itemStyle, item))
            {
                // An entry whose marker or text the new layout would draw in a font the document
                // cannot draw is not counted: that makes the save throw, so the twin gives
                // nothing up for it.
                clampSkipped++;
                clampCounted = true;
            }

            // Marker paragraph: sits in the gutter (left portion of the line).
            var markerPara = new Paragraph(markerText, itemStyle)
            {
                Margins = EdgeInsets.Zero,
                Alignment = HorizontalAlignment.Left,
            };
            var markerRenderer = new ParagraphRenderer(markerPara) { SplitAs233 = _splitAs233, RunOwner = "A list item", Shape = markerShape };

            // Content paragraph: indented by the (possibly widened) gutter from the left edge.
            var contentPara = new Paragraph(contentRuns)
            {
                Margins = new EdgeInsets(0, 0, 0, gutter),
                Alignment = HorizontalAlignment.Left,
            };
            var contentRenderer = new ParagraphRenderer(contentPara) { SplitAs233 = _splitAs233, ElementLanguage = item.Language, RunOwner = "A list item" };

            result.Add(new Entry(markerRenderer, contentRenderer, item, clamped, itemStyle, clampCounted));

            // A null child of a top-level item is refused here, where the position is known. The
            // same null on a grandchild is counted when the list is drawn instead, because
            // grandchildren are neither laid out nor drawn.
            if (item.HasNullChild)
                throw new ArgumentNullException("child", "A list item has a null child.");

            // What the levels below the second refuse is kept, and raised once the list is known
            // not to be laid out as its twin; the entries after it are built as the twin builds
            // them, so the decision of the twin reads the first two levels of every item.
            if (every && item.Children is not null)
            {
                ExpandEveryLevel(
                    walk!, item, itemStyle, areaWidth, result, ref reads, ref indentClamped, ref clampSkipped,
                    ref deepRefusal);
                continue;
            }

            // Nested children
            if (item.Children is not null)
            {
                var seq = 1;
                foreach (var child in item.Children)
                {
                    if (child.HasNullText)
                        throw new ArgumentNullException("text", "A list item has a null text.");
                    var childStyle = child.Style ?? itemStyle;
                    var childRuns = PageReferences.Effective(child.ContentRuns(childStyle), ref reads);
                    // Nested unordered items use an open-bullet "◦"; nested ordered items
                    // route through ListElement.FormatMarker so the letter and Roman styles
                    // are honoured (the default was decimal regardless of the scheme).
                    var childMarker = _list.Style == ListStyle.Unordered
                        ? UnorderedMarker(2, childStyle)
                        : _list.FormatMarker(seq);
                    seq++;
                    if (child.Children is not null) levelsNotDrawn++;

                    // The nested marker is indented by `indent` and the nested content by
                    // `indent * 2`, so the nested gutter is also exactly `indent` and has the
                    // same defect as the top-level one. The form differs because the nested
                    // marker does not start at zero: it starts at `indent`, so its right edge is
                    // `indent + markerWidth` and that is what has to clear the content's left
                    // edge. Math.Max(indent * 2, markerWidth) would compare the wrong pair of
                    // numbers, measuring a width against a position. This needs a marker wider than the
                    // indent: at Helvetica 12pt and the default indent, the upper Roman VIII. of an
                    // eighth child, since nested ordered markers restart at 1 per parent.
                    var childShape = MarkerShape(_list.Style, childStyle, childMarker);
                    var childMarkerWidth = MarkerWidth(childStyle, childMarker, childShape);
                    var childGutter = Math.Max(indent * 2, indent + childMarkerWidth);
                    var childWidest = WidestWord(childRuns, _splitAs233);
                    if (areaWidth - childGutter < childWidest)
                        childGutter = indent * 2;

                    // The child's marker starts at `indent`, so that is the leftmost the clamped
                    // content may start.
                    var childWouldClamp = TryClampGutter(
                            areaWidth, childGutter, indent, childWidest, out var clampedChildGutter)
                        && LayoutValidation.AreRunStylesAccepted(childRuns);
                    var childClamped = !_unclamped && childWouldClamp;
                    var childClampCounted = false;
                    if (childClamped)
                    {
                        childGutter = clampedChildGutter;
                        indentClamped++;
                    }
                    else if (childWouldClamp && !DrawingWouldThrow(ListLayoutRun.Current, childStyle, child))
                    {
                        // Not counted for an undrawable entry, for the reason at the item above.
                        clampSkipped++;
                        childClampCounted = true;
                    }

                    var childMarkerPara = new Paragraph(childMarker, childStyle)
                    {
                        Margins = new EdgeInsets(0, 0, 0, indent),
                    };
                    var childContentPara = new Paragraph(childRuns)
                    {
                        Margins = new EdgeInsets(0, 0, 0, childGutter),
                    };

                    result.Add(new Entry(
                        new ParagraphRenderer(childMarkerPara) { SplitAs233 = _splitAs233, RunOwner = "A list item", Shape = childShape },
                        new ParagraphRenderer(childContentPara) { SplitAs233 = _splitAs233, ElementLanguage = child.Language, RunOwner = "A list item" },
                        child,
                        childClamped,
                        childStyle,
                        childClampCounted));
                }
            }
        }

        // Every entry wraps under the value of the layout that built it, whatever asks for its line
        // count before it is laid out.
        foreach (var entry in result)
        {
            entry.Marker.Bind(atPlaces, ownRunSpaces);
            entry.Content.Bind(atPlaces, ownRunSpaces);
        }

        return new Built(
            ListLayoutRun.CurrentSave, atPlaces, ownRunSpaces, result, indentClamped, clampSkipped, reads, nested,
            every ? 0 : levelsNotDrawn, deepRefusal);
    }

    // With every level drawn: the levels below the first, in order, an item, then everything under
    // it, then its next sibling. A loop, a chain past the depth bound and a list with too many
    // items
    // are refused, with the item named. Whatever an item of the first two levels would be refused
    // for is refused here too: nothing below the first level is skipped.
    private void ExpandEveryLevel(
        ListItemWalk walk,
        ListItem top,
        TextStyle topStyle,
        double areaWidth,
        List<Entry> result,
        ref ReferenceReads? reads,
        ref int indentClamped,
        ref int clampSkipped,
        ref Exception? refusal)
    {
        // What an item refuses is kept, the first of it, and the item is left out with what is
        // under it; the rest of the list is built whatever one item refuses, so that whether the
        // list ends as its twin, which refuses nothing, never depends on where the refusal sits.
        walk.Begin(top, topStyle);
        while (walk.Next(out var node))
        {
            try
            {
                if (node.Item.HasNullText)
                    throw new ArgumentNullException("text", "A list item has a null text.");
                if (node.Item.HasNullChild)
                    throw new ArgumentNullException("child", "A list item has a null child.");

                result.Add(BuildNestedEntry(
                    node.Item, node.Level, node.Seq, node.Style, areaWidth, ref reads, out var clamped, out var skipped));
                indentClamped += clamped;
                clampSkipped += skipped;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
            {
                refusal ??= ex;
                continue;
            }

            walk.Accept(node);
        }

        if (walk.Refusal is not null) refusal ??= new InvalidOperationException(walk.Refusal);
    }

    // The marker and the text of one item below the first level. The marker starts at the level's
    // inset and the text at its gutter, which is the larger of one indent past the marker's own
    // start and the marker's right edge, so a marker wider than the indent (the upper Roman VIII.
    // at Helvetica 12pt and the default indent, say) still clears the text.
    private Entry BuildNestedEntry(
        ListItem child,
        int level,
        int seq,
        TextStyle childStyle,
        double areaWidth,
        ref ReferenceReads? reads,
        out int indentClamped,
        out int clampSkipped)
    {
        var indent = _list.Indent;
        var childRuns = PageReferences.Effective(child.ContentRuns(childStyle), ref reads);

        // Nested unordered items use a marker per level; nested ordered items route through
        // ListElement.FormatMarker so the letter and Roman styles are honoured, and restart at 1
        // under each parent.
        var childMarker = _list.Style == ListStyle.Unordered
            ? UnorderedMarker(level, childStyle)
            : _list.FormatMarker(seq);

        // The nested marker is indented by one `indent` less than the text, so the nested gutter is
        // also exactly one `indent` past it and has the same defect as the top-level one. The form
        // differs because the nested marker does not start at zero: its right edge is the inset
        // plus the marker's width and that is what has to clear the content's left edge.
        // Math.Max(indent * 2, markerWidth) would compare the wrong pair of numbers, measuring a
        // width against a position. This needs a marker wider than the indent: at Helvetica 12pt and
        // the default indent, the upper Roman VIII. of an eighth child, since nested ordered
        // markers restart at 1 per parent.
        var childShape = MarkerShape(_list.Style, childStyle, childMarker);
        var childMarkerWidth = MarkerWidth(childStyle, childMarker, childShape);
        var childGutter = WidenedGutter(level, indent, childMarkerWidth);
        var childWidest = WidestWord(childRuns, _splitAs233);
        if (areaWidth - childGutter < childWidest)
            childGutter = UnwidenedGutter(level, indent);

        // The child's marker starts at its inset, so that is the leftmost the clamped content may
        // start.
        var markerInset = MarkerInset(level, indent);
        var childWouldClamp = TryClampGutter(areaWidth, childGutter, markerInset, childWidest, out var clampedChildGutter)
            && LayoutValidation.AreRunStylesAccepted(childRuns);
        var childClamped = !_unclamped && childWouldClamp;
        var childClampCounted = false;
        indentClamped = 0;
        clampSkipped = 0;
        if (childClamped)
        {
            childGutter = clampedChildGutter;
            indentClamped = 1;
        }
        else if (childWouldClamp && !DrawingWouldThrow(ListLayoutRun.Current, childStyle, child))
        {
            // Not counted for an undrawable entry, for the reason at the item above.
            clampSkipped = 1;
            childClampCounted = true;
        }

        var childMarkerPara = new Paragraph(childMarker, childStyle)
        {
            Margins = new EdgeInsets(0, 0, 0, markerInset),
        };
        var childContentPara = new Paragraph(childRuns)
        {
            Margins = new EdgeInsets(0, 0, 0, childGutter),
        };

        return new Entry(
            new ParagraphRenderer(childMarkerPara) { SplitAs233 = _splitAs233, RunOwner = "A list item", Shape = childShape },
            new ParagraphRenderer(childContentPara) { SplitAs233 = _splitAs233, ElementLanguage = child.Language, RunOwner = "A list item" },
            child,
            childClamped,
            childStyle,
            childClampCounted,
            level);
    }
}
