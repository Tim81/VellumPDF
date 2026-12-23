// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering.Table;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The anchors and label ranges the added elements hold, found by one walk before any layout runs
/// (#262), so that what can be refused from the elements alone is refused while the document is
/// still saveable. It also remembers which anchors the drawing pass registered, so an anchor on
/// content the renderer never drew can be named afterwards.
/// </summary>
/// <remarks>
/// The walk visits every added renderer once and every list item at every depth once, with an
/// explicit stack for the depths below the second, which no renderer draws, so a deep or cyclic
/// item graph cannot overflow the call stack and costs the items it holds. A document with no
/// anchors and no labelled break allocates nothing beyond the walk's own locals.
/// </remarks>
internal sealed class NavigationPlan
{
    private readonly List<(string Name, AnchorSite Site, TextRun? Run, object? Owner)> _anchors = [];
    private Dictionary<string, int>? _byName;
    private HashSet<string>? _registered;

    // The anchored table and list renderers the walk visited, by reference, so a report that only
    // counts for a renderer the plan walked (#825) can tell it from one a renderer of the caller's
    // draws, even when both hold the same element.
    private HashSet<object>? _walked;

    private void NoteWalked(object renderer) =>
        (_walked ??= new HashSet<object>(ReferenceEqualityComparer.Instance)).Add(renderer);

    internal bool HasAnchors => _anchors.Count > 0;

    // Every name a style or a page reference links to, with where it sits, for the check at the end
    // of the walk. Null until the first one, so a document with none allocates nothing.
    private List<(string Name, ElementSite Site)>? _uses;
    private bool _underUa;

    // True while the walk reads what a renderer built to start partway does not draw, or may not:
    // a link there is judged when it is drawn.
    private bool _mayNotDraw;

    // The numbering of the save in progress and the numbers the walk assigned; both null when the
    // document numbers nothing. The lines of a table of contents are built before this walk, so
    // they do not read these: GeneratedContents counts the same headings again for them.
    private HeadingNumbering? _numbering;
    private int _previousTag = -1;
    // The heading and caption references of the walk, whose labels are known once every number is.
    private List<(TextRun Run, ElementSite Site, FallbackTextRule Rule, int Index, bool Chain)>? _fixedRefs;

    // The elements a caption reference can name, by anchor: a table, a list or an image, with the
    // caption the placement holds and whether it draws it. Null until the first, and only filled
    // when the document numbers captions, the one case a caption reference is accepted.
    private Dictionary<string, CaptionHolder>? _captionHolders;

    /// <summary>The heading numbers of this save, or null when the document numbers nothing.</summary>
    internal HeadingNumberTable? Numbers { get; private set; }

    /// <summary>The caption numbers of this save, or null when the document numbers no captions.</summary>
    internal CaptionNumberTable? CaptionNumbers { get; private set; }

    // The captioned placements the scan before the walk found, by position, when captions are numbered.
    private Dictionary<(int Index, int Item), CaptionPlacementSite>? _captionSites;

    // True while the walk reads names the library generated, which start with the reserved prefix a
    // caller's own names may not.
    private bool _readingGenerated;

    // What the fallback-chain checks read: the claim and the document the chain's fonts must
    // belong to, and the styles already checked, null until the first chained style so a document
    // with none allocates nothing.
    private PdfConformance _claim;
    private PdfDocument? _pdf;
    private HashSet<TextStyle>? _chainChecked;
    // True when the document draws every level of a list (Document.DrawNestedListLevels), so an
    // anchor on an item below the second level has an element that draws it. A list laid out as its
    // twin draws two levels still, and its anchor is refused after the layout, as it is with the
    // setting off.
    private bool _deepDrawn;

    /// <summary>The page references the walk found, or null when the elements hold none.</summary>
    internal PageReferenceTable? References { get; private set; }

    /// <summary>Whether an element of the document holds the anchor
    /// <paramref name="name"/>.</summary>
    internal bool Declares(string name) => _byName is not null && _byName.ContainsKey(name);

    /// <summary>Whether a <see cref="PageBreak"/> in the flow starts a label range.</summary>
    internal bool HasBreakLabels { get; private set; }

    /// <summary>
    /// Walks <paramref name="renderers"/>. Throws <see cref="InvalidOperationException"/> for an
    /// anchor two elements hold, and for a labelled break no element follows.
    /// </summary>
    internal static NavigationPlan Build(IReadOnlyList<IRenderer> renderers) =>
        Build(renderers, PdfConformance.None, null, null, false, null);

