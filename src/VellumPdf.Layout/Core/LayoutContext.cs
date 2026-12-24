// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Core;

/// <summary>
/// Passed to <see cref="IRenderer.Layout"/>. Carries the available area and
/// any constraints that flow down from the parent renderer.
/// </summary>
/// <remarks>
/// Nothing here is checked. A renderer receives the area exactly as its caller built it,
/// including an empty or inverted one.
/// </remarks>
public sealed class LayoutContext
{
    /// <summary>The area available for this renderer to lay out into.</summary>
    /// <remarks>
    /// When the document lays out an element, the area runs from the current position to the bottom
    /// of the page's content area. The content area already excludes the page margins and any
    /// header or footer band.
    /// <para>The first area offered at the top of a page, which is a new page or the page after a
    /// <see cref="LayoutResult.Outcome.Partial"/>, is as tall as the larger of the content area's
    /// height and the height from the top of the content area to its bottom. The two can differ by
    /// one rounding step. The larger one is offered so that an element exactly as tall as the
    /// content area is placed there. The retry after a <see cref="LayoutResult.Outcome.Nothing"/>
    /// is offered the content area itself. Elsewhere on a page the area ends at the bottom of the
    /// content area. A renderer that fits a smaller area but not a larger one is not supported;
    /// see <see cref="IRenderer.Layout"/>.</para>
    /// </remarks>
    public LayoutBox Area { get; }

    /// <summary>
    /// Whether a word wider than its line is cut after the last solidus, reverse solidus or
    /// hyphen-minus that fits, in the paragraph, heading, list item, note block and table cell wraps
    /// of the renderer this context is handed to and of the renderers it lays out. False unless the
    /// document sets <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/> or you set this.
    /// A <see cref="VellumPdf.Layout.Elements.Preformatted"/> block does not read it and cuts at the
    /// glyph.
    /// </summary>
    /// <remarks>
    /// <b>A paragraph or table renderer keeps the value it first wrapped text with, and refuses the
    /// other.</b> It fixes the value at its first <see cref="IRenderer.Layout"/> that wraps text, and
    /// so does every piece a paragraph, a table or a list splits into. A later <c>Layout</c> of that
    /// renderer or of one of its pieces with a context whose value differs throws
    /// <see cref="InvalidOperationException"/> naming this property, from that call and so from
    /// the save, because the lines it wrapped and the line numbers its pieces start at belong to
    /// one wrap. Draw, the line counts and every later wrap use the value it was fixed to, whatever
    /// the context says. The throw is reachable only when some context has the value true, which
    /// only a program that sets this property or
    /// <see cref="VellumPdf.Layout.Document.BreakLongWordsAtPlaces"/> can make.
    /// <para><b>A <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> takes the value of each save
    /// and refuses a second value only within one save.</b> It builds its entries again whenever a
    /// new save lays it out, so the same list instance laid out by two documents with different
    /// values follows each document and is not refused. Its pieces share the entries of the layout
    /// that cut them, so a piece is refused under the other value, as a second layout of the same
    /// instance under another value inside one save is.</para>
    /// <para><b>A renderer of yours that lays a built-in renderer out must pass the value on.</b>
    /// <see cref="WithArea"/> copies it, on whatever thread it runs. A context made with
    /// <c>new LayoutContext(area)</c> has it false, so the built-in renderer cuts at the glyph
    /// under it. <b>Do not</b> lay one paragraph or table renderer out under contexts with different
    /// values, and do not give a piece that one save returned to a document or context with the
    /// other value.</para>
    /// <para>A wrap that takes no context cuts at the glyph. The value is read when a renderer
    /// first wraps text and never after, so changing a document's setting once a save has begun
    /// changes nothing.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="IRenderer.Layout"/> of a built-in renderer, and so from
    /// <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/>, the other save overloads and
    /// the signing saves of <c>VellumPdf.Signing</c>, when a paragraph or table renderer, a piece, or
    /// a list within one save, was first laid out with the other value.
    /// </exception>
    public bool BreakLongWordsAtPlaces { get; init; }