    /// <summary>
    /// The walk, which also reads every text style that links to an anchor and every page
    /// reference, and refuses before any layout what the elements alone decide: under a
    /// PDF/UA-1 claim, a link to an anchor where links are not tagged and a tagged link with no
    /// description, a style that sets two links, a name no element holds, and a name only an
    /// item below the second level of a list holds. The running bands are read through
    /// <paramref name="header"/> and <paramref name="footer"/>, and those of the page-label ranges
    /// through <paramref name="rangeBands"/>.
    /// </summary>
    internal static NavigationPlan Build(
        IReadOnlyList<IRenderer> renderers, PdfConformance conformance, RunningBand? header, RunningBand? footer,
        bool deepDrawn = false, PdfDocument? pdf = null, IReadOnlyList<RangeBandSite>? rangeBands = null,
        HeadingNumbering? numbering = null, CaptionNumbering? captionNumbering = null)
    {
        var plan = new NavigationPlan
        {
            _underUa = conformance == PdfConformance.PdfUA1,
            _deepDrawn = deepDrawn,
            _claim = conformance,
            _pdf = pdf,
            _numbering = numbering,
            Numbers = numbering is null ? null : new HeadingNumberTable(numbering),
            CaptionNumbers = captionNumbering is null ? null : new CaptionNumberTable(captionNumbering),
        };
        plan.RefuseChapterLevelWithoutHeadingNumbering();
        plan.ScanCaptions(renderers);
        HashSet<ListItem>? deep = null;
        int? trailingBreak = null;

        for (var i = 0; i < renderers.Count; i++)
        {
            switch (renderers[i])
            {
                case PageBreakRenderer { PageBreak.PageLabel: not null }:
                    plan.HasBreakLabels = true;
                    trailingBreak ??= i;
                    continue;
                case PageBreakRenderer:
                    continue;
                case ParagraphRenderer paragraph:
                    plan.Add(paragraph.Paragraph.Anchor, LayoutElementKind.Paragraph, i);
                    // Which runs stand before a start line is known only once the text is wrapped.
                    plan._mayNotDraw = paragraph.StartLine > 0;
                    plan.NoteRuns(paragraph.Paragraph.Runs, new ElementSite(LayoutElementKind.Paragraph, i), paragraph.Paragraph, FallbackTextRule.Paragraph);
                    plan._mayNotDraw = false;
                    break;
                case HeadingRenderer heading:
                    plan.Add(heading.Element.Anchor, LayoutElementKind.Heading, i);
                    plan.AddGenerated(heading.GeneratedAnchor, LayoutElementKind.Heading, i);
                    plan.NoteRuns(heading.Element.BackingRuns, new ElementSite(LayoutElementKind.Heading, i), heading.Element, FallbackTextRule.Paragraph);
                    plan.NoteHeading(heading, i);
                    break;
                case TableRenderer table:
                    plan.Add(table.Element.Anchor, LayoutElementKind.Table, i);
                    if (table.Element.Anchor is not null) plan.NoteWalked(table);
                    plan.NoteCaptionHolder(table.Element.Anchor, CaptionKind.Table, table.Element.Caption, table.DrawsCaptionAtStart);
                    plan.WalkTable(table.Element, i);
                    plan._mayNotDraw = !table.DrawsCaptionAtStart;
                    plan.WalkCaption(table.Element.Caption, LayoutElementKind.Table, i);
                    plan._mayNotDraw = false;
                    break;
                case LayoutImageRenderer image:
                    plan.Add(image.Element.Anchor, LayoutElementKind.Image, i);
                    plan.NoteCaptionHolder(image.Element.Anchor, CaptionKind.Figure, image.Element.Caption, true);
                    plan.WalkCaption(image.Element.Caption, LayoutElementKind.Image, i);
                    break;
                case NoteBlockRenderer noteBlock:
                    plan.Add(noteBlock.Element.Anchor, LayoutElementKind.NoteBlock, i);
                    var held = noteBlock.Element.Paragraphs;
                    for (var item = 0; item < held.Count; item++)
                    {
                        plan.Add(held[item].Anchor, LayoutElementKind.NoteBlock, i, item);
                        plan.NoteRuns(held[item].Runs, new ElementSite(LayoutElementKind.NoteBlock, i, item), held[item], FallbackTextRule.Paragraph);
                    }

                    break;
                case AnchoredBlockRenderer anchored:
                    // The elements of a block are walked as the elements of the flow are, so under PDF/UA-1
                    // a link with no description, an unknown anchor and a font chain are refused before any layout.
                    var inside = anchored.Element.Content;
                    for (var item = 0; item < inside.Count; item++)
                    {
                        var site = new ElementSite(LayoutElementKind.AnchoredBlock, i, item);
                        switch (inside[item])
                        {
                            case Paragraph paragraph:
                                plan.Add(paragraph.Anchor, LayoutElementKind.AnchoredBlock, i, item);
                                plan.NoteRuns(paragraph.Runs, site, paragraph, FallbackTextRule.Paragraph);
                                break;
                            case LayoutImage image:
                                plan.Add(image.Anchor, LayoutElementKind.AnchoredBlock, i, item);
                                plan.NoteCaptionHolder(image.Anchor, CaptionKind.Figure, image.Caption, true, anchored.Element.IsArtifact);
                                plan.WalkCaption(image.Caption, LayoutElementKind.AnchoredBlock, i, item);
                                break;
                        }
                    }

                    break;
                case PreformattedRenderer block:
                    plan.Add(block.Element.Anchor, LayoutElementKind.Preformatted, i);
                    break;
                case ListRenderer list:
                    plan.WalkList(list.Element, i, list.StartItem, ref deep);
                    if (list.Element.Anchor is not null) plan.NoteWalked(list);
                    plan.NoteCaptionHolder(list.Element.Anchor, CaptionKind.List, list.Element.Caption, list.DrawsCaptionAtStart);
                    plan._mayNotDraw = !list.DrawsCaptionAtStart;
                    plan.WalkCaption(list.Element.Caption, LayoutElementKind.List, i);
                    plan._mayNotDraw = false;
                    break;
                case TableOfContentsRenderer contents:
                    plan.WalkContents(contents, i);
                    break;
                case IndexRenderer index:
                    plan.WalkIndex(index, i);
                    break;
            }

            // An element follows every labelled break before it.
            trailingBreak = null;
        }

        if (trailingBreak is { } at)
            throw new InvalidOperationException(
                $"PageBreak {at.ToString(CultureInfo.InvariantCulture)} starts a page-label range, but no element follows it. " +
                "A break with nothing after it is dropped, so the page its range would start on is never created. " +
                "Add an element after the break, or remove its PageLabel.");

        // The bands draw one string in one style, so only a link can sit in one.
        if (header is not null) plan.NoteStyle(header.Style, new ElementSite(LayoutElementKind.Header, 0));
        if (footer is not null) plan.NoteStyle(footer.Style, new ElementSite(LayoutElementKind.Footer, 0));

        // A band's text is cut to the width and resolved per page, so only the style can be
        // checked here; the text is checked as it is drawn.
        if (header is not null) plan.NoteChain(header.Style, null, FallbackTextRule.Drawn, "the header band");
        if (footer is not null) plan.NoteChain(footer.Style, null, FallbackTextRule.Drawn, "the footer band");
        if (header is { IsZoned: true }) plan.NoteZones(header, "the header band");
        if (footer is { IsZoned: true }) plan.NoteZones(footer, "the footer band");

        // The bands of the page-label ranges are read as the document's are, and named by their range.
        if (rangeBands is not null)
            foreach (var site in rangeBands)
            {
                var (band, kind, range) = site;
                plan.NoteStyle(
                    band.Style,
                    new ElementSite(kind == RunningBandKind.Header ? LayoutElementKind.Header : LayoutElementKind.Footer, 0, Range: range));
                plan.NoteChain(band.Style, null, FallbackTextRule.Drawn, site.Subject);
                if (band.IsZoned) plan.NoteZones(band, site.Subject);
            }

        plan.ResolveFixedReferences();
        plan.RefuseUnknownLinks();
        return plan;
    }

    // The places whose links are written as Link elements under PDF/UA-1: a paragraph, a heading,
    // a list, a note block, an anchored block and any caption. A table cell, a running band, a
    // table of contents and an index are not among them.
    private static bool TagsLinksAt(ElementSite site) =>
        site.Caption || site.Kind is LayoutElementKind.Paragraph or LayoutElementKind.Heading
            or LayoutElementKind.List or LayoutElementKind.NoteBlock or LayoutElementKind.AnchoredBlock;

    // Whether a blank link at this site is refused before layout: only where the document surely
    // draws it. Everywhere else the drawing decides. Whether an item below the second level of a
    // list is drawn is settled during the layout, so none of them is read for this.
    private bool ChecksLinksAt(ElementSite site) =>
        TagsLinksAt(site) && !_mayNotDraw && !site.Deeper;

    // The marker of an item is drawn in the item's style whatever its text, so a link in that style
    // is there, described by the item's text or by its URI.
    private void RefuseUndescribedMarker(ListItem item, TextStyle style, ElementSite site)
    {
        if (!_underUa || !ChecksLinksAt(site)) return;
        if (style.LinkUri is not { } uri || !LinkDescription.IsBlank(uri) || !LinkDescription.IsBlank(item.Text)) return;

        // A reference has its text only later, and a run with no style has a refusal of its own.
        if (item.OwnRuns is { } runs)
            foreach (var run in runs)
                if (run is null || run.Style is null || run.IsReference)
                    return;

        throw UndescribedLink(site);
    }

    private static InvalidOperationException UndescribedLink(ElementSite site) => new(
        $"{site} has a link with no text to describe it and a blank LinkUri, and under a PDF/UA-1 claim every " +
        "link carries a description (ISO 14289-1, 7.18.5). Nothing has been laid out, so the document can be " +
        "saved once the link has text or a LinkUri, or the claim is removed.");

    // A link that draws something, has no text but white space and control characters and has a
    // blank URI cannot be described (ISO 14289-1, 7.18.5), which is known from its runs before any
    // layout. An anchor name is never blank. Joining two links can only make this say less than the
    // drawing does, so a link is ended here only where the drawing surely ends it.
    private static void RefuseUndescribedLink(IReadOnlyList<TextRun> runs, ElementSite site)
    {
        string? uri = null;
        var drawn = false;
        var described = false;

        void End()
        {
            if (uri is not null && drawn && !described && LinkDescription.IsBlank(uri))
                throw UndescribedLink(site);
            (uri, drawn, described) = (null, false, false);
        }

        // A run with text and no style is refused where the text is laid out, with its own exception,
        // which stays the one raised.
        foreach (var run in runs)
            if (run is { Style: null, Text.Length: > 0 })
                return;

        foreach (var run in runs)
        {
            // An empty run draws nothing, so it neither makes nor ends a link.
            if (run?.Style is not { } style || (run.Text.Length == 0 && !run.IsReference)) continue;
            var says = !LinkDescription.IsBlank(run.Text) || run.IsReference;

            // Spaces of another target may be drawn with no piece of their own.
            var spaces = !run.IsReference && run.Text.All(LayoutText.IsWordSeparator);
            if (style.LinkUri is { } target)
            {
                if (uri is not null && !string.Equals(uri, target, StringComparison.Ordinal))
                {
                    if (spaces) continue;
                    End();
                }

                uri = target;
                described |= says;

                // Text of no width is not drawn as a link.
                if (LinkDescription.IsBlank(target) && style.MeasureString(run.Text) > 0)
                    foreach (var c in run.Text)
                        drawn |= c != '\n' && !LayoutText.IsWordSeparator(c);
            }
            else if (style.LinkAnchor is not null)
            {
                if (!spaces) End();
            }
            else if (uri is not null && LinkDescription.IsBlank(uri) && !string.IsNullOrWhiteSpace(run.Text)
                && style.MeasureString(run.Text) > 0)
            {
                End();
            }
        }

        End();
    }

    // A style that links to an anchor. Skips a null style: an optional style left unset links
    // nothing, and a null run style is refused by the layout where it draws text.
    private void NoteStyle(TextStyle? style, ElementSite site)
    {
        if (style?.LinkAnchor is not { } name) return;
        if (_underUa && !TagsLinksAt(site)) throw UnderUa(name, site);
        RefuseReserved(name, site.ToString());
        if (style.LinkUri is not null)
            throw new InvalidOperationException(
                $"The style of {site} sets both LinkUri and LinkAnchor, and a link has one target. " +
                "Nothing has been laid out, so the document can be saved once one of them is removed.");
        (_uses ??= []).Add((name, site));
    }

    /// <summary>
    /// The runs and cell styles this thread's walks have read, so a test can see that each is read
    /// once. Not a count of anything the library reports.
    /// </summary>
    [ThreadStatic]
    internal static int StylesRead;

    // repeating is true for the runs of a table row that is drawn again on every page, where an
    // anchor would name a place on each of them. With links false only the chain is read, for runs
    // an earlier walk has already registered.
    private void NoteRuns(
        IReadOnlyList<TextRun>? runs, ElementSite site, object owner, FallbackTextRule rule,
        bool repeating = false, bool chain = true, bool links = true)
    {
        if (runs is null) return;
        if (_underUa && links && ChecksLinksAt(site)) RefuseUndescribedLink(runs, site);
        for (var i = 0; i < runs.Count; i++)
        {
            StylesRead++;
            var run = runs[i];

            // Read before the null-style skip: a run with no style that yields no word is a marker
            // and still names a place.
            if (links && run?.Anchor is { } runAnchor) AddRun(runAnchor, site, i, repeating, run, owner);
            if (run is null || run.Style is null) continue;
            if (links)
            {
                if (run.IsReference) NoteReference(run, site, owner, rule, i, chain);
                else NoteStyle(run.Style, site);
            }

            // A page reference's label is not known yet; its style is checked, its text is
            // checked as it is drawn.
            if (chain && run.Style.HasChain)
                NoteChain(
                    run.Style, run.IsReference ? null : run.Text, rule, new FallbackSite(site, Run: i),
                    replaced: run.ActualText is not null);

            // An item below the second level is read for its chain only by ReadDrawnLevels, which
            // passes links false, so the label of a heading reference there is read where a direct
            // run is: under its limits (ListItemWalk), not those of the element walk.
            if (!links && chain && run.IsReference && run.HasFixedLabel && run.Style.HasChain
                && References is { } table && table.EntryFor(run) is { IsFixed: true } entry)
                NoteLabel(
                    run.Style, entry.Label, entry.Parts, rule, site, i,
                    run.ReferencesCaption ? "caption" : "heading");
        }
    }

    // The label of a heading or caption reference is fixed before any layout, so a character its chain cannot
    // draw is refused here, as the same character in a direct run is, and not after the layout.
    private void NoteLabel(
        TextStyle style, string label, IReadOnlyList<(string Text, string? ActualText)>? parts,
        FallbackTextRule rule, ElementSite site, int index, string kind)
    {
        var at = index.ToString(CultureInfo.InvariantCulture);
        var where = $"{site}, the label of the {kind} reference at run {at}";
        if (parts is null)
        {
            NoteChain(style, label, rule, new FallbackSite(site, Label: where));
            return;
        }

        foreach (var (text, actualText) in parts)
            NoteChain(style, text, rule, new FallbackSite(site, Label: where), replaced: actualText is not null);
    }

    /// <summary>
    /// The fallback-chain checks for one style and, when given, the text drawn in it: the
    /// document's own fonts, the primary font, and under a claim the characters. A style without a
    /// chain returns at once, so a document without one reads nothing beyond the style.
    /// </summary>
    private void NoteChain(
        TextStyle? style, string? text, FallbackTextRule rule, FallbackSite site, bool replaced = false)
    {
        if (style is null || !style.HasChain) return;
        _chainChecked ??= new HashSet<TextStyle>(ReferenceEqualityComparer.Instance);
        if (_chainChecked.Add(style)) FallbackChecks.CheckStyle(style, _pdf, _claim, site);
        if (text is not null) FallbackChecks.CheckText(style, text, 0, text.Length, rule, _claim, site, replaced);
    }

    private void NoteReference(TextRun run, ElementSite site, object owner, FallbackTextRule rule, int index, bool chain)
    {
        var name = run.ReferenceAnchor!;
        if (_underUa && !TagsLinksAt(site)) throw UnderUa(name, site);
        RefuseReserved(name, site.ToString());
        if (run.ReferencesHeading)
        {
            if (_numbering is null)
                throw new InvalidOperationException(
                    $"{site} holds a heading reference to the anchor \"{name}\", but the document has no " +
                    "HeadingNumbering, so no heading has a number to print. Nothing has been laid out, so the " +
                    "document can be saved once HeadingNumbering is set or the reference is removed.");
            if (owner is Heading)
                throw new InvalidOperationException(
                    $"{site} holds a heading reference to the anchor \"{name}\" inside a heading, whose text is " +
                    "fixed when the heading is built. Nothing has been laid out, so the document can be saved " +
                    "once the reference is moved to a paragraph, a table cell or a list item.");
            (_fixedRefs ??= []).Add((run, site, rule, index, chain));
        }
        else if (run.ReferencesCaption)
        {
            if (CaptionNumbers is null)
                throw new InvalidOperationException(
                    $"{site} holds a caption reference to the anchor \"{name}\", but the document has no " +
                    "CaptionNumbering, so no caption has a number to print. Nothing has been laid out, so the " +
                    "document can be saved once CaptionNumbering is set or the reference is removed.");
            if (owner is Heading)
                throw new InvalidOperationException(
                    $"{site} holds a caption reference to the anchor \"{name}\" inside a heading, whose text is " +
                    "fixed when the heading is built. Nothing has been laid out, so the document can be saved " +
                    "once the reference is moved to a paragraph, a table cell or a list item.");
            (_fixedRefs ??= []).Add((run, site, rule, index, chain));
        }

        if (run.Style.LinkUri is not null || run.Style.LinkAnchor is not null)
            throw new InvalidOperationException(
                $"The {ReferenceKind(run)} reference to the anchor \"{name}\" in {site} is given a style that sets " +
                (run.Style.LinkUri is not null ? "LinkUri" : "LinkAnchor") +
                ", but a reference is always a link to its own anchor. " +
                "Nothing has been laid out, so the document can be saved once the style is replaced.");
        (_uses ??= []).Add((name, site));
        (References ??= new PageReferenceTable()).Add(run, site);
    }