    /// <summary>
    /// Whether a list that the document lays out itself draws every level of
    /// <see cref="Elements.ListItem.Children"/>, to <see cref="Elements.ListItem.MaxNestingDepth"/>
    /// levels. False unless the document sets
    /// <see cref="VellumPdf.Layout.Document.DrawNestedListLevels"/> or you set this.
    /// </summary>
    /// <remarks>
    /// <b>This is the one place the setting is explained.</b>
    /// <para><b>A list the document lays out with the new layout draws every level when this is
    /// true, and refuses what it cannot draw.</b> Every decision it takes (its size, which entries
    /// fit a page, anchors, pagination) sees every level, and the save is refused for a loop, an
    /// item below <see cref="Elements.ListItem.MaxNestingDepth"/> levels, more than 100,000 items
    /// below the second level, and any fault an item of the first two levels would be refused for.
    /// Where in the list the fault sits does not change what is refused. With it false the list
    /// draws two levels, as it always did.</para>
    /// <para><b>A list laid out as it was before the fixes <see cref="Elements.ListElement"/> names
    /// (its twin) draws two levels whatever this says, and the list itself refuses nothing below
    /// them.</b> The refusals of a <see cref="TextStyle.FallbackFonts"/> chain are not among
    /// these: that property says which items the save reads for one. A twin is a list a renderer
    /// of yours lays out; a list that holds an entry no page holds, at any level; a list whose
    /// layout with every level would take it past the continuation limit; and every list of a
    /// document that holds a renderer of yours, an entry in a font it cannot draw, or an element
    /// near the continuation limit. It looks one level below the second for items
    /// that hold children and reports them once as
    /// <see cref="LayoutDiagnosticCode.NestedListLevelsNotDrawn"/>, with this true or false; the
    /// message says which. So a renderer of yours that passes the value on changes the report, and
    /// whether levels are drawn depends on whether the list is laid out with the new layout.
    /// A document is refused for an anchor or a link below the second level of a twin with this
    /// true and with it false; when, and with which message, is on
    /// <see cref="Elements.ListItem.Anchor"/>.</para>
    /// <para><b>A <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> keeps the value it was
    /// first
    /// laid out with and refuses the other.</b> In a save it takes the value of that save: it
    /// builds
    /// its entries again whenever a new save lays it out, so the same list instance laid out by two
    /// documents with different values follows each document. Outside a save it keeps the first
    /// value for good. Its pieces share the entries of the layout that cut them, so a piece is
    /// refused under the other value, as a second layout of the same instance under another value
    /// is.</para>
    /// <para><b>A renderer of yours that lays a built-in renderer out should pass the value on.</b>
    /// <see cref="WithArea"/> copies it. A context made with <c>new LayoutContext(area)</c> has it
    /// false. <b>Do not</b> lay one list renderer out under contexts with different values, and do
    /// not give a piece that one save returned to a document or context with the other
    /// value.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="IRenderer.Layout"/> of a <see
    /// cref="VellumPdf.Layout.Rendering.ListRenderer"/>,
    /// and so from <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/>, the other save
    /// overloads and the signing saves of <c>VellumPdf.Signing</c>, when the renderer or a piece of
    /// it was first laid out in this save with the other value.
    /// </exception>
    public bool DrawNestedListLevels { get; init; }

    /// <summary>
    /// Whether content that rounding puts no more than 0.000000001 pt over the room left is placed
    /// there. False unless the document sets
    /// <see cref="VellumPdf.Layout.Document.FitExactHeights"/> or you set this.
    /// </summary>
    /// <remarks>
    /// Nothing is refused. <see cref="WithArea"/> copies it.
    /// <para><b>A renderer of yours that lays a built-in renderer out should pass the value on.</b>
    /// A context made with <c>new LayoutContext(area)</c> has it false.</para>
    /// </remarks>
    public bool FitExactHeights { get; init; }