    private static string ReferenceKind(TextRun run) =>
        run.ReferencesHeading ? "heading" : run.ReferencesCaption ? "caption" : "page";

    internal static string Describe(Heading heading, ElementSite site)
    {
        var text = heading.Text.Length > 40 ? heading.Text[..40] + "..." : heading.Text;
        return $"{site} (level {heading.Level.ToString(CultureInfo.InvariantCulture)}, text \"{text}\")";
    }

    // Numbers the heading, when the document numbers its headings, and gives its renderer the
    // number to draw. The numbering is read here, once per save and in element order, never by a
    // layout, so a measuring run cannot count a heading twice. A save that numbers nothing clears
    // what an earlier save that could not complete left on the renderer.
    private void NoteHeading(HeadingRenderer renderer, int index)
    {
        if (_numbering is null || Numbers is null)
        {
            renderer.ApplyNumber(null);
            return;
        }

        var heading = renderer.Element;
        var site = new ElementSite(LayoutElementKind.Heading, index);
        var where = Describe(heading, site);

        // ISO 14289-1, 7.4.2 reads the heading tags of every heading, numbered or not: H1 is the
        // first, and a descent does not skip a level. The tag is the one HeadingRenderer chooses.
        var tag = heading.Level is >= 0 and <= 4 ? heading.Level : 5;
        if (_underUa)
        {
            if (_previousTag < 0 ? tag != 0 : tag > _previousTag + 1)
                throw new InvalidOperationException(
                    $"The heading {where} is tagged H{(tag + 1).ToString(CultureInfo.InvariantCulture)}" +
                    (_previousTag < 0
                        ? ", but under a PDF/UA-1 claim the first heading must be H1 (ISO 14289-1, 7.4.2). "
                        : $" after H{(_previousTag + 1).ToString(CultureInfo.InvariantCulture)}, which skips a " +
                          "heading level, and ISO 14289-1, 7.4.2 does not allow that. ") +
                    "Nothing has been laid out, so the document can be saved once the levels are fixed or the claim changed.");
            _previousTag = tag;
        }

        if (!heading.Numbered)
        {
            renderer.ApplyNumber(null);
            Numbers.AddUnnumbered(heading.Anchor);
            return;
        }

        if (heading.Level is < 0 or > 5)
            throw new InvalidOperationException(
                $"The heading {where} is numbered, but a level below 0 or above 5 has no heading tag a number " +
                "of that depth could match, because the structure types stop at H6. Nothing has been laid out, so " +
                "the document can be saved once the level is between 0 and 5 or Numbered is false.");

        var style = CheckNumberStyle(
            heading.BackingRuns[0].Style,
            $"The style the number of the heading {where} is drawn in, that of its first run,");

        var number = Numbers.Assign(heading.Level, where);
        CaptionNumbers?.HeadingCounted(heading.Level);
        var prefix = Numbers.PrefixOf(number);
        var run = new TextRun(prefix, style);
        renderer.ApplyNumber(run);
        NoteChain(style, prefix, FallbackTextRule.Paragraph,
            new FallbackSite(site, Label: $"{site}, the number drawn before its text"));
        Numbers.Add(new HeadingNumber(renderer, index, number, prefix), heading.Anchor);
    }

    // The number is drawn in the style of the first run of the heading or caption it is in, without
    // that run's link, because the number is not part of a link the first run is. A first run that
    // draws no text is never read by the layout, yet its style becomes the number's. So the style
    // gets, here, every check a style gets that a run draws text in, while the document can still
    // be saved again (#301): the size and colour (ParagraphRenderer.TakeLineHeight, through
    // LayoutValidation.ValidateStyle), a Standard14 value the enumeration names (the font name
    // table indexed in PdfFontResource.BaseFontName), a font handle this document can draw
    // (PdfDocument.CanDrawFont, the test RefuseUndefinedForeignFonts makes at save), and the
    // fallback chain (NoteChain, by the caller). Returns the style the number is drawn in.
    private TextStyle CheckNumberStyle(TextStyle first, string owner)
    {
        var style = first.LinkUri is null && first.LinkAnchor is null ? first : first.WithoutLink();
        try
        {
            LayoutValidation.ValidateStyle(style, owner);
        }
        catch (InvalidOperationException e)
        {
            throw new InvalidOperationException(
                e.Message + " Nothing has been laid out, so the document can be saved once the style is fixed.", e);
        }

        if (!style.FontRef.IsEmbedded && !Enum.IsDefined(style.FontRef.Standard14))
            throw new InvalidOperationException(
                $"{owner} sets FontRef to the undefined Standard-14 value " +
                $"{((int)style.FontRef.Standard14).ToString(CultureInfo.InvariantCulture)}, which cannot be " +
                "drawn. Nothing has been laid out, so the document can be saved once the style is fixed.");

        if (style.FontRef.IsEmbedded && _pdf is not null && !_pdf.CanDrawFont(style.FontRef.Embedded))
            throw new InvalidOperationException(
                $"{owner} is the embedded font {style.FontRef.Embedded.ResourceName}, which belongs to a " +
                "different document, and this document defines no font under that resource name. " +
                "Nothing has been laid out, so the document can be saved once the style names a font " +
                "this document embedded.");

        return style;
    }

    // The label of each heading and caption reference, now every number is known. A name no element
    // holds is left to the unknown-name refusal that follows.
    private void ResolveFixedReferences()
    {
        if (_fixedRefs is null) return;
        foreach (var (run, site, rule, index, chain) in _fixedRefs)
        {
            var name = run.ReferenceAnchor!;
            if (_byName is null || !_byName.TryGetValue(name, out var found)) continue;
            var held = _anchors[found].Site;
            IReadOnlyList<(string Text, string? ActualText)>? parts = null;
            var label = run.ReferencesCaption
                ? CaptionLabel(run, site, name, held)
                : HeadingLabel(run, site, name, held, out parts);
            if (label is null) continue;
            label = LayoutText.ControlSpacesToSpaces(label);

            // Read where the element walk reads a direct run in the same item; an item below the
            // second list level is read by ReadDrawnLevels instead (NoteRuns).
            if (chain)
                NoteLabel(run.Style, label, parts, rule, site, index, run.ReferencesCaption ? "caption" : "heading");

            References!.SetFixedLabel(run, label, parts);
        }
    }

    // The text of a heading reference, or null when the document numbers no headings.
    private string? HeadingLabel(
        TextRun run, ElementSite site, string name, AnchorSite held,
        out IReadOnlyList<(string Text, string? ActualText)>? parts)
    {
        parts = null;
        if (Numbers is null || _numbering is null) return null;
        if (held.Kind != LayoutElementKind.Heading || held.Run >= 0)
            throw new InvalidOperationException(
                $"{site} holds a heading reference to the anchor \"{name}\", which sits on {held}, not on a " +
                "heading's own Anchor. Nothing has been laid out, so the document can be saved once the " +
                "reference names the Anchor of a heading.");
        if (!Numbers.TryGet(name, out var number) || number is null)
            throw new InvalidOperationException(
                $"{site} holds a heading reference to the anchor \"{name}\", which sits on {held}, a heading " +
                "with Numbered set to false, so there is no number to print. Nothing has been laid out, so the " +
                "document can be saved once Numbered is true or the reference is removed.");

        var label = number.Number;
        if (run.IncludesTitle)
        {
            var heading = number.Renderer.Element;
            parts = heading.LabelParts(label + _numbering.TitleSeparator);
            label += _numbering.TitleSeparator + heading.Text;
        }
        return label;
    }