    /// <summary>
    /// Whether the space between two words is measured and drawn in the style of the run it is
    /// written in. False unless the document sets
    /// <see cref="VellumPdf.Layout.Document.KeepSpacesInTheirRun"/> or you set this.
    /// </summary>
    /// <remarks>
    /// <b>A second value is refused.</b> A paragraph renderer, and each piece it is split into,
    /// keeps the value of the first layout that wraps its text, because its lines belong to it.
    /// <para><b>A <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> takes the value of each
    /// save and refuses a second value only within one save.</b> Its pieces share the entries of
    /// the layout that cut them, so a piece is refused under the other value.</para>
    /// <para><see cref="WithArea"/> copies the value.</para>
    /// <para><b>A renderer of yours that lays a built-in renderer out should pass the value on.</b>
    /// A context made with <c>new LayoutContext(area)</c> has it false. <b>Do not</b> lay one
    /// renderer out under contexts with different values.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="IRenderer.Layout"/> of a built-in renderer, and so from
    /// <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/>, the other save overloads and
    /// the signing saves of <c>VellumPdf.Signing</c>, when a paragraph renderer, a piece, or a list
    /// within one save, was first laid out with the other value.
    /// </exception>
    public bool KeepSpacesInTheirRun { get; init; }

    // Covers the rounding of a sum or a quotient of page-sized doubles, and is far below the last
    // decimal a PDF coordinate is written with (1e-5). It does not cover every long sum: where the
    // room left is worked out one height at a time, each step can round, and thousands of steps on a
    // very tall page can lose more than this. A list of 2,583 lines that fill a page 14,400 pt tall
    // takes two pages.
    private const double ExactFitTolerance = 1e-9;

    // What a height test adds to the room. Zero leaves every comparison as it was.
    internal static double SlackFor(bool fitExactHeights) => fitExactHeights ? ExactFitTolerance : 0;

    internal double FitSlack => SlackFor(FitExactHeights);

    /// <summary>
    /// The content area of the page a <see cref="LayoutResult.Outcome.Nothing"/> answer is retried
    /// on, which is what the document offers that retry. Null on a context built through the
    /// public constructor.
    /// </summary>
    /// <remarks>
    /// On the first call for an element this is the area of the next page, and on the retry it is
    /// the area of the page the element is already on. The two have the same width and height, and
    /// under <see cref="Document.MirrorMargins"/> with different left and right margins they have
    /// a different X.
    /// The document sets it on every layout call, in both passes, so a renderer can tell whether
    /// an element that does not fit the area it was offered could fit a page of its own. The area
    /// the document offers at the top of a page is at least this tall, so an element that fits
    /// this box fits there and on the retry; see <see cref="Area"/>. Where the height left below
    /// the top of the content area is the larger of the two, the area offered at the top of a page
    /// is taller than this box, and an element that fits only that taller area is placed on a
    /// page of its own only when it starts one.
    /// </remarks>
    internal LayoutBox? FreshPageArea { get; init; }

    /// <summary>
    /// Whether the area starts at the top of a page's content area, so that answering
    /// <see cref="LayoutResult.Outcome.Nothing"/> can only move the element to a page that is no
    /// better. The document sets it on every layout call. A renderer that holds a line count or a
    /// keep rule drops it there and splits where the page ends, because a page top cannot be left
    /// for another. False on a context built through the public constructor, and not what
    /// <see cref="ContentTop"/> says: that stays 0.
    /// </summary>
    internal bool AtPageTop { get; init; }

    /// <summary>
    /// Whether the paragraph this context is handed to reads its line counts. The document sets it
    /// on a call to a paragraph renderer that was added to it, and on the pieces that renderer's own
    /// splits return. It is
    /// false on a context built through the public constructor and on one made by
    /// <see cref="WithArea"/>, so a renderer of yours, or a direct call, places as many lines as
    /// fit.
    /// </summary>
    internal bool HonourLineCounts { get; init; }