    // The text of a caption reference: the label and its separator when the run asks for them, and
    // the count, which already leads with the chapter part. The refusals come in the order the
    // remarks of TextRun.CaptionReference give.
    private string? CaptionLabel(TextRun run, ElementSite site, string name, AnchorSite held)
    {
        if (CaptionNumbers is not { } numbers) return null;
        var start = $"{site} holds a caption reference to the anchor \"{name}\", which sits on {held}";
        const string Ending = " Nothing has been laid out, so the document can be saved once ";
        if (_captionHolders is null || !_captionHolders.TryGetValue(name, out var holder) || held.Run >= 0)
            throw new InvalidOperationException(
                $"{start}, not on the Anchor of a table, a list or an image.{Ending}the reference names the Anchor of a " +
                "table, a list or an image.");
        if (numbers.CounterOf(holder.Kind) is not { } counter)
            throw new InvalidOperationException(
                $"{start}, whose kind the document numbers no captions of, so there is no number to print.{Ending}" +
                "the document numbers that kind or the reference is removed.");
        if (holder.Caption is null)
            throw new InvalidOperationException(
                $"{start}, which has no caption, so there is no number to print.{Ending}the element has a Caption or " +
                "the reference is removed.");
        if (!holder.Caption.Numbered)
            throw new InvalidOperationException(
                $"{start}, whose caption has Numbered set to false, so there is no number to print.{Ending}" +
                "Numbered is true or the reference is removed.");
        if (numbers.NumberOf(holder.Caption) is not { } number || !holder.Draws || holder.InArtifactBlock)
            throw new InvalidOperationException(
                $"{start}, a placement that draws no caption with a number, so there is none to print.{Ending}" +
                "the placement draws its caption or the reference is removed.");

        return (run.IncludesLabel && counter.Label.Length > 0 ? counter.Label + counter.LabelSeparator : "") + number.Count;
    }

    private static InvalidOperationException UnderUa(string name, ElementSite site) =>
        new($"{site} links to the anchor \"{name}\", which a PDF/UA-1 claim refuses: the link would be " +
            "untagged, and ISO 14289-1, 7.18.5 does not allow that. Nothing has been laid out, so the document " +
            "can be saved once the link is removed or the claim changed.");

    // The runs of a caption are read as a paragraph's are, in the paragraph the caption's renderer
    // lays out, so a link, an anchor, a page reference or a fallback chain in a caption is refused
    // or registered here, before any layout, and not at the draw. A counted caption is counted
    // here, in element order, and its runs are read with the paragraph that holds its number as
    // their owner, so a message names the run the caller wrote and the registration of an anchor
    // matches the paragraph the renderer reports it from.
    private void WalkCaption(Caption? caption, LayoutElementKind kind, int index, int item = -1)
    {
        if (caption is null) return;
        var site = new ElementSite(kind, index, Item: item, Caption: true);
        if (CaptionNumbers is { } numbers && _captionSites is not null
            && _captionSites.TryGetValue((index, item), out var placement) && numbers.IsCounted(placement))
        {
            var numbered = CountCaption(numbers, placement, site);
            NoteRuns(caption.Runs, site, numbered, FallbackTextRule.Paragraph);
            return;
        }

        // A placement of a caption that is counted at another placement of its element reads the
        // paragraph with the number as the owner of its runs, as the renderer made for it reports.
        var body = CaptionNumbers?.BodyOf(caption) ?? caption.Body;
        NoteRuns(body.Runs, site, body, FallbackTextRule.Paragraph);
    }

    // Records which element holds an anchor a caption reference can name, with its caption and whether
    // its placement draws it, for the resolve at the end of the walk. Nothing is recorded when the
    // document numbers no captions, because a caption reference is refused there before it is read.
    private void NoteCaptionHolder(string? anchor, CaptionKind kind, Caption? caption, bool draws, bool inArtifactBlock = false)
    {
        if (anchor is null || CaptionNumbers is null) return;
        (_captionHolders ??= new Dictionary<string, CaptionHolder>(StringComparer.Ordinal))[anchor] =
            new CaptionHolder(kind, caption, draws, inArtifactBlock);
    }

    // Gives one counted placement its number and returns the paragraph that draws it.
    private Paragraph CountCaption(CaptionNumberTable numbers, CaptionPlacementSite placement, ElementSite site)
    {
        var caption = placement.Caption;
        TextStyle? first = caption.Runs[0].Style;
        var where = site.ToString();
        if (first is null)
            throw new InvalidOperationException(
                $"{where} is numbered, but its first run has no style, and the number is drawn in the style of the first " +
                "run. Nothing has been laid out, so the document can be saved once the run is given a style, " +
                "Caption.Numbered is false or the counter of its kind is null.");

        var style = CheckNumberStyle(first, $"The style the number of {where} is drawn in, that of its first run,");
        var chapterLevel = numbers.CounterOf(placement.Kind)!.ChapterLevel;
        var count = numbers.Assign(placement.Kind, where, chapterLevel is { } level ? Numbers!.PrefixThrough(level) : null);
        var prefix = numbers.PrefixOf(placement.Kind, count);
        var body = caption.NumberedBody(new TextRun(prefix, style));
        NoteChain(style, prefix, FallbackTextRule.Paragraph,
            new FallbackSite(site, Label: $"{site}, the number drawn before its text"));
        numbers.Add(new CaptionNumber(placement.Kind, site, count, prefix, caption), body);
        return body;
    }

    // A chapter level reads the number of the heading a caption follows, so a document with no heading
    // numbering has nothing to prefix. Refused whether or not a caption is counted, so the outcome does
    // not depend on which elements the document holds.
    private void RefuseChapterLevelWithoutHeadingNumbering()
    {
        if (CaptionNumbers is not { } numbers || Numbers is not null) return;
        foreach (var kind in new[] { CaptionKind.Figure, CaptionKind.Table, CaptionKind.List })
            if (numbers.CounterOf(kind)?.ChapterLevel is { } level)
                throw new InvalidOperationException(
                    $"The caption counter of {kind.ToString().ToLowerInvariant()}s has ChapterLevel {level.ToString(CultureInfo.InvariantCulture)}, " +
                    "which prefixes the count with the heading number through that level, but the document sets no " +
                    "HeadingNumbering, so no heading has a number. Nothing has been laid out, so the document can be " +
                    "saved once HeadingNumbering is set or ChapterLevel is null.");
    }

    // Reads, before any layout, the placements of captioned elements when the document numbers
    // captions, and refuses a caption that would carry one number in two places: a counted caption
    // that two different elements hold, or that two placements both draw. Placements of one element
    // that do not all draw the caption (the pieces of a table made by hand) are one placement. Read
    // before the walk so the refusal does not depend on which placement comes first.
    private void ScanCaptions(IReadOnlyList<IRenderer> renderers)
    {
        if (CaptionNumbers is not { } numbers) return;
        var groups = new Dictionary<Caption, List<CaptionPlacementSite>>(ReferenceEqualityComparer.Instance);
        _captionSites = [];
        for (var i = 0; i < renderers.Count; i++)
        {
            foreach (var (item, placement) in CaptionNumberTable.CaptionsOf(renderers[i], i))
            {
                _captionSites[(i, item)] = placement;
                if (!groups.TryGetValue(placement.Caption, out var list)) groups[placement.Caption] = list = [];
                list.Add(placement);
            }
        }

        foreach (var list in groups.Values)
        {
            if (list.Count < 2 || !list.Exists(p => numbers.IsCounted(p))) continue;
            var other = list.FindIndex(p => !ReferenceEquals(p.Element, list[0].Element));
            if (other < 0)
            {
                var drawing = list.FindAll(p => p.Draws);
                if (drawing.Count < 2) continue;
                throw SharedCaption(drawing[0].Site, drawing[1].Site);
            }

            throw SharedCaption(list[0].Site, list[other].Site);
        }
    }

    private readonly record struct CaptionHolder(CaptionKind Kind, Caption? Caption, bool Draws, bool InArtifactBlock);

    private static InvalidOperationException SharedCaption(ElementSite first, ElementSite second) => new(
        $"One numbered Caption is reached from {first} and from {second}, so it would carry one number in two places. " +
        "Nothing has been laid out, so the document can be saved once each element has a Caption of its own, or " +
        "Caption.Numbered is false.");

    // A name the library generates starts with a prefix a caller's own names may not use, so the two
    // never collide. The routes a caller's name takes into the plan call this: an element's anchor,
    // a run's, a link, a page, heading or caption reference and an index entry's. Only the walk of the
    // generated elements, which sets _readingGenerated, may carry one. The table on
    // HeadingNumbering gives the order of this refusal among a heading reference's others.
    private void RefuseReserved(string name, string where)
    {
        if (_readingGenerated || !AnchorNames.IsReserved(name)) return;
        throw new InvalidOperationException(
            $"The anchor \"{name}\" on {where} starts with \"{AnchorNames.ReservedPrefix}\", which the library " +
            "keeps for the names it generates. Nothing has been laid out, so the document can be saved once " +
            "the name is changed.");
    }

    // The destination the contents generated for a heading, added as a name no caller holds.
    private void AddGenerated(string? name, LayoutElementKind kind, int index)
    {
        if (name is null) return;
        _readingGenerated = true;
        try
        {
            Add(name, kind, index);
        }
        finally
        {
            _readingGenerated = false;
        }
    }

    // The lines of a table of contents are paragraphs the document builds, so they are read like
    // any paragraph: each title links to its heading, each label is a page reference, and a
    // style's fallback chain is checked. The names are the generated ones, which are allowed here.
    private void WalkContents(TableOfContentsRenderer contents, int index)
    {
        var site = new ElementSite(LayoutElementKind.TableOfContents, index);
        _readingGenerated = true;
        try
        {
            foreach (var paragraph in contents.Paragraphs)
                NoteRuns(paragraph.Runs, site, paragraph, FallbackTextRule.Paragraph);
        }
        finally
        {
            _readingGenerated = false;
        }
    }

    // The lines of an index change with the pagination, so the walk reads what does not: the
    // anchors its entries name, which are a caller's, and the style and terms its chain is checked
    // against. The labels are checked as they are drawn, as a page reference's are.
    private void WalkIndex(IndexRenderer index, int position)
    {
        var site = new ElementSite(LayoutElementKind.Index, position);
        NoteChain(index.Style, null, FallbackTextRule.Paragraph, new FallbackSite(site));
        foreach (var (term, anchors) in index.Terms)
        {
            NoteChain(index.Style, term, FallbackTextRule.Paragraph, new FallbackSite(site));
            foreach (var anchor in anchors)
            {
                RefuseReserved(anchor, site.ToString());
                (_uses ??= []).Add((anchor, site));
            }
        }
    }

    private void WalkTable(TableElement table, int index)
    {
        var rows = table.Rows;
        NoteStyle(table.DefaultCellStyle, new ElementSite(LayoutElementKind.Table, index));
        if (table.DefaultCellStyle is { HasChain: true })
            NoteChain(
                table.DefaultCellStyle, null, FallbackTextRule.Cell,
                new FallbackSite(new ElementSite(LayoutElementKind.Table, index), Tail: " (the table's default cell style)"));

        // The rows the table draws again on every page, which only the elements decide.
        var repeated = TableRenderer.RepeatedHeaderRows(rows);
        for (var r = 0; r < rows.Count; r++)
        {
            var cells = rows[r].Cells;
            for (var c = 0; c < cells.Count; c++)
            {
                var cell = cells[c];
                if (cell is null) continue;
                var site = new ElementSite(LayoutElementKind.Table, index, Row: r, Cell: c);

                // The cell's own style is read whether it styles a string or, in a run cell,
                // nothing, and so is each run's.
                StylesRead++;
                NoteStyle(cell.Style, site);
                if (cell.Runs is { } runs)
                {
                    // The cell's own style does not style its runs, but its chain is refused all
                    // the same, as an unused default cell style's is.
                    if (cell.Style is { HasChain: true } own)
                        NoteChain(own, null, FallbackTextRule.Cell, new FallbackSite(site));
                    NoteRuns(runs, site, cell, FallbackTextRule.Cell, repeating: r < repeated);
                }
                else
                {
                    // A string cell draws in its own style, else the table's, else the default.
                    var style = cell.Style ?? table.DefaultCellStyle;
                    if (style is { HasChain: true })
                        NoteChain(style, cell.Content, FallbackTextRule.Cell, new FallbackSite(site));
                }
            }
        }
    }

    // The style of an item is checked whatever its text. An item with a null text has no runs, and
    // is refused where its text is read, with its own exception.
    //
    // This reads the first two levels of a list. The items below are read for their links here, and
    // for their chain by ReadDrawnLevels (TextStyle.FallbackFonts says which items). The text and
    // the marker are read only for an item whose resolved style holds a chain, so an item without
    // one costs a style read.
    private void NoteItem(ListItem item, ElementSite site, TextStyle? inherited, ListElement? list, int level, int ordinal)
    {
        NoteStyle(item.Style, site);
        if (item.HasNullText) return;
        NoteRuns(item.OwnRuns, site, item, FallbackTextRule.Paragraph, chain: list is not null);
        if (list is not null)
        {
            NoteItemChain(item, site, inherited, list, level, ordinal);
            RefuseUndescribedMarker(item, item.Style ?? inherited ?? TextStyle.Default, site);
        }
    }

    // The text and the marker of an item, in the style it resolves to, for the levels this class
    // reads (a twin's included). The runs of an item built from runs carry their own styles, read
    // with the runs.
    private void NoteItemChain(ListItem item, ElementSite site, TextStyle? inherited, ListElement list, int level, int ordinal)
    {
        var resolved = item.Style ?? inherited ?? TextStyle.Default;
        if (!resolved.HasChain) return;
        if (item.OwnRuns is null)
            NoteChain(resolved, item.Text, FallbackTextRule.Paragraph, new FallbackSite(site));
        var marker = level > 1 && list.Style == ListStyle.Unordered
            ? ListRenderer.UnorderedMarker(level, resolved)
            : list.FormatMarker(ordinal);
        // A marker drawn as a path, or not at all, puts no character in a font.
        var text = ListRenderer.MarkerShape(list.Style, resolved, marker) is null ? marker : null;
        NoteChain(resolved, text, FallbackTextRule.Paragraph, new FallbackSite(site, Marker: true));
    }