    // Session and everything that reads it exist only to keep the 2.3.3 continuation verdict;
    // removed in 3.0 (#688). One reference is all a context carries, which is eight bytes for
    // each layout call.
    /// <summary>
    /// The session the document made this context for, whose
    /// <see cref="ContinuationSession.Called"/> is the renderer it called. Null on a context built
    /// through the public constructor or made by <see cref="WithArea"/>, and on one a built-in
    /// parent made for a child it lays out as the twin.
    /// </summary>
    internal ContinuationSession? Session { get; init; }

    // 2.x compatibility device, removed in 3.0 (#688): 3.0 lays a built-in renderer out one way
    // under every context, so there is no twin to select.
    /// <summary>
    /// The layout <paramref name="renderer"/> uses under this context: the mode the document
    /// decided when this context is addressed to that instance, and the twin under any other
    /// context. That is what makes a renderer of a caller's, a context from
    /// <see cref="WithArea"/> and one from the public constructor lay a built-in renderer out as
    /// 2.3.3 did.
    /// </summary>
    internal ContinuationMode ModeFor(IRenderer renderer) =>
        Session is { } session && ReferenceEquals(session.Called, renderer) ? session.Mode : ContinuationMode.Twin;

    // Removed in 3.0 (#688), with the twin itself.
    /// <summary>
    /// Whether the document called <paramref name="renderer"/> itself, outside a probe, in a
    /// placement where a decision chose the twin. The document hands a twin instance back only
    /// from a decision, but it also lays a renderer out as the twin when the first piece was placed
    /// with no report, and a decision has not chosen it then. This is true on every call the
    /// document makes after the decision chose the twin, the twin's overflow pieces included, and
    /// false otherwise, so a renderer that records a fallback when it is laid out as its twin
    /// records it only for a placement the document chose. A twin that a caller's renderer holds,
    /// and a probe of the twin, are not one.
    /// </summary>
    internal bool IsPlacedAsTwin(IRenderer renderer) =>
        Session is { Probing: false, TwinChosen: true } session && ReferenceEquals(session.Called, renderer);

    // Removed in 3.0 (#688).
    /// <summary>
    /// Whether the document called <paramref name="renderer"/> itself, outside a probe. False for a
    /// renderer a caller's renderer holds, and for one a probe lays out, because neither was placed
    /// by the document: the document is not the one that reads where such a renderer falls.
    /// </summary>
    internal bool IsAddressedByDocument(IRenderer renderer) =>
        Session is { Probing: false } session && ReferenceEquals(session.Called, renderer);

    // Removed in 3.0 (#688).
    /// <summary>
    /// A context for a built-in renderer that <paramref name="parent"/>, itself called under this
    /// context, lays out as part of its own layout: addressed to <paramref name="child"/> and in
    /// the parent's own mode, with the fresh-page area carried as <see cref="WithArea"/> carries
    /// it. A parent that lays a child out under any other context leaves the child on its twin.
    /// </summary>
    /// <remarks>
    /// <paramref name="atTop"/> and <paramref name="lineCounts"/> are what the parent says of the
    /// child's area; they are false, as <see cref="WithArea"/> leaves them, unless the parent
    /// passes its own. A child that reports under the parent's context is not read: the parent
    /// reports for itself, and the document counts the child's report as a parent that forgot to.
    /// </remarks>
    internal LayoutContext Address(
        IRenderer parent, IRenderer child, LayoutBox area, bool atTop = false, bool lineCounts = false) =>
        new(area, ContentTop)
        {
            FreshPageArea = FreshPageArea,
            AtPageTop = atTop,
            HonourLineCounts = lineCounts,
            BreakLongWordsAtPlaces = BreakLongWordsAtPlaces,
            DrawNestedListLevels = DrawNestedListLevels,
            FitExactHeights = FitExactHeights,
            KeepSpacesInTheirRun = KeepSpacesInTheirRun,
            Session = ModeFor(parent) == ContinuationMode.Twin ? null : ContinuationSession.ViewFor(child, ModeFor(parent), Session),
        };