    // A name that no element holds, or that only an item the layout never draws holds, is refused
    // while the document can still be saved.
    private void RefuseUnknownLinks()
    {
        if (_uses is null) return;
        foreach (var (name, site) in _uses)
        {
            if (_byName is null || !_byName.TryGetValue(name, out var found))
                throw new InvalidOperationException(
                    $"{site} links to the anchor \"{name}\", but no element holds an anchor of that name. " +
                    "Nothing has been laid out, so the document can be saved once the name is fixed or an element " +
                    "is given that Anchor.");
            if (_anchors[found].Site.Deeper && !_deepDrawn)
                throw new InvalidOperationException(
                    $"{site} links to the anchor \"{name}\", which sits on {_anchors[found].Site}, an item the layout " +
                    "neither lays out nor draws, so the link has nowhere to go. Nothing has been laid out, so " +
                    "the document can be saved once the anchor is on an item of the first two levels.");
        }
    }

    /// <summary>
    /// With every level drawn, refuses before any layout what only a list drawn that way refuses,
    /// once it is known whether the document lays every list out as its twin
    /// (<paramref name="listsAsTwin"/>). In a twin a link to an anchor on an item below the second
    /// level is refused as it is with the setting off, with the same message. Otherwise an anchor
    /// that a list draws twice is refused as an anchor held by two elements is. The check comes
    /// after the walk of the elements, which reads every item as it always did and is never
    /// stopped by it.
    /// </summary>
    internal void RefuseDeepAnchors(IReadOnlyList<IRenderer> renderers, bool listsAsTwin)
    {
        if (!_deepDrawn) return;

        if (listsAsTwin)
        {
            if (_uses is null) return;
            foreach (var (name, site) in _uses)
            {
                if (_byName is not null && _byName.TryGetValue(name, out var found) && _anchors[found].Site.Deeper)
                    throw DeepLink(name, site, found);
            }

            return;
        }

        // The paths to an item are counted up to the most a list draws; what is past that, or a
        // loop, is left to the layout, which refuses it.
        var seen = new HashSet<ListItem>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < renderers.Count; index++)
        {
            if (renderers[index] is not ListRenderer list) continue;
            var walk = new ListItemWalk();
            var items = list.Element.Items;
            for (var item = 0; item < items.Count; item++)
            {
                if (items[item].Children is not { } children) continue;
                for (var child = 0; child < children.Count; child++)
                {
                    if (children[child].Children is null) continue;
                    walk.Begin(children[child], TextStyle.Default, 3);
                    while (walk.Next(out var below))
                    {
                        // The first occurrence was added by the walk of the elements. An item that holds
                        // an anchor on a run is marked seen as one that holds its own is, so a run in
                        // an item the list draws twice is refused as the item's anchor is.
                        var holds = below.Item.Anchor is not null || HoldsRunAnchor(below.Item.OwnRuns);
                        if (holds && !seen.Add(below.Item) && _byName is not null)
                        {
                            Add(below.Item.Anchor, LayoutElementKind.List, index, item, child, deeper: true);
                            if (below.Item.OwnRuns is { } ownRuns)
                                for (var run = 0; run < ownRuns.Count; run++)
                                    if (ownRuns[run].Anchor is { } again)
                                        Add(again, LayoutElementKind.List, index, item, child, deeper: true, run: run, held: ownRuns[run], owner: below.Item);
                        }

                        walk.Accept(below);
                    }
                }
            }
        }
    }

    private InvalidOperationException DeepLink(string name, ElementSite site, int found) => new(
        $"{site} links to the anchor \"{name}\", which sits on {_anchors[found].Site}, an item the layout " +
        "neither lays out nor draws, so the link has nowhere to go. Nothing has been laid out, so " +
        "the document can be saved once the anchor is on an item of the first two levels.");

    private void WalkList(ListElement list, int index, int startItem, ref HashSet<ListItem>? deep)
    {
        Add(list.Anchor, LayoutElementKind.List, index);
        var items = list.Items;
        NoteStyle(list.DefaultStyle, new ElementSite(LayoutElementKind.List, index));
        if (list.DefaultStyle is { HasChain: true })
            NoteChain(
                list.DefaultStyle, null, FallbackTextRule.Paragraph,
                new FallbackSite(new ElementSite(LayoutElementKind.List, index), Tail: " (the list's default style)"));
        var listStyle = list.DefaultStyle ?? TextStyle.Default;

        for (var item = 0; item < items.Count; item++)
        {
            var top = items[item];
            _mayNotDraw = item < startItem;
            Add(top.Anchor, LayoutElementKind.List, index, item);
            NoteItem(top, new ElementSite(LayoutElementKind.List, index, item), listStyle, list, 1, item + 1);
            if (top.Children is not { } children) continue;

            var itemStyle = top.Style ?? listStyle;
            for (var child = 0; child < children.Count; child++)
            {
                var second = children[child];
                Add(second.Anchor, LayoutElementKind.List, index, item, child);
                NoteItem(second, new ElementSite(LayoutElementKind.List, index, item, child), itemStyle, list, 2, child + 1);
                if (second.Children is null) continue;

                // ReadDrawnLevels reads the items below this one for a chain; which items, and what
                // happens past the limits of that walk, is on TextStyle.FallbackFonts.
                if (_deepDrawn) (_drawnLevels ??= []).Add(new DrawnLevels(list, index, item, child, second, second.Style ?? itemStyle));

                // Below the second level nothing is drawn, so these items matter only for the
                // anchors they hold and the styles they set, which are read like any other. The
                // visited set ends a cycle and keeps a subtree reached from many parents to
                // one visit.
                deep ??= new HashSet<ListItem>(ReferenceEqualityComparer.Instance);
                var pending = new Stack<ListItem>();
                foreach (var next in second.Children)
                    if (deep.Add(next)) pending.Push(next);
                while (pending.Count > 0)
                {
                    var below = pending.Pop();
                    Add(below.Anchor, LayoutElementKind.List, index, item, child, deeper: true);
                    NoteItem(below, new ElementSite(LayoutElementKind.List, index, item, child, Deeper: true), null, null, 0, 0);
                    if (below.Children is null) continue;
                    foreach (var next in below.Children)
                        if (deep.Add(next)) pending.Push(next);
                }
            }
        }

        _mayNotDraw = false;
    }

    // A zoned band keeps TextStyle.Default as its own style and draws each zone's runs in their own,
    // so those are the styles to read. Their text is resolved for each page and cut to the zone, so
    // it is checked as it is drawn, like the text of a string band.
    private void NoteZones(RunningBand band, string where)
    {
        for (var z = 0; z < 3; z++)
        {
            var runs = (z == 0 ? band.Left : z == 1 ? band.Center : band.Right)?.Runs;
            if (runs is null) continue;
            for (var r = 0; r < runs.Count; r++)
            {
                if (runs[r]?.Style is { HasChain: true } style)
                    NoteChain(style, null, FallbackTextRule.Drawn, new FallbackSite(default, where, Zone: z, Run: r));
            }
        }
    }

    // The roots of the items below the second level that the document draws when every level is
    // drawn, in the order the elements were walked. Null until the first, so a document without a
    // list three levels deep allocates nothing.
    private List<DrawnLevels>? _drawnLevels;

    private readonly record struct DrawnLevels(
        ListElement List, int Index, int Item, int Child, ListItem Second, TextStyle SecondStyle);

    /// <summary>
    /// With every level drawn, checks the text and the marker of the items below the second level
    /// of the lists the document holds, in the style each draws in, before any layout. A list that
    /// is later laid out as its twin is read too, because a list can become its twin during the
    /// layout and nothing here can predict that. Which items that is, and what happens past the
    /// limits of the walk, is stated once, on <see cref="TextStyle.FallbackFonts"/>.
    /// </summary>
    internal void ReadDrawnLevels()
    {
        if (!_deepDrawn || _drawnLevels is null) return;

        ListItemWalk? walk = null;
        var walked = -1;
        foreach (var (list, index, item, child, second, secondStyle) in _drawnLevels)
        {
            if (walked != index || walk is null)
            {
                walk = new ListItemWalk();
                walked = index;
            }

            walk.Begin(second, secondStyle, firstLevel: 3);
            while (walk.Next(out var node))
            {
                // The walk records what a list cannot draw and the layout refuses it; this one only
                // reads what is there. An item with a null text has nothing to read, but its
                // children do: a twin refuses the null text nowhere, so skipping the subtree
                // would let a character below it through.
                if (!node.Item.HasNullText)
                {
                    var site = new ElementSite(LayoutElementKind.List, index, item, child, Deeper: true);
                    NoteRuns(node.Item.OwnRuns, site, node.Item, FallbackTextRule.Paragraph, links: false);
                    NoteItemChain(node.Item, site, node.Style, list, node.Level, node.Seq);
                }

                walk.Accept(node);
            }
        }
    }

    private static bool HoldsRunAnchor(IReadOnlyList<TextRun>? runs)
    {
        if (runs is null) return false;
        for (var i = 0; i < runs.Count; i++)
            if (runs[i]?.Anchor is not null) return true;
        return false;
    }

    // An anchor on a run: the site is the element's, with the run's index, and every way the name
    // is refused before a layout is refused here.
    private void AddRun(string name, ElementSite at, int run, bool repeating, TextRun held, object owner)
    {
        var site = new AnchorSite(at.Kind, at.Index, at.Item, at.Child, at.Deeper, at.Row, at.Cell, run, at.Caption);
        if (repeating)
            throw new InvalidOperationException(
                $"The anchor \"{name}\" is on a run of {site}, a row that is drawn again at the top of every page, " +
                "so the anchor would name a place on each of them and a name has one. " +
                "Nothing has been laid out, so the document can be saved once the anchor is on a run of another row.");
        Add(name, at.Kind, at.Index, at.Item, at.Child, at.Deeper, at.Row, at.Cell, run, held, owner, at.Caption);
    }

    private void Add(
        string? name, LayoutElementKind kind, int index, int item = -1, int child = -1, bool deeper = false,
        int row = -1, int cell = -1, int run = -1, TextRun? held = null, object? owner = null, bool caption = false)
    {
        if (name is null) return;

        var site = new AnchorSite(kind, index, item, child, deeper, row, cell, run, caption);
        RefuseReserved(name, site.ToString());
        _byName ??= new Dictionary<string, int>(StringComparer.Ordinal);
        if (!_byName.TryAdd(name, _anchors.Count))
        {
            var first = _anchors[_byName[name]].Site;
            if (first.Run < 0 && site.Run < 0)
                throw new InvalidOperationException(
                    $"The anchor \"{name}\" is held by two elements: {first} and {site}. " +
                    "An anchor names one destination, so give one of them another name. Nothing has been laid out, " +
                    "so the document can be saved once the elements are replaced.");
            throw new InvalidOperationException(
                $"The anchor \"{name}\" is held twice: {first} and {site}. " +
                "An anchor names one destination, so give one of them another name. Nothing has been laid out, " +
                "so the document can be saved once the elements or runs are replaced.");
        }

        _anchors.Add((name, site, held, owner));
    }

    /// <summary>
    /// Notes that the drawing pass registered a destination for <paramref name="name"/>. Returns
    /// false when it already had, so a name is never registered twice.
    /// </summary>
    internal bool TryRegister(string name) => (_registered ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);

    /// <summary>
    /// Whether a reported anchor is one the plan registered. This is the one registration point of
    /// a run's anchor: a run's report counts only when the plan holds that run, in the element it
    /// found the run in, under that name. Every other report of the name is a copy: a run another
    /// element holds, or the run of an element a renderer of the caller's draws, whose names no
    /// link was checked against. An element's report is unchanged unless the name is a run's, or the
    /// report is of a table or list piece started past its first row or item (#825) whose renderer
    /// the caller built and the plan did not walk, which is dropped, whatever other renderer of the
    /// same element the plan walked. An element anchor reported twice keeps its first placement as
    /// it always did.
    /// </summary>
    internal bool Holds(in Placement placement)
    {
        if (placement.Anchor is not { } name) return true;
        if (placement.WalkedOrigin is { } origin && (_walked is null || !_walked.Contains(origin))) return false;
        var held = _byName is not null && _byName.TryGetValue(name, out var at) ? _anchors[at] : default;
        if (placement.Key is TextRun run)
            return held.Name is not null && ReferenceEquals(held.Run, run) && ReferenceEquals(held.Owner, placement.Owner);
        return held.Run is null;
    }

    /// <summary>
    /// Whether the plan holds <paramref name="run"/> under <paramref name="name"/> in the element
    /// <paramref name="owner"/>: the one test <see cref="Holds"/> applies to a run's report, for a
    /// reader that decides before a report is made.
    /// </summary>
    internal bool HoldsRun(TextRun run, string name, object owner) =>
        _byName is not null && _byName.TryGetValue(name, out var at)
        && ReferenceEquals(_anchors[at].Run, run) && ReferenceEquals(_anchors[at].Owner, owner);

    /// <summary>
    /// Throws for the first anchor, in the order the elements were added, that the drawing pass
    /// never registered: its element was not drawn, or its piece that holds the first line was not
    /// reported.
    /// </summary>
    internal void RefuseUnplaced()
    {
        foreach (var (name, site, _, _) in _anchors)
        {
            if (_registered is not null && _registered.Contains(name)) continue;
            if (site.Run >= 0)
                throw new InvalidOperationException(
                    $"The anchor \"{name}\" on {site} was never placed, because the layout does not draw the line " +
                    "that run is on (a list item below the second level is neither laid out nor drawn, a line before " +
                    "the start line of a paragraph renderer, before the start row of a table renderer or before " +
                    "the start item of a list renderer is never drawn, and a cell that a row span pushes past " +
                    "the last column is not drawn). " +
                    "The layout has already run, so this document cannot be saved again; create a new Document " +
                    "and anchor a run that is drawn.");
            throw new InvalidOperationException(
                $"The anchor \"{name}\" on {site} was never placed, because no drawn part of that element holds its destination " +
                "(for example, an item of a list below the second level is neither laid out nor drawn, a list " +
                "renderer that starts past its last item draws nothing, and a paragraph renderer that starts " +
                "after the first line does not draw the line its anchor is on). " +
                "The layout has already run, so this document cannot be saved again; create a new Document " +
                "and anchor an element that is drawn.");
        }
    }

    /// <summary>The kind and zero-based position of an element in the order added, for a message.</summary>
    private readonly record struct AnchorSite(
        LayoutElementKind Kind, int Index, int Item, int Child, bool Deeper, int Row = -1, int Cell = -1, int Run = -1,
        bool Caption = false)
    {
        public override string ToString()
        {
            var text = $"{Kind} {Index.ToString(CultureInfo.InvariantCulture)}";
            if (Item >= 0)
            {
                text += $" (item {Item.ToString(CultureInfo.InvariantCulture)}";
                if (Child >= 0) text += $", child {Child.ToString(CultureInfo.InvariantCulture)}";
                if (Deeper) text += ", below the second level";
                text += ")";
            }

            if (Row >= 0)
                text += $" (row {Row.ToString(CultureInfo.InvariantCulture)}, cell {Cell.ToString(CultureInfo.InvariantCulture)})";
            if (Caption) text += " (caption)";
            if (Run >= 0)
                text += $" (run {Run.ToString(CultureInfo.InvariantCulture)})";
            return text;
        }
    }
}