    // Removed in 3.0 (#688).
    /// <summary>
    /// A context for a child that a built-in parent lays out where it has no document context to
    /// derive one from, such as the re-layout its <c>Draw</c> does. <paramref name="mode"/> is the
    /// mode the parent was laid out in, which a parent keeps from its own layout: a call that was
    /// laid out <see cref="ContinuationMode.Undecided"/> and then kept is the new layout, and one
    /// that the document redid with the twin is the twin.
    /// </summary>
    internal static LayoutContext Addressed(
        LayoutBox area, IRenderer child, ContinuationMode mode, bool breakLongWordsAtPlaces = false, bool fitExactHeights = false,
        bool keepSpacesInTheirRun = false) =>
        new(area)
        {
            BreakLongWordsAtPlaces = breakLongWordsAtPlaces,
            FitExactHeights = fitExactHeights,
            KeepSpacesInTheirRun = keepSpacesInTheirRun,
            Session = mode == ContinuationMode.Twin ? null : ContinuationSession.ViewFor(child, mode, null),
        };

    /// <summary>A minimum Y position, carried for callers that set one.</summary>
    /// <remarks>
    /// Nothing in this package acts on it, and the document passes <b>0</b> on every call. Use
    /// <see cref="Area"/> to find where content may start.
    /// </remarks>
    public double ContentTop { get; }

    /// <summary>Creates a context for the given available area and optional content top.</summary>
    /// <remarks>
    /// Nothing is refused. Both arguments are stored as passed.
    /// <para>A context you build is not one the document built for the renderer you lay out with
    /// it, so a <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> then lays out as it did
    /// before the fixes of #476 and #685; see <see cref="IRenderer.Layout"/>.</para>
    /// </remarks>
    public LayoutContext(LayoutBox area, double contentTop = 0)
    {
        Area = area;
        ContentTop = contentTop;
    }

    /// <summary>Returns a copy of this context with the available area replaced.</summary>
    /// <remarks>
    /// Nothing is refused. <see cref="BreakLongWordsAtPlaces"/>, <see
    /// cref="DrawNestedListLevels"/>, <see cref="FitExactHeights"/> and
    /// <see cref="KeepSpacesInTheirRun"/> are copied, so a renderer of yours that derives the context of a built-in renderer it lays
    /// out with this passes the values on, on any thread. <see cref="ContentTop"/> is copied
    /// unchanged, and so is the content area
    /// a fresh page offers, which this package reads and which is null on a context built through
    /// the public constructor. The two flags the document sets for its own paragraphs, that the area
    /// is a page top and that a paragraph reads its line counts, are not copied: a smaller area is
    /// not known to be a page top, and a renderer that wraps a paragraph renderer places as many
    /// lines as fit. A built-in table or list renderer that lays out differently when the document
    /// lays it out lays out as it did before that change under the copy: a
    /// <see cref="VellumPdf.Layout.Rendering.Table.TableRenderer"/> reads every cell unbroken
    /// (#679), and a <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> narrows no entry's
    /// gutter and moves no entry to the next page (#476, #685); see <see cref="IRenderer.Layout"/>.
    /// </remarks>
    public LayoutContext WithArea(LayoutBox area) =>
        new(area, ContentTop)
        {
            FreshPageArea = FreshPageArea,
            BreakLongWordsAtPlaces = BreakLongWordsAtPlaces,
            DrawNestedListLevels = DrawNestedListLevels,
            FitExactHeights = FitExactHeights,
            KeepSpacesInTheirRun = KeepSpacesInTheirRun,
        };
}
