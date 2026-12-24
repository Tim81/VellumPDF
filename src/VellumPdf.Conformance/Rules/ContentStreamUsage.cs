// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using VellumPdf.Conformance.Rules.Graphics;
using VellumPdf.Core;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Rules;

/// <summary>
/// The kind of non-page content stream returned by
/// <see cref="ContentStreamUsage.GetReachableContentStreams"/>.
/// Used by future rules to scope resource lookups to the correct dictionary.
/// </summary>
internal enum ContentStreamKind
{
    /// <summary>
    /// A Form XObject stream reachable from the page via a drawn <c>Do</c> invocation (direct or
    /// through intermediate Form XObjects). Only streams actually invoked during rendering are
    /// included; Form XObjects present in <c>/Resources /XObject</c> but never drawn are excluded
    /// because veraPDF does not validate their content (empirically confirmed, 2026-06-23).
    /// </summary>
    FormXObject,

    /// <summary>
    /// A glyph procedure stream from a Type 3 font's <c>/CharProcs</c> dictionary. All CharProcs in
    /// every Type 3 font that is <em>selected</em> by a <c>Tf</c> operator on the page are included,
    /// regardless of whether each individual glyph was actually shown. Type 3 fonts present in
    /// <c>/Resources /Font</c> but never selected by a <c>Tf</c> operator are excluded — veraPDF
    /// validates all CharProcs of selected Type 3 fonts, but not unselected ones
    /// (empirically confirmed, 2026-06-23).
    /// </summary>
    Type3CharProc,

    /// <summary>
    /// An annotation appearance stream — the <c>/N</c> entry of an annotation's <c>/AP</c>
    /// dictionary (either directly as a stream, or every state stream inside a sub-dictionary).
    /// All appearance streams for every annotation on the page are included regardless of annotation
    /// visibility flags — veraPDF validates appearance content even for hidden annotations
    /// (empirically confirmed, 2026-06-23).
    /// </summary>
    AnnotationAppearance,
}

/// <summary>
/// One non-page content stream reachable from a page, as returned by
/// <see cref="ContentStreamUsage.GetReachableContentStreams"/>.
/// </summary>
/// <param name="Bytes">
/// The fully-decoded content-stream bytes. Never null or empty — streams that could not be decoded
/// are silently dropped by the collector.
/// </param>
/// <param name="Resources">
/// The effective <c>/Resources</c> dictionary for this content stream, resolved per the rules in
/// ISO 32000-1:
/// <list type="bullet">
///   <item><description>Form XObject: the XObject's own <c>/Resources</c> (or <see langword="null"/>
///   when the XObject omits it — in which case the caller's resources apply, but the collector does
///   not inherit them; individual rules must decide how to fall back).</description></item>
///   <item><description>Type 3 CharProc: the parent Type 3 font's <c>/Resources</c> entry (or
///   <see langword="null"/> when absent).</description></item>
///   <item><description>Annotation appearance: the appearance Form XObject's own <c>/Resources</c>
///   (or <see langword="null"/> — annotations do not inherit from the page per ISO 32000-1
///   §12.5.5).</description></item>
/// </list>
/// </param>
/// <param name="Kind">The origin of this content stream (for resource-scoping by future rules).</param>
internal sealed record ReachableContentStream(byte[] Bytes, PdfDictionary? Resources, ContentStreamKind Kind);

/// <summary>
/// Records one text-show event in a page content stream: the font resource name selected by the
/// most recent <c>Tf</c> operator, the text rendering mode (<c>Tr</c>, default 0), and the raw
/// string bytes that were shown. <c>FontResourceName</c> may be <see langword="null"/> when no
/// preceding <c>Tf</c> was seen; <c>RenderingMode</c> is –1 when the rendering mode could not be
/// determined (parse gap — consumers should treat this as "unknown" / not a confirmed visible draw).
/// </summary>
internal sealed record TextShow(string? FontResourceName, int RenderingMode, byte[] Bytes);

/// <summary>
/// One marked-content sequence (BMC/BDC … EMC) captured from a page content stream.
/// Properties come from the inline property dict of a BDC operator; they are null for
/// BMC sequences and for BDC sequences that reference a named Properties resource rather than
/// carrying an inline dict.
/// </summary>
internal sealed class MarkedContentSequence
{
    internal MarkedContentSequence(
        string tag,
        int? mcid,
        string? lang,
        string? actualText,
        string? alt,
        string? expansion,
        string? inheritedLang,
        bool hasArtifactAncestor,
        int? ancestorMcid)
    {
        Tag = tag;
        Mcid = mcid;
        Lang = lang;
        ActualText = actualText;
        Alt = alt;
        Expansion = expansion;
        InheritedLang = inheritedLang;
        IsArtifact = string.Equals(tag, "Artifact", StringComparison.Ordinal);
        HasArtifactAncestor = hasArtifactAncestor;
        AncestorMcid = ancestorMcid;
    }

    /// <summary>The tag name from the BMC/BDC operator (e.g. "Artifact", "P", "Span").</summary>
    public string Tag { get; }

    /// <summary>The /MCID integer from the BDC inline property dict, or null.</summary>
    public int? Mcid { get; }

    /// <summary>The /Lang string from the BDC inline property dict, or null.</summary>
    public string? Lang { get; }

    /// <summary>The /ActualText string from the BDC inline property dict, or null.</summary>
    public string? ActualText { get; }

    /// <summary>The /Alt string from the BDC inline property dict, or null.</summary>
    public string? Alt { get; }

    /// <summary>The /E (expansion) string from the BDC inline property dict, or null.</summary>
    public string? Expansion { get; }

    /// <summary>
    /// The /Lang inherited from the nearest enclosing BDC ancestor that carries /Lang,
    /// or null if no ancestor has /Lang. Does not include <see cref="Lang"/> itself.
    /// </summary>
    public string? InheritedLang { get; }

    /// <summary>True when <see cref="Tag"/> is "Artifact".</summary>
    public bool IsArtifact { get; }

    /// <summary>
    /// True when any enclosing ancestor BDC/BMC in the marked-content stack at the time this
    /// sequence was opened carries the tag "Artifact". Used by §7.1-2 to detect tagged content
    /// nested inside an artifact.
    /// </summary>
    public bool HasArtifactAncestor { get; }

    /// <summary>
    /// The /MCID from the nearest enclosing ancestor BDC that carries an MCID, or null when no
    /// ancestor carries an MCID. Used by §7.1-1 to determine whether an Artifact BDC is nested
    /// inside a struct-linked (tagged) ancestor sequence (i.e., <c>isTaggedContent</c> for the
    /// Artifact in veraPDF's model), and by §7.2-30 to 32 to find the element of a sequence with no
    /// MCID of its own.
    /// </summary>
    public int? AncestorMcid { get; }
}

/// <summary>
/// The marked-content context at the time of one text-show operator. Used by
/// §7.2-34 (SETextItem natural-language determination) to check whether a text show
/// has a determinable language.
/// </summary>
internal sealed record TextShowMcContext(
    int ShowIndex,   // zero-based index into ContentUsage.TextShows
    int? Mcid,       // MCID of the nearest BDC round the show that has one, or null
    string? DirectLang,    // /Lang from the innermost BDC's own property dict, or null
    string? InheritedLang); // /Lang inherited from any ancestor BDC, or null

/// <summary>
/// One "simple content item" as defined by ISO 14289-1 §7.1-3: an operator that creates a
/// content item (Tj/TJ/'/", S/s/f/F/f*/B/B*/b/b*, EI, image-Do, sh). Used by
/// <c>UaSimpleContentItemRule</c> to check that every real-content operator is either tagged
/// (its nearest enclosing BDC with an MCID resolves in the ParentTree) or inside an Artifact.
/// </summary>
/// <param name="EffectiveMcid">
/// The MCID of the nearest enclosing BDC that carries any MCID (direct <c>Mcid</c> or inherited
/// <c>AncestorMcid</c> from the MC-stack top), or <see langword="null"/> when the content item
/// is outside any MCID-carrying BDC. <see langword="null"/> + no Artifact = untagged real content.
/// </param>
/// <param name="IsInsideArtifact">
/// <see langword="true"/> when the content item's current MC-stack context is an Artifact sequence
/// or has any Artifact ancestor. Corresponds to veraPDF's <c>parentsTags.contains('Artifact')</c>.
/// </param>
internal sealed record SimpleContentItem(int? EffectiveMcid, bool IsInsideArtifact);

/// <summary>
/// The result of scanning a page's content streams for graphics-state usage. All properties
/// mirror the seven operands tracked before Batch A5a, extended with <see cref="TextShows"/>,
/// <see cref="MarkedContentSequences"/>, <see cref="TextShowContexts"/>, and
/// <see cref="SimpleContentItems"/>.
/// </summary>
internal sealed class ContentUsage
{
    internal ContentUsage(
        HashSet<string> appliedExtGStates,
        bool usesDeviceColour,
        bool usesDeviceRgb,
        bool usesDeviceCmyk,
        bool usesDeviceGray,
        HashSet<string> drawnXObjects,
        HashSet<string> renderingIntents,
        HashSet<string> selectedColorSpaces,
        HashSet<string> usedFonts,
        HashSet<string> paintedShadings,
        List<TextShow> textShows,
        List<MarkedContentSequence> markedContentSequences,
        List<TextShowMcContext> textShowContexts,
        List<SimpleContentItem> simpleContentItems,
        HashSet<string> usedPatterns,
        HashSet<string> usedPropertiesNames)
    {
        AppliedExtGStates = appliedExtGStates;
        UsesDeviceColour = usesDeviceColour;
        UsesDeviceRgb = usesDeviceRgb;
        UsesDeviceCmyk = usesDeviceCmyk;
        UsesDeviceGray = usesDeviceGray;
        DrawnXObjects = drawnXObjects;
        RenderingIntents = renderingIntents;
        SelectedColorSpaces = selectedColorSpaces;
        UsedFonts = usedFonts;
        PaintedShadings = paintedShadings;
        TextShows = textShows;
        MarkedContentSequences = markedContentSequences;
        TextShowContexts = textShowContexts;
        SimpleContentItems = simpleContentItems;
        UsedPatterns = usedPatterns;
        UsedPropertiesNames = usedPropertiesNames;
    }

    /// <summary>
    /// True when part of the content may not have been read: the scan stopped before the end, a
    /// stream was left out, a dictionary did not close, or there is an inline image.
    /// </summary>
    public bool Truncated { get; set; }

    /// <summary>The ExtGState resource names actually applied by a <c>gs</c> operator.</summary>
    public HashSet<string> AppliedExtGStates { get; }

    /// <summary>True when the page paints with device-dependent colour.</summary>
    public bool UsesDeviceColour { get; }

    /// <summary>True when the page uses DeviceRGB colour (<c>rg</c>/<c>RG</c> operators).</summary>
    public bool UsesDeviceRgb { get; }

    /// <summary>True when the page uses DeviceCMYK colour (<c>k</c>/<c>K</c> operators).</summary>
    public bool UsesDeviceCmyk { get; }

    /// <summary>True when the page uses DeviceGray colour (<c>g</c>/<c>G</c> operators).</summary>
    public bool UsesDeviceGray { get; }

    /// <summary>The XObject resource names actually painted by a <c>Do</c> operator.</summary>
    public HashSet<string> DrawnXObjects { get; }

    /// <summary>Rendering intents set by the <c>ri</c> operator.</summary>
    public HashSet<string> RenderingIntents { get; }

    /// <summary>Colour space names set by <c>cs</c>/<c>CS</c> operators.</summary>
    public HashSet<string> SelectedColorSpaces { get; }

    /// <summary>Font resource names selected by <c>Tf</c> operators (usage-scoped).</summary>
    public HashSet<string> UsedFonts { get; }

    /// <summary>Shading resource names painted by <c>sh</c> operators.</summary>
    public HashSet<string> PaintedShadings { get; }

    /// <summary>
    /// Pattern resource names used by <c>scn</c>/<c>SCN</c> operators when the active fill or
    /// stroke colour space (set by the preceding <c>cs</c>/<c>CS</c>) is literally <c>Pattern</c>.
    /// Only the direct Pattern colour space triggers capture; named colour-space resources that
    /// happen to be Pattern arrays are not tracked (FP-safe under-detection).
    /// </summary>
    public HashSet<string> UsedPatterns { get; }

    /// <summary>
    /// Properties resource names referenced by <c>BDC</c> or <c>DP</c> operators using the
    /// named-resource form (<c>/Tag /ResourceName BDC</c>). The inline-dict form does not
    /// contribute to this set (no resource lookup required).
    /// </summary>
    public HashSet<string> UsedPropertiesNames { get; }

    /// <summary>
    /// One entry per text-show operator (<c>Tj</c>, <c>TJ</c>, <c>'</c>, <c>"</c>) in document order.
    /// Each entry records the current font resource name, the current text rendering mode (–1 = unknown),
    /// and the raw bytes of the string shown. For <c>TJ</c>, one <see cref="TextShow"/> is emitted per
    /// string element in the array; number elements (spacing adjustments) are skipped.
    /// </summary>
    public IReadOnlyList<TextShow> TextShows { get; }

    /// <summary>
    /// Every marked-content sequence (BMC/BDC … EMC) encountered in the page content stream,
    /// in the order they were opened. Includes only sequences from the page content streams
    /// (not Form XObjects, Type 3 CharProcs, or annotation appearance streams).
    /// For BDC sequences with an inline property dict the <see cref="MarkedContentSequence"/>
    /// carries its MCID, Lang, ActualText, Alt, and E properties; for BMC sequences and BDC
    /// sequences referencing a named Properties resource these properties are null.
    /// </summary>
    public IReadOnlyList<MarkedContentSequence> MarkedContentSequences { get; }

    /// <summary>
    /// One entry per text-show operator, recording the marked-content context (MCID, direct
    /// /Lang, inherited /Lang) in effect at the moment of each show. The <see cref="TextShowMcContext.ShowIndex"/>
    /// matches the corresponding index in <see cref="TextShows"/>.
    /// </summary>
    public IReadOnlyList<TextShowMcContext> TextShowContexts { get; }

    /// <summary>
    /// One entry per "simple content item" operator in document order: Tj/TJ/'/",
    /// S/s/f/F/f*/B/B*/b/b* (painting path ops), sh (shading), EI (inline-image terminator),
    /// and Do when the named XObject has <c>/Subtype /Image</c>. Used by
    /// §7.1-3 (SESimpleContentItem) to verify that every real-content operator is either tagged
    /// or inside an Artifact. Path-construction-only ops (m/l/c/re), clip-only ops (W n/W* n),
    /// color/state ops, and Do on Form XObjects are NOT content items and are never emitted.
    /// Scope: page content streams only (Form XObjects, Type 3 CharProcs, annotation appearances
    /// not walked — under-detection, FP-safe).
    /// </summary>
    public IReadOnlyList<SimpleContentItem> SimpleContentItems { get; }
}

/// <summary>
/// What <see cref="ContentStreamUsage.TellsHowAppearancesArePainted"/> has read, over the pages of
/// one file.
/// </summary>
internal sealed class AskedAppearances
{
    /// <summary>The annotations, the <c>/N</c> dictionaries and the streams already read.</summary>
    public HashSet<object> Seen { get; } = [];

    /// <summary>
    /// The sets of names applied with <c>gs</c> by each stream without <c>/Resources</c>, under its
    /// object and generation number, and by all such streams of an <c>/N</c> dictionary, under that
    /// dictionary.
    /// </summary>
    public Dictionary<object, IReadOnlyCollection<HashSet<string>>> Applied { get; } = [];

    /// <summary>The names of each <c>/ExtGState</c> dictionary whose state has a soft mask.</summary>
    public Dictionary<PdfDictionary, HashSet<string>> Masked { get; } = [];

    /// <summary>
    /// The sets of names, and the collections of several sets, that have no name of
    /// <see cref="Masked"/>, for each <c>/ExtGState</c> dictionary.
    /// </summary>
    public Dictionary<PdfDictionary, HashSet<object>> Clean { get; } = [];
}

/// <summary>
/// A minimal content-stream operator scan. It reports which graphics-state (<c>/ExtGState</c>)
/// resources a page actually applies (via the <c>gs</c> operator), which XObjects it actually paints
/// (via the <c>Do</c> operator), which font resource names the page selects (via the <c>Tf</c>
/// operator), whether the page paints with device-dependent colour, and the marked-content
/// sequences (BMC/BDC … EMC) with their inline property-dict attributes.
/// </summary>
/// <remarks>
/// Best-effort and defensive: the page content is decoded and tokenised with the reader's lexer;
/// inline-image sample data (<c>ID … EI</c>) is skipped; a hex string with a wrong digit is read
/// from its valid digits; a font that <c>gs</c> sets is not followed, and the font is then unknown;
/// on other malformed or undecodable content the scan stops and returns what it gathered. It is not
/// a full content-stream interpreter — it tracks only the operands needed for the questions above.
/// </remarks>
internal static class ContentStreamUsage
{
    private static readonly PdfName _contents = new("Contents");
    private static readonly PdfName _resources = new("Resources");
    private static readonly PdfName _properties = new("Properties");
    private static readonly PdfName _mcidKey = new("MCID");
    private static readonly PdfName _xObject = new("XObject");
    private static readonly PdfName _extGState = new("ExtGState");
    private static readonly PdfName _pattern = new("Pattern");
    private static readonly PdfName _softMask = new("SMask");
    private static readonly PdfName _subtype = new("Subtype");
    private static readonly PdfName _imageSubtype = new("Image");

    /// <summary>Scans <paramref name="page"/>'s content streams for graphics-state, colour,
    /// XObject-drawing, rendering-intent, selected-colour-space, selected-font, shading usage,
    /// per-show text rendering mode, and marked-content sequences with their inline properties.</summary>
    public static ContentUsage Analyze(PreflightContext context, PdfDictionary page)
    {
        // The named-Properties MCID map resolves /Resources /Properties /Name → /MCID for the
        // named-reference BDC form (ISO 32000-1 §8.7.3.3). The XObject map says which resource names
        // are images, since only an image Do creates a content item (§7.1-3).
        var usage = Scan(
            GetContentBytes(context, page, out var leftOut),
            BuildNamedPropertiesMcids(context, page),
            BuildXObjectImageSet(context, page),
            SetsFont(context, OrNull(() => context.ResolveInherited(page, _resources) as PdfDictionary)));
        usage.Truncated |= leftOut;
        return usage;
    }

    /// <summary>
    /// The font resources and the usage of each normal appearance stream of the page's annotations.
    /// A stream with no <c>/Font</c> resources, and a damaged one, is left out. Hidden annotations are included: ISO
    /// 14289-1 7.21.4.1 counts a font as used when a content stream references one of its glyphs.
    /// </summary>
    /// <param name="context">The file under validation.</param>
    /// <param name="page">The page whose annotations are read.</param>
    /// <param name="seen">
    /// The references already read, each with its generation, and the <c>/N</c> dictionaries.
    /// </param>
    public static IEnumerable<(PdfDictionary Fonts, ContentUsage Usage)> AnalyzeAppearances(
        PreflightContext context, PdfDictionary page, HashSet<object> seen)
    {
        if (OrNull(() => context.Resolve(page.Get(_annots)) as PdfArray) is not { } annots)
            yield break;

        for (var i = 0; i < annots.Count; i++)
        {
            foreach (var state in OrNull(() => AppearanceStates(context, annots[i], seen)) ?? [])
            {
                if (OrNull(() => ReadAppearance(context, state, seen)) is { } read)
                    yield return (read.Fonts, Scan(read.Bytes, [], [], SetsFont(context, read.Resources)));
            }
        }
    }

    // The /N streams of one annotation: /N itself, or one stream per appearance state.
    private static List<PdfObject>? AppearanceStates(
        PreflightContext context, PdfObject entry, HashSet<object> seen)
    {
        if (!IsNew(seen, entry)
            || context.Resolve(entry) is not PdfDictionary annot
            || context.Resolve(annot.Get(_ap)) is not PdfDictionary ap
            || ap.Get(_n) is not { } normal)
            return null;

        if (context.ResolveStream(normal) is not null)
            return [normal];

        return context.Resolve(normal) is PdfDictionary byState && seen.Add(byState)
            ? [.. byState.Entries.Select(e => e.Value)]
            : null;
    }

    private static (PdfDictionary Resources, PdfDictionary Fonts, byte[] Bytes)? ReadAppearance(
        PreflightContext context, PdfObject state, HashSet<object> seen)
    {
        if (!IsNew(seen, state)
            || context.ResolveStream(state) is not { } stream
            || context.Resolve(stream.Dictionary.Get(_resources)) is not PdfDictionary resources
            || context.Resolve(resources.Get(_font)) is not PdfDictionary fonts
            || context.DecodeStream(stream) is not { Length: > 0 } bytes)
            return null;

        return (resources, fonts, bytes);
    }

    // Whether a gs name is a graphics state of the resources that sets a font (/Font [font size]).
    private static Func<string, bool> SetsFont(PreflightContext context, PdfDictionary? resources)
        => name => name.Length > 0 && OrNull(() =>
            context.Resolve(resources?.Get(_extGState)) is PdfDictionary states
            && context.Resolve(states.Get(new PdfName(name))) is PdfDictionary state
            && context.Resolve(state.Get(_font)) is PdfArray { Count: > 0 } font
            && context.Resolve(font[0]) is PdfDictionary);

    // True for a direct object, and for a reference that was not seen before.
    private static bool IsNew(HashSet<object> seen, PdfObject entry)
        => entry is not PdfIndirectReference r || seen.Add((r.ObjectNumber, r.Generation));

    /// <summary>
    /// What <paramref name="read"/> returns, or null where a damaged object stops it.
    /// </summary>
    public static T? OrNull<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is not (OutOfMemoryException or UnsupportedPdfFeatureException or PdfPasswordException))
        {
            return default;
        }
    }

    /// <summary>
    /// The font resource names that one content stream shows at least one glyph with, in any rendering
    /// mode.
    /// </summary>
    public static HashSet<string> ShownWithGlyph(ContentUsage usage)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var show in usage.TextShows)
        {
            if (show is { FontResourceName: { Length: > 0 } name } && show.Bytes.Length > 0)
                names.Add(name);
        }

        return names;
    }

    /// <summary>
    /// The font resource names that one content stream shows in a rendering mode other than 3.
    /// </summary>
    /// <param name="usage">The usage of the stream.</param>
    /// <param name="needsGlyph">Whether a show of an empty string is left out.</param>
    public static HashSet<string> ShownVisibly(ContentUsage usage, bool needsGlyph)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var show in usage.TextShows)
        {
            // A mode of -1 is unknown, and does not count.
            if (show is { FontResourceName: { Length: > 0 } name, RenderingMode: >= 0 and not 3 }
                && (!needsGlyph || show.Bytes.Length > 0))
                names.Add(name);
        }

        return names;
    }

    /// <summary>
    /// Whether a page's content can be read in full: how every glyph of its fonts is painted. False
    /// where a part of it cannot be read, or where it can show text that the scan does not read.
    /// </summary>
    public static bool TellsHowTextIsPainted(PreflightContext context, PdfDictionary page, ContentUsage usage)
        => OrNull(() => ReadsInFull(context, context.ResolveInherited(page, _resources) as PdfDictionary, usage));

    /// <summary>
    /// <see cref="TellsHowTextIsPainted"/> for the appearances of the page's annotations. False also
    /// where an annotation has a rollover or down appearance, which is not read. A stream without
    /// <c>/Resources</c> is passed over where it shows no text, draws nothing with <c>Do</c> and
    /// applies no soft mask of the page's resources with <c>gs</c>.
    /// </summary>
    /// <param name="context">The file under validation.</param>
    /// <param name="page">The page whose annotations are read.</param>
    /// <param name="asked">What is already read, over the pages of the file.</param>
    public static bool TellsHowAppearancesArePainted(
        PreflightContext context, PdfDictionary page, AskedAppearances asked)
        => OrNull(() =>
        {
            if (context.Resolve(page.Get(_annots)) is not PdfArray annots)
                return true;

            // The names with a soft mask are read once for each /ExtGState dictionary of a page.
            var resources = context.ResolveInherited(page, _resources) as PdfDictionary;
            var graphicsStates = context.Resolve(resources?.Get(_extGState)) as PdfDictionary;
            var masked = graphicsStates is null ? null : SoftMaskNames(context, graphicsStates, asked);

            var seen = asked.Seen;
            var again = new List<(int, int)>(); // annotations another page has to look at
            for (var i = 0; i < annots.Count; i++)
            {
                if (!IsNew(seen, annots[i])
                    || context.Resolve(annots[i]) is not PdfDictionary annot
                    || annot.Get(_ap) is not { } entry)
                    continue;

                if (context.Resolve(entry) is not PdfDictionary ap
                    || ap.Get(_rollover) is not null
                    || ap.Get(_down) is not null
                    || ap.Get(_n) is not { } normal)
                    return false;

                // What the streams of /N take from the page is kept under the /N object.
                List<PdfObject> states;
                object? target;
                if (context.ResolveStream(normal) is not null)
                {
                    states = [normal];
                    target = normal is PdfIndirectReference single
                        ? (single.ObjectNumber, single.Generation)
                        : null;
                }
                else if (context.Resolve(normal) is PdfDictionary byState)
                {
                    target = byState;
                    states = asked.Applied.ContainsKey(byState) || !seen.Add(byState)
                        ? []
                        : [.. byState.Entries.Select(e => e.Value)];
                }
                else
                {
                    return false;
                }

                HashSet<HashSet<string>>? gathered = null;
                if (target is not null && asked.Applied.TryGetValue(target, out var applied))
                    states = [];
                else
                    applied = null;

                foreach (var state in states)
                {
                    if (state is PdfIndirectReference known
                        && asked.Applied.TryGetValue((known.ObjectNumber, known.Generation), out var names))
                    {
                        Add(ref gathered, names);
                        continue;
                    }

                    if (!IsNew(seen, state))
                        continue;
                    if (context.ResolveStream(state) is not { } stream
                        || context.DecodeStream(stream) is not { } bytes)
                        return false;

                    var usage = Scan(bytes, [], []);
                    if (stream.Dictionary.Get(_resources) is not { } given)
                    {
                        if (usage.Truncated || usage.TextShows.Count > 0 || usage.DrawnXObjects.Count > 0)
                            return false;

                        if (usage.AppliedExtGStates.Count == 0)
                            continue;

                        HashSet<string>[] taken = [usage.AppliedExtGStates];
                        if (state is PdfIndirectReference own)
                            asked.Applied[(own.ObjectNumber, own.Generation)] = taken;
                        Add(ref gathered, taken);
                    }
                    else if (context.Resolve(given) is not PdfDictionary streamResources
                        || !ReadsInFull(context, streamResources, usage))
                    {
                        return false;
                    }
                }

                applied ??= gathered;
                if (applied is null)
                    continue;

                if (target is not null)
                    asked.Applied[target] = applied;
                if (masked is { Count: > 0 } && TakesSoftMask(graphicsStates!, masked, applied, asked))
                    return false;

                // Another page can give the same names another meaning, so it looks at this again.
                if (annots[i] is PdfIndirectReference reference)
                    again.Add((reference.ObjectNumber, reference.Generation));
            }

            // Only now: a reference that /Annots repeats is read once for a page.
            foreach (var key in again)
                seen.Remove(key);

            return true;
        });

    // Whether one content stream, with its resources, shows text only in ways the scan reads.
    private static bool ReadsInFull(PreflightContext context, PdfDictionary? resources, ContentUsage usage)
    {
        if (usage.Truncated)
            return false;

        var xObjects = usage.DrawnXObjects.Count > 0
            ? context.Resolve(resources?.Get(_xObject)) as PdfDictionary
            : null;
        foreach (var name in usage.DrawnXObjects)
        {
            if (!IsImage(context, xObjects?.Get(new PdfName(name))))
                return false;
        }

        if (resources is null)
            return true;

        if (context.Resolve(resources.Get(_pattern)) is PdfDictionary patterns && patterns.Entries.Any())
            return false;

        foreach (var state in AppliedStates(context, resources, usage))
        {
            if (state.Get(_font) is not null)
                return false;
        }

        if (AppliesSoftMask(context, resources, usage))
            return false;

        var fonts = context.Resolve(resources.Get(_font)) as PdfDictionary;
        foreach (var name in usage.UsedFonts)
        {
            if (fonts is not null
                && context.Resolve(fonts.Get(new PdfName(name))) is PdfDictionary font
                && context.Resolve(font.Get(_subtype)) is PdfName { Value: "Type3" })
                return false;
        }

        return true;
    }

    // The graphics states of the resources that the content applies with gs.
    private static IEnumerable<PdfDictionary> AppliedStates(
        PreflightContext context, PdfDictionary? resources, ContentUsage usage)
    {
        if (context.Resolve(resources?.Get(_extGState)) is not PdfDictionary states)
            yield break;

        foreach (var name in usage.AppliedExtGStates)
        {
            if (context.Resolve(states.Get(new PdfName(name))) is PdfDictionary state)
                yield return state;
        }
    }

    private static bool AppliesSoftMask(PreflightContext context, PdfDictionary? resources, ContentUsage usage)
        => AppliedStates(context, resources, usage)
            .Any(state => context.Resolve(state.Get(_softMask)) is PdfDictionary);

    // Adds the sets one stream applies, each set once. No set is copied.
    private static void Add(ref HashSet<HashSet<string>>? gathered, IReadOnlyCollection<HashSet<string>> sets)
    {
        gathered ??= new HashSet<HashSet<string>>(ReferenceEqualityComparer.Instance);
        gathered.UnionWith(sets);
    }

    private static HashSet<string> SoftMaskNames(
        PreflightContext context, PdfDictionary states, AskedAppearances asked)
    {
        if (!asked.Masked.TryGetValue(states, out var masked))
        {
            asked.Masked[states] = masked =
            [
                .. states.Entries
                    .Where(e => context.Resolve(e.Value) is PdfDictionary state
                        && context.Resolve(state.Get(_softMask)) is PdfDictionary)
                    .Select(e => e.Key.Value),
            ];
        }

        return masked;
    }

    // Whether one of the sets has one of the masked names of an /ExtGState dictionary. What has
    // none is remembered for that dictionary, so that each set is asked once.
    private static bool TakesSoftMask(
        PdfDictionary states, HashSet<string> masked, IReadOnlyCollection<HashSet<string>> sets,
        AskedAppearances asked)
    {
        if (!asked.Clean.TryGetValue(states, out var clean))
            asked.Clean[states] = clean = new HashSet<object>(ReferenceEqualityComparer.Instance);

        // A collection of several sets is remembered too, so that its sets are not walked again.
        if (sets.Count > 1 && clean.Contains(sets))
            return false;

        foreach (var set in sets)
        {
            if (clean.Contains(set))
                continue;
            if (masked.Any(set.Contains))
                return true;
            clean.Add(set);
        }

        if (sets.Count > 1)
            clean.Add(sets);
        return false;
    }

    private static bool IsImage(PreflightContext context, PdfObject? entry)
        => context.Resolve(entry) is PdfDictionary xObject
            && context.Resolve(xObject.Get(_subtype)) is PdfName subtype
            && subtype.Value == _imageSubtype.Value;

    /// <summary>
    /// What tells one font from another: the object number where the resource entry is a reference,
    /// and the dictionary itself where the font is written directly.
    /// </summary>
    public static object FontKey(PdfObject entry, PdfDictionary font)
        => entry is PdfIndirectReference r ? r.ObjectNumber : font;

    private static ContentUsage Scan(
        byte[]? content, Dictionary<string, int> namedPropertiesMcids, HashSet<string> xObjectIsImage,
        Func<string, bool>? setsFont = null)
    {
        var applied = new HashSet<string>(StringComparer.Ordinal);
        var drawnXObjects = new HashSet<string>(StringComparer.Ordinal);
        var renderingIntents = new HashSet<string>(StringComparer.Ordinal);
        var selectedColorSpaces = new HashSet<string>(StringComparer.Ordinal);
        var usedFonts = new HashSet<string>(StringComparer.Ordinal);
        var paintedShadings = new HashSet<string>(StringComparer.Ordinal);
        var usedPatterns = new HashSet<string>(StringComparer.Ordinal);
        var usedPropertiesNames = new HashSet<string>(StringComparer.Ordinal);
        var usesDeviceColour = false;
        var usesDeviceRgb = false;
        var usesDeviceCmyk = false;
        var usesDeviceGray = false;
        var truncated = false;
        var textShows = new List<TextShow>();
        var markedContentSequences = new List<MarkedContentSequence>();
        var textShowContexts = new List<TextShowMcContext>();
        var simpleContentItems = new List<SimpleContentItem>();

        // Graphics-state stack for q/Q save-restore. Each entry is (fontResourceName, renderingMode,
        // fillCs, strokeCs, fontDoubtFrom). Default rendering mode = 0 (fill text), default font/CS = null.
        var gsStack = new Stack<(string? Font, int Mode, string? FillCs, string? StrokeCs, int Doubt, int Skips)>();
        // How many inline images had an EI passed over. A font saved before the last of them, and
        // one that a Q without a matching q would restore, is unknown.
        var skips = 0;
        // Past this position the current font is unknown.
        var fontDoubtFrom = int.MaxValue;
        var currentFont = (string?)null;
        var currentRenderingMode = 0;

        // Current fill and stroke colour space names (updated by cs/CS). Only the literal "Pattern"
        // name triggers pattern-resource capture on scn/SCN; named-resource CS references that
        // resolve to Pattern arrays are not tracked (FP-safe under-detection).
        var currentFillCs = (string?)null;
        var currentStrokeCs = (string?)null;

        // Marked-content stack: BMC/BDC pushes, EMC pops. Independent of q/Q (ISO 32000-1 §8.7.2).
        // Each entry is the sequence descriptor for the currently-open MC region.
        var mcStack = new Stack<MarkedContentSequence>();

        if (content is { Length: > 0 })
        {
            try
            {
                var lexer = new PdfLexer(content);
                string? FontHere() => lexer.Position > fontDoubtFrom ? null : currentFont;
                var lastIsNumber = false; // whether the last operand is a number (for Tr)
                // lastName tracks the most recent /Name token operand (for gs, Do, ri, cs/CS, Tf, sh).
                // lastInt tracks the most recent integer operand (for Tr).
                // lastStringBytes tracks the most recent string operand (for Tj, ', ").
                // None of these clear each other — they are independent tracking channels.
                // All three are cleared only when a keyword (operator) is encountered, because
                // an operator consumes all its pending operands.
                string? lastName = null;
                string? prevName = null; // second-to-last name (for /Tag /Resource BDC case)
                int? lastInt = null;
                byte[]? lastStringBytes = null;
                // Pending string operands for TJ: collected between [ and ]
                var tjStrings = new List<byte[]>();
                var arrayDepth = 0;
                // Inline dict collection for BDC property dicts.
                // When we see DictBegin the preceding lastName is the BDC tag; we collect
                // key-value pairs until DictEnd.
                string? pendingBdcTag = null;
                InlineDictProps? pendingProps = null;
                int dictDepth = 0;           // nesting depth inside a << ... >> we're collecting
                string? currentDictKey = null;
                InlineDictProps? buildingProps = null; // props being built for current dict

                while (!lexer.AtEnd)
                {
                    var token = lexer.NextToken();
                    if (token.Kind == TokenKind.EndOfInput)
                        break;

                    // ── Inline dict collection for BDC property dicts ──────────────────────────
                    // When we see a DictBegin after a Name token (which becomes the BDC tag),
                    // we enter dict-collection mode. DictEnd at depth 1 finishes collection.
                    if (token.Kind == TokenKind.DictBegin)
                    {
                        dictDepth++;
                        if (dictDepth == 1)
                        {
                            // Outer << starts a new inline dict — the preceding lastName is the BDC tag.
                            pendingBdcTag = lastName;
                            buildingProps = new InlineDictProps();
                            currentDictKey = null;
                        }
                        // Nested dicts inside the property dict: skip them (value is a dict,
                        // we don't need nested dict values for MCID/Lang/ActualText/Alt/E).
                        continue;
                    }

                    if (token.Kind == TokenKind.DictEnd)
                    {
                        if (dictDepth > 0)
                        {
                            dictDepth--;
                            if (dictDepth == 0)
                            {
                                // Finished collecting the outer dict.
                                pendingProps = buildingProps;
                                buildingProps = null;
                                currentDictKey = null;
                            }
                        }
                        continue;
                    }

                    // While inside a dict, collect key-value pairs for depth==1 entries only.
                    if (dictDepth > 0)
                    {
                        if (dictDepth == 1)
                        {
                            if (token.Kind == TokenKind.Name)
                            {
                                var n = DecodeName(token.Raw.Span);
                                if (currentDictKey is null)
                                    currentDictKey = n;
                                else
                                {
                                    // Previous key had a Name value — store it (e.g. /Type /Pagination)
                                    StoreInlineProp(buildingProps!, currentDictKey, null, null, n);
                                    currentDictKey = n;
                                }
                            }
                            else if (token.Kind == TokenKind.Integer && currentDictKey is not null)
                            {
                                var intVal = ParseInt(token.Raw.Span);
                                StoreInlineProp(buildingProps!, currentDictKey, intVal, null, null);
                                currentDictKey = null;
                            }
                            else if (token.Kind is TokenKind.LiteralString or TokenKind.HexString
                                     && currentDictKey is not null)
                            {
                                var strVal = DecodeStringToUtf16(token, out var wrongDigit);
                                truncated |= wrongDigit;
                                StoreInlineProp(buildingProps!, currentDictKey, null, strVal, null);
                                currentDictKey = null;
                            }
                            else if (token.Kind == TokenKind.Keyword && currentDictKey is not null)
                            {
                                // Booleans (true/false/null) as dict values — skip (no tracked attrs use them).
                                currentDictKey = null;
                            }
                            else if (token.Kind is TokenKind.Real && currentDictKey is not null)
                            {
                                currentDictKey = null;
                            }
                        }
                        // Inside dict at any depth — don't process as main-stream tokens.
                        continue;
                    }

                    if (token.Kind == TokenKind.Name)
                    {
                        // Name token — shift lastName to prevName, update lastName.
                        // Does NOT clear lastInt or lastStringBytes.
                        prevName = lastName;
                        lastName = DecodeName(token.Raw.Span);
                        lastIsNumber = false;
                        continue;
                    }

                    if (token.Kind == TokenKind.Integer)
                    {
                        // Integer token — update lastInt; does NOT clear lastName or lastStringBytes.
                        lastInt = ParseInt(token.Raw.Span);
                        lastIsNumber = true;
                        // (number elements inside a TJ array are spacing adjustments — not text)
                        continue;
                    }

                    if (token.Kind == TokenKind.Real)
                    {
                        // A real with a whole value is that value as the operand of Tr; any other
                        // real is no rendering mode. Does NOT clear lastName or lastStringBytes.
                        lastInt = ParseWholeReal(token.Raw.Span);
                        lastIsNumber = true;
                        continue;
                    }

                    if (token.Kind is TokenKind.LiteralString or TokenKind.HexString)
                    {
                        var bytes = DecodeStringBytes(token, out var wrongDigit);
                        truncated |= wrongDigit;
                        lastStringBytes = bytes;
                        lastIsNumber = false;
                        if (arrayDepth > 0)
                            tjStrings.Add(bytes);
                        continue;
                    }

                    if (token.Kind == TokenKind.ArrayBegin)
                    {
                        // An array inside the array keeps what is already collected.
                        if (arrayDepth++ == 0)
                            tjStrings.Clear();
                        lastIsNumber = false;
                        continue;
                    }

                    if (token.Kind == TokenKind.ArrayEnd)
                    {
                        if (arrayDepth > 0)
                            arrayDepth--;
                        lastIsNumber = false;
                        continue;
                    }

                    if (token.Kind == TokenKind.Keyword)
                    {
                        var op = Encoding.Latin1.GetString(token.Raw.Span);
                        switch (op)
                        {
                            case "gs":
                                if (lastName is not null)
                                {
                                    applied.Add(lastName);
                                    // The font the state sets is not followed: it is unknown.
                                    if (setsFont?.Invoke(lastName) == true)
                                        currentFont = null;
                                }

                                break;

                            case "rg" or "RG":
                                usesDeviceColour = true;
                                usesDeviceRgb = true;
                                break;

                            case "k" or "K":
                                usesDeviceColour = true;
                                usesDeviceCmyk = true;
                                break;

                            case "g" or "G":
                                usesDeviceColour = true;
                                usesDeviceGray = true;
                                break;

                            case "Do":
                                if (lastName is not null)
                                {
                                    drawnXObjects.Add(lastName);
                                    // Emit a content item only for image XObjects (not Form).
                                    if (xObjectIsImage.Contains(lastName))
                                        simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                break;

                            case "ri":
                                if (lastName is not null)
                                    renderingIntents.Add(lastName);
                                break;

                            case "cs":
                                if (lastName is not null)
                                {
                                    selectedColorSpaces.Add(lastName);
                                    currentFillCs = lastName;
                                }
                                break;

                            case "CS":
                                if (lastName is not null)
                                {
                                    selectedColorSpaces.Add(lastName);
                                    currentStrokeCs = lastName;
                                }
                                break;

                            case "scn":
                                // /name scn — when current fill CS is Pattern, lastName is a Pattern name.
                                if (lastName is not null && currentFillCs == "Pattern")
                                    usedPatterns.Add(lastName);
                                break;

                            case "SCN":
                                // /name SCN — when current stroke CS is Pattern, lastName is a Pattern name.
                                if (lastName is not null && currentStrokeCs == "Pattern")
                                    usedPatterns.Add(lastName);
                                break;

                            case "BT" or "ET":
                                arrayDepth = 0;
                                tjStrings.Clear();
                                break;

                            case "Tf":
                                // /FontName size Tf — lastName holds the font resource name.
                                arrayDepth = 0;
                                tjStrings.Clear();
                                fontDoubtFrom = int.MaxValue;
                                if (lastName is not null)
                                {
                                    usedFonts.Add(lastName);
                                    currentFont = lastName;
                                }
                                break;

                            case "sh":
                                if (lastName is not null)
                                {
                                    paintedShadings.Add(lastName);
                                    simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                break;

                            case "Tr":
                                // integer Tr — sets text rendering mode. lastInt is the operand. An
                                // operand that is no number leaves the mode as it was.
                                if (lastIsNumber)
                                    currentRenderingMode = lastInt ?? -1;
                                break;

                            case "q":
                                // Save graphics state.
                                gsStack.Push(
                                    (currentFont, currentRenderingMode, currentFillCs, currentStrokeCs, fontDoubtFrom, skips));
                                break;

                            case "Q":
                                // Restore graphics state.
                                if (gsStack.Count > 0)
                                {
                                    (currentFont, currentRenderingMode, currentFillCs, currentStrokeCs, fontDoubtFrom,
                                        var saved) = gsStack.Pop();
                                    if (saved != skips)
                                        currentFont = null;
                                }
                                else if (skips > 0)
                                {
                                    currentFont = null;
                                }

                                break;

                            case "Tj":
                                // string Tj
                                if (lastStringBytes is not null)
                                {
                                    var show = new TextShow(FontHere(), currentRenderingMode, lastStringBytes);
                                    textShowContexts.Add(BuildMcContext(textShows.Count, mcStack));
                                    textShows.Add(show);
                                    simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                break;

                            case "TJ":
                                // [ ... ] TJ — emit one TextShow per string element collected;
                                // emit one content item per string element (each is a separate text item).
                                // A string given to TJ without an array is shown too.
                                if (lastStringBytes is not null
                                    && (tjStrings.Count == 0 || !ReferenceEquals(tjStrings[^1], lastStringBytes)))
                                    tjStrings.Add(lastStringBytes);
                                foreach (var bytes in tjStrings)
                                {
                                    var show = new TextShow(FontHere(), currentRenderingMode, bytes);
                                    textShowContexts.Add(BuildMcContext(textShows.Count, mcStack));
                                    textShows.Add(show);
                                    simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                tjStrings.Clear();
                                arrayDepth = 0;
                                break;

                            case "'":
                                // string ' — move to next line then show string
                                if (lastStringBytes is not null)
                                {
                                    var show = new TextShow(FontHere(), currentRenderingMode, lastStringBytes);
                                    textShowContexts.Add(BuildMcContext(textShows.Count, mcStack));
                                    textShows.Add(show);
                                    simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                break;

                            case "\"":
                                // aw ac string " — word spacing, char spacing, then show string.
                                if (lastStringBytes is not null)
                                {
                                    var show = new TextShow(FontHere(), currentRenderingMode, lastStringBytes);
                                    textShowContexts.Add(BuildMcContext(textShows.Count, mcStack));
                                    textShows.Add(show);
                                    simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                }
                                break;

                            case "BMC":
                                // /tag BMC — tag is in lastName.
                                if (lastName is not null)
                                {
                                    var seq = new MarkedContentSequence(
                                        lastName, null, null, null, null, null,
                                        FindInheritedLang(mcStack),
                                        FindHasArtifactAncestor(mcStack),
                                        FindAncestorMcid(mcStack));
                                    mcStack.Push(seq);
                                    markedContentSequences.Add(seq);
                                }
                                break;

                            case "BDC":
                                // /tag name BDC (named resource) or /tag << ... >> BDC (inline dict).
                                // pendingBdcTag + pendingProps are set if we saw a << ... >> before this.
                                // Otherwise lastName holds the tag (second-to-last name before operator).
                                {
                                    string? bdcTag;
                                    InlineDictProps? props;
                                    if (pendingProps is not null && pendingBdcTag is not null)
                                    {
                                        // Inline dict case: tag is pendingBdcTag, dict is pendingProps.
                                        bdcTag = pendingBdcTag;
                                        props = pendingProps;
                                    }
                                    else
                                    {
                                        // Named resource case: /Tag /ResourceName BDC.
                                        // prevName holds the tag; lastName holds the resource name.
                                        // (For /Tag BDC with a single name, prevName is null and
                                        // lastName is the tag — use lastName as fallback.)
                                        bdcTag = prevName ?? lastName;
                                        // Resolve the named Properties resource to get its MCID
                                        // (ISO 32000-1 §8.7.3.3: /Resources /Properties /Name → dict).
                                        if (lastName is not null && prevName is not null
                                            && namedPropertiesMcids.TryGetValue(lastName, out var namedMcid))
                                        {
                                            props = new InlineDictProps { Mcid = namedMcid };
                                        }
                                        else
                                        {
                                            props = null;
                                        }

                                        // Capture the Properties resource name for inherited-resource tracking.
                                        // Only the named-resource form (prevName != null) references /Properties.
                                        if (lastName is not null && prevName is not null)
                                            usedPropertiesNames.Add(lastName);
                                    }

                                    if (bdcTag is not null)
                                    {
                                        var seq = new MarkedContentSequence(
                                            bdcTag,
                                            props?.Mcid,
                                            props?.Lang,
                                            props?.ActualText,
                                            props?.Alt,
                                            props?.E,
                                            FindInheritedLang(mcStack),
                                            FindHasArtifactAncestor(mcStack),
                                            FindAncestorMcid(mcStack));
                                        mcStack.Push(seq);
                                        markedContentSequences.Add(seq);
                                    }
                                    pendingBdcTag = null;
                                    pendingProps = null;
                                }
                                break;

                            case "DP":
                                // /tag name DP (named resource) or /tag << ... >> DP (inline dict).
                                // Like BDC but marks a point rather than a region (no EMC pair).
                                // Capture the Properties resource name only for the named-resource form.
                                if (pendingProps is null && lastName is not null && prevName is not null)
                                    usedPropertiesNames.Add(lastName);
                                pendingBdcTag = null;
                                pendingProps = null;
                                break;

                            case "EMC":
                                if (mcStack.Count > 0)
                                    mcStack.Pop();
                                break;

                            case "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*":
                                // Painting path operators — each creates a content item.
                                simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                break;

                            case "ID":
                                // Inline image: the ID … EI pair is one content item.
                                // EI is consumed by SkipInlineImageData and not seen as a separate token,
                                // so we emit here (semantically equivalent: one item per inline image).
                                simpleContentItems.Add(BuildSimpleContentItem(mcStack));
                                arrayDepth = 0;
                                tjStrings.Clear();
                                fontDoubtFrom = Math.Min(
                                    fontDoubtFrom, SkipInlineImageData(lexer, content, out var passedOver));
                                if (passedOver)
                                {
                                    skips++;
                                    currentFont = null;
                                }

                                // The end of inline image data is a guess.
                                truncated = true;
                                break;
                        }

                        // Keywords (operators) consume all pending operands; clear all tracking state.
                        lastName = null;
                        prevName = null;
                        lastInt = null;
                        lastStringBytes = null;
                        lastIsNumber = false;
                        // Note: arrayDepth is NOT reset here.
                    }
                }

                // The content ended inside a dictionary, so the operators after it were not read.
                if (dictDepth > 0)
                    truncated = true;
            }
            catch
            {
                // Malformed content — keep whatever was collected before the failure.
                truncated = true;
            }
        }

        return new ContentUsage(applied, usesDeviceColour, usesDeviceRgb, usesDeviceCmyk, usesDeviceGray,
            drawnXObjects, renderingIntents,
            selectedColorSpaces, usedFonts, paintedShadings, textShows,
            markedContentSequences, textShowContexts, simpleContentItems,
            usedPatterns, usedPropertiesNames)
        { Truncated = truncated };
    }

    // Build a TextShowMcContext from the current MC stack state.
    private static TextShowMcContext BuildMcContext(int showIndex, Stack<MarkedContentSequence> mcStack)
    {
        if (mcStack.Count == 0)
            return new TextShowMcContext(showIndex, null, null, null);
        var top = mcStack.Peek();
        // DirectLang = /Lang on the innermost BDC itself.
        // InheritedLang = /Lang from any ancestor (stored on each MarkedContentSequence at push time).
        // A sequence with no MCID of its own belongs to the element of the sequence round it.
        return new TextShowMcContext(showIndex, top.Mcid ?? top.AncestorMcid, top.Lang, top.InheritedLang);
    }

    // Builds a SimpleContentItem from the current MC stack for §7.1-3.
    // EffectiveMcid = top.Mcid (if set) else top.AncestorMcid (propagated from ancestors).
    // IsInsideArtifact = top is Artifact OR top has any Artifact ancestor.
    private static SimpleContentItem BuildSimpleContentItem(Stack<MarkedContentSequence> mcStack)
    {
        if (mcStack.Count == 0)
            return new SimpleContentItem(null, false);
        var top = mcStack.Peek();
        var effectiveMcid = top.Mcid ?? top.AncestorMcid;
        var isInsideArtifact = top.IsArtifact || top.HasArtifactAncestor;
        return new SimpleContentItem(effectiveMcid, isInsideArtifact);
    }

    // Returns the first /Lang found in the ancestor chain (not including the element itself).
    private static string? FindInheritedLang(Stack<MarkedContentSequence> mcStack)
    {
        foreach (var ancestor in mcStack)
        {
            if (ancestor.Lang is not null)
                return ancestor.Lang;
            if (ancestor.InheritedLang is not null)
                return ancestor.InheritedLang;
        }
        return null;
    }

    // Returns true when any ancestor BDC/BMC in the stack has tag "Artifact".
    // Used to populate MarkedContentSequence.HasArtifactAncestor for §7.1-2.
    private static bool FindHasArtifactAncestor(Stack<MarkedContentSequence> mcStack)
    {
        foreach (var ancestor in mcStack)
        {
            if (ancestor.IsArtifact)
                return true;
            // Short-circuit: if the ancestor itself already knows it has an Artifact ancestor
            // there's no need to look further up the chain.
            if (ancestor.HasArtifactAncestor)
                return true;
        }
        return false;
    }

    // Returns the MCID from the nearest ancestor BDC that carries an MCID, or null.
    // Used to populate MarkedContentSequence.AncestorMcid for §7.1-1.
    private static int? FindAncestorMcid(Stack<MarkedContentSequence> mcStack)
    {
        foreach (var ancestor in mcStack)
        {
            if (ancestor.Mcid is not null)
                return ancestor.Mcid;
            // If the ancestor itself has an ancestor MCID, propagate it upward.
            if (ancestor.AncestorMcid is not null)
                return ancestor.AncestorMcid;
        }
        return null;
    }

    // Stores one key-value entry from an inline property dict into the collector.
    private static void StoreInlineProp(InlineDictProps props, string key, int? intVal, string? strVal, string? nameVal)
    {
        switch (key)
        {
            case "MCID" when intVal is not null:
                props.Mcid = intVal;
                break;
            case "Lang" when strVal is not null:
                props.Lang = strVal;
                break;
            case "ActualText" when strVal is not null:
                props.ActualText = strVal;
                break;
            case "Alt" when strVal is not null:
                props.Alt = strVal;
                break;
            case "E" when strVal is not null:
                props.E = strVal;
                break;
        }
    }

    // Mutable bag for inline dict properties being collected.
    private sealed class InlineDictProps
    {
        public int? Mcid;
        public string? Lang;
        public string? ActualText;
        public string? Alt;
        public string? E;
    }

    // Builds a map of resource name → MCID for every entry in the page's
    // /Resources /Properties that resolves to a dict carrying /MCID (integer).
    // Empty when the page has no /Resources/Properties or no MCID entries.
    private static Dictionary<string, int> BuildNamedPropertiesMcids(
        PreflightContext context, PdfDictionary page)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        if (context.ResolveInherited(page, _resources) is not PdfDictionary resources)
            return map;
        if (context.Resolve(resources.Get(_properties)) is not PdfDictionary properties)
            return map;
        foreach (var entry in properties.Entries)
        {
            if (context.Resolve(entry.Value) is PdfDictionary propDict
                && context.Resolve(propDict.Get(_mcidKey)) is PdfInteger mcidInt)
            {
                map[entry.Key.Value] = (int)mcidInt.Value;
            }
        }
        return map;
    }

    // Builds the set of XObject resource names whose /Subtype is /Image.
    // Used by the Do-operator content-item check: only image-Do creates a content item (not form-Do).
    private static HashSet<string> BuildXObjectImageSet(PreflightContext context, PdfDictionary page)
        => ImageNames(context, context.ResolveInherited(page, _resources) as PdfDictionary);

    private static HashSet<string> ImageNames(PreflightContext context, PdfDictionary? resources)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (context.Resolve(resources?.Get(_xObject)) is not PdfDictionary xObjects)
            return set;
        foreach (var entry in xObjects.Entries)
        {
            if (IsImage(context, entry.Value))
                set.Add(entry.Key.Value);
        }
        return set;
    }

    // ── Non-page content stream collector ─────────────────────────────────────────────────────────

    private const int MaxFormXObjectDepth = 32; // defensive recursion cap for nested Do chains

    private static readonly PdfName _font = new("Font");
    private static readonly PdfName _charProcs = new("CharProcs");
    private static readonly PdfName _annots = new("Annots");
    private static readonly PdfName _ap = new("AP");
    private static readonly PdfName _n = new("N");
    private static readonly PdfName _rollover = new("R");
    private static readonly PdfName _down = new("D");
    private static readonly PdfName _form = new("Form");

    /// <summary>
    /// Returns every non-page content stream reachable from <paramref name="page"/>, decoded and
    /// tagged with its kind and effective resource dictionary. The collector is:
    /// <list type="bullet">
    ///   <item><description><strong>Form XObjects:</strong> only those actually drawn by a <c>Do</c>
    ///   operator in the page content stream or in a drawn ancestor Form XObject (depth-first
    ///   traversal). A Form XObject that is present in <c>/Resources /XObject</c> but never
    ///   invoked is excluded — veraPDF does not validate its content (empirically confirmed,
    ///   2026-06-23).</description></item>
    ///   <item><description><strong>Type 3 CharProcs:</strong> all <c>/CharProcs</c> entries of
    ///   every Type 3 font <em>selected</em> by a <c>Tf</c> operator on the page, regardless of
    ///   whether each individual glyph was shown. Type 3 fonts in <c>/Resources /Font</c> but never
    ///   selected via <c>Tf</c> are excluded — veraPDF validates all CharProcs of selected fonts, not
    ///   unselected ones (empirically confirmed, 2026-06-23).</description></item>
    ///   <item><description><strong>Annotation appearances:</strong> all <c>/AP /N</c> streams
    ///   (and all state streams within an <c>/AP /N</c> sub-dictionary) for every annotation on
    ///   the page, regardless of annotation visibility flags — veraPDF validates appearance content
    ///   even for hidden annotations (empirically confirmed, 2026-06-23).</description></item>
    /// </list>
    /// <para>
    /// <strong>Cycle guard:</strong> Form XObject traversal tracks visited stream object numbers in a
    /// <see cref="HashSet{T}"/>; cycles (A draws B draws A) are detected and skipped.
    /// Recursion is also bounded to <see cref="MaxFormXObjectDepth"/> levels.
    /// </para>
    /// <para>
    /// <strong>Defensive:</strong> any decode or resolve failure on a single stream is silently
    /// swallowed; the collector never throws. The list may be empty when no non-page content streams
    /// are present or all fail to decode.
    /// </para>
    /// <para>
    /// Cites ISO 32000-1:2008 §8.8 (Form XObjects), §9.6.4 (Type 3 fonts) and §12.5.5 (annotation
    /// appearances). Which streams count as reachable was set by probing veraPDF, not derived from
    /// a clause. The 2026-11-21 audit (#418) found that ISO 19005-2 6.2.2 also counts Type 1 tiling
    /// patterns as content streams and that this collector never visits them, so every rule that
    /// relies on it inherits that gap.
    /// </para>
    /// </summary>
    public static IReadOnlyList<ReachableContentStream> GetReachableContentStreams(
        PreflightContext context, PdfDictionary page)
    {
        var result = new List<ReachableContentStream>();
        // Cycle guard: tracks object numbers of Form XObject streams already visited,
        // so a recursive Do chain (A → B → A) terminates.
        var visitedFormObjNums = new HashSet<int>();

        // ── 1. Form XObjects (drawn-only) ─────────────────────────────────────
        // Parse the page content to find all Do-drawn XObjects, then recurse.
        try
        {
            var pageBytes = GetPageContent(context, page);
            if (pageBytes is { Length: > 0 })
            {
                if (context.ResolveInherited(page, _resources) is PdfDictionary pageResources)
                    CollectDrawnFormXObjects(context, pageBytes, pageResources, result, visitedFormObjNums, 0);
            }
        }
        catch
        {
            // Page content failure — skip Form XObject collection; do not abort other kinds.
        }

        // ── 2. Type 3 CharProcs (all glyphs for USED fonts) ──────────────────
        // veraPDF validates all CharProcs of every Type 3 font that is selected by a Tf operator
        // in the page content — not just the glyphs actually shown, but also not fonts that are
        // merely present in /Resources but never selected (empirically confirmed, 2026-06-23).
        try
        {
            if (context.ResolveInherited(page, _resources) is PdfDictionary pageResources
                && context.Resolve(pageResources.Get(_font)) is PdfDictionary fonts)
            {
                // Determine which font resource names are actually selected by Tf on this page.
                // Re-use the existing Analyze pass; the cost is one extra page-content scan.
                var usedFontNames = Analyze(context, page).UsedFonts;

                foreach (var fontEntry in fonts.Entries)
                {
                    // Only process Type3 fonts that are actually selected by content (Tf).
                    if (!usedFontNames.Contains(fontEntry.Key.Value))
                        continue;

                    try
                    {
                        if (context.Resolve(fontEntry.Value) is not PdfDictionary fontDict)
                            continue;
                        if (context.Resolve(fontDict.Get(_subtype)) is not PdfName subtypeName
                            || subtypeName.Value != "Type3")
                            continue;
                        if (context.Resolve(fontDict.Get(_charProcs)) is not PdfDictionary charProcs)
                            continue;

                        // The Type3 font's own /Resources (ISO 32000-1 §9.6.4 / Table 111).
                        var type3Resources = context.Resolve(fontDict.Get(_resources)) as PdfDictionary;

                        foreach (var procEntry in charProcs.Entries)
                        {
                            try
                            {
                                var stream = context.ResolveStream(procEntry.Value);
                                if (stream is null) continue;
                                var bytes = context.DecodeStream(stream);
                                if (bytes is not { Length: > 0 }) continue;
                                result.Add(new ReachableContentStream(bytes, type3Resources, ContentStreamKind.Type3CharProc));
                            }
                            catch { /* skip one bad CharProc */ }
                        }
                    }
                    catch { /* skip one bad font */ }
                }
            }
        }
        catch
        {
            // Font enumeration failure — skip; do not abort.
        }

        // ── 3. Annotation appearance streams (all, regardless of visibility) ───
        try
        {
            if (context.Resolve(page.Get(_annots)) is PdfArray annots)
            {
                for (var i = 0; i < annots.Count; i++)
                {
                    try
                    {
                        if (context.Resolve(annots[i]) is not PdfDictionary annot) continue;
                        if (context.Resolve(annot.Get(_ap)) is not PdfDictionary ap) continue;

                        // /AP /N: can be a stream (direct appearance) or a sub-dictionary
                        // (keyed appearance states, e.g. for button fields).
                        // ISO 32000-1 §12.5.5 Table 168: /N = normal appearance.
                        CollectApNStream(context, ap.Get(_n), result);
                    }
                    catch { /* skip one bad annotation */ }
                }
            }
        }
        catch
        {
            // Annots enumeration failure — skip; do not abort.
        }

        return result;
    }

    // Scans the content bytes for Do operators, resolves each drawn XObject that is a Form,
    // and recurses into its own content stream (depth-first, cycle-guarded).
    private static void CollectDrawnFormXObjects(
        PreflightContext context,
        byte[] contentBytes,
        PdfDictionary resources,
        List<ReachableContentStream> result,
        HashSet<int> visitedObjNums,
        int depth)
    {
        if (depth > MaxFormXObjectDepth)
            return;

        if (context.Resolve(resources.Get(_xObject)) is not PdfDictionary xObjects)
            return;

        string? lastName = null;
        try
        {
            var lexer = new PdfLexer(contentBytes);
            while (!lexer.AtEnd)
            {
                var token = lexer.NextToken();
                if (token.Kind == TokenKind.EndOfInput) break;

                if (token.Kind == TokenKind.Name)
                {
                    lastName = DecodeName(token.Raw.Span);
                    continue;
                }

                if (token.Kind == TokenKind.Keyword)
                {
                    var op = Encoding.Latin1.GetString(token.Raw.Span);
                    if (op == "ID")
                    {
                        // Skip inline-image binary data.
                        SkipInlineImageData(lexer, contentBytes);
                    }
                    else if (op == "Do" && lastName is not null)
                    {
                        // Resolve the XObject named by lastName.
                        var xObjRef = xObjects.Get(new PdfName(lastName));
                        if (xObjRef is PdfIndirectReference r)
                        {
                            // Cycle guard: skip if already visited.
                            if (!visitedObjNums.Add(r.ObjectNumber))
                            {
                                lastName = null;
                                continue;
                            }

                            try
                            {
                                if (context.Resolve(xObjRef) is PdfDictionary xObjDict
                                    && context.Resolve(xObjDict.Get(_subtype)) is PdfName xSubtype
                                    && xSubtype.Value == _form.Value)
                                {
                                    var stream = context.ResolveStream(xObjRef);
                                    if (stream is not null)
                                    {
                                        var bytes = context.DecodeStream(stream);
                                        if (bytes is { Length: > 0 })
                                        {
                                            // The Form XObject's own /Resources (may be null).
                                            var formResources = context.Resolve(xObjDict.Get(_resources)) as PdfDictionary;
                                            result.Add(new ReachableContentStream(bytes, formResources, ContentStreamKind.FormXObject));

                                            // Recurse: the Form XObject may itself draw other Forms.
                                            // Use formResources if present, otherwise fall back to parent resources.
                                            var resourcesForChildren = formResources ?? resources;
                                            CollectDrawnFormXObjects(context, bytes, resourcesForChildren, result, visitedObjNums, depth + 1);
                                        }
                                    }
                                }
                            }
                            catch { /* skip one bad XObject; cycle-guard entry already added */ }
                        }
                    }

                    lastName = null;
                }
            }
        }
        catch { /* lexer error — keep what was collected */ }
    }

    // Collects appearance streams from /AP /N (either a direct stream or a sub-dictionary
    // keyed by appearance state names per ISO 32000-1 §12.5.5).
    //
    // The branch decision uses ResolveStream to probe whether /N (or the object it references)
    // IS a stream.  The reader's Resolve() method returns the stream's inline dictionary (a
    // PdfDictionary, not a PdfStream) for stream objects, so "resolved is PdfDictionary" is true
    // for BOTH a stream object and a plain dictionary — making type-testing on the resolved value
    // unreliable.  ResolveStream, by contrast, returns non-null only when the object is actually
    // a stream.
    //
    // FIX 1 (indirect sub-dict):
    //   When /N = 8 0 R where object 8 is << /Off 6 0 R /On 7 0 R >> (a plain dictionary, not a
    //   stream), the old code branched on `nObj is PdfIndirectReference` and called
    //   ResolveStream(nRef), which returned null (object 8 is not a stream) and silently dropped all
    //   state streams.  The fix below calls ResolveStream(nObj) first; if it returns null the object
    //   is not a stream so we fall through to the sub-dictionary path, which now works for both
    //   direct and indirect sub-dicts.
    private static void CollectApNStream(
        PreflightContext context,
        PdfObject? nObj,
        List<ReachableContentStream> result)
    {
        if (nObj is null) return;

        // Try to resolve as a stream first.  ResolveStream returns non-null only for actual PDF
        // stream objects (regardless of whether /N is a direct or indirect reference).
        ParsedStream? directStream = null;
        try { directStream = context.ResolveStream(nObj); } catch { }

        if (directStream is not null)
        {
            // Direct appearance: /N is (or points to) a stream.
            try
            {
                var bytes = context.DecodeStream(directStream);
                if (bytes is not { Length: > 0 }) return;
                var apResources = context.Resolve(directStream.Dictionary.Get(_resources)) as PdfDictionary;
                result.Add(new ReachableContentStream(bytes, apResources, ContentStreamKind.AnnotationAppearance));
            }
            catch { }
        }
        else
        {
            // Not a stream: /N is (or points to) a sub-dictionary keyed by appearance state names,
            // e.g. << /Off 6 0 R /On 7 0 R >>.  Works whether the sub-dict is direct or indirect.
            var resolved = context.Resolve(nObj);
            if (resolved is not PdfDictionary subDict) return;

            foreach (var entry in subDict.Entries)
            {
                try
                {
                    var stream = context.ResolveStream(entry.Value);
                    if (stream is null) continue;
                    var bytes = context.DecodeStream(stream);
                    if (bytes is not { Length: > 0 }) continue;
                    var apResources = context.Resolve(stream.Dictionary.Get(_resources)) as PdfDictionary;
                    result.Add(new ReachableContentStream(bytes, apResources, ContentStreamKind.AnnotationAppearance));
                }
                catch { /* skip one bad appearance state */ }
            }
        }
    }

    // ── End of non-page content stream collector ───────────────────────────────────────────────────

    /// <summary>The page's concatenated, decoded content-stream bytes (or null when empty/undecodable).
    /// Exposed for rules that need a deeper content scan than the operand tracking above.</summary>
    public static byte[]? GetPageContent(PreflightContext context, PdfDictionary page)
        => GetContentBytes(context, page, out _);

    // leftOut says that a content stream of the page is not in the bytes.
    private static byte[]? GetContentBytes(PreflightContext context, PdfDictionary page, out bool leftOut)
    {
        leftOut = false;
        var contentsObj = page.Get(_contents);
        using var ms = new MemoryStream();
        if (context.Resolve(contentsObj) is PdfArray array)
        {
            for (var i = 0; i < array.Count; i++)
                leftOut |= !AppendStream(context, array[i], ms);
        }
        else if (contentsObj is not null)
        {
            leftOut = !AppendStream(context, contentsObj, ms);
        }
        return ms.Length == 0 ? null : ms.ToArray();
    }

    private static bool AppendStream(PreflightContext context, PdfObject? streamRef, MemoryStream ms)
    {
        var stream = context.ResolveStream(streamRef);
        if (stream is null)
            return false;
        var bytes = context.DecodeStream(stream);
        if (bytes is null)
            return false;
        ms.Write(bytes);
        ms.WriteByte((byte)'\n'); // separate concatenated content streams (ISO 32000-1 §7.8.2)
        return true;
    }

    private static string DecodeName(ReadOnlySpan<byte> raw)
    {
        // raw includes the leading '/'. Decode #XX escapes (ISO 32000-1 §7.3.5).
        var sb = new StringBuilder(raw.Length);
        for (var i = 1; i < raw.Length; i++)
        {
            if (raw[i] == (byte)'#' && i + 2 < raw.Length && Hex(raw[i + 1]) >= 0 && Hex(raw[i + 2]) >= 0)
            {
                sb.Append((char)((Hex(raw[i + 1]) << 4) | Hex(raw[i + 2])));
                i += 2;
            }
            else
            {
                sb.Append((char)raw[i]);
            }
        }
        return sb.ToString();
    }

    // Decodes raw integer bytes (ASCII digits, optional leading sign) to int. Returns null on failure.
    private static int? ParseInt(ReadOnlySpan<byte> raw)
    {
        if (raw.IsEmpty) return null;
        var sign = 1;
        var i = 0;
        if (raw[0] == (byte)'-') { sign = -1; i = 1; }
        else if (raw[0] == (byte)'+') { i = 1; }
        if (i >= raw.Length) return null;
        var value = 0;
        for (; i < raw.Length; i++)
        {
            if (raw[i] < (byte)'0' || raw[i] > (byte)'9') return null;
            var digit = raw[i] - '0';
            if (value > (int.MaxValue - digit) / 10) return null; // too large for an int
            value = value * 10 + digit;
        }
        return sign * value;
    }

    // The value of a real that is a whole number, such as "3.0"; null for any other.
    private static int? ParseWholeReal(ReadOnlySpan<byte> raw)
        => double.TryParse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value)
            && value == Math.Floor(value) && value is >= int.MinValue and <= int.MaxValue
                ? (int)value
                : null;

    // Decodes the raw bytes of a LiteralString or HexString token to the content bytes. A hex
    // string with a byte that is no hex digit is read from its valid digits.
    private static byte[] DecodeStringBytes(Token token, out bool wrongDigit)
    {
        wrongDigit = false;
        if (token.Kind == TokenKind.LiteralString)
            return PdfObjectParser.DecodeLiteralString(token.Raw).Bytes.ToArray();
        if (token.Kind != TokenKind.HexString)
            return [];

        var raw = token.Raw.Span;
        foreach (var b in raw[1..^1])
            wrongDigit |= !IsWhitespace(b) && Hex(b) < 0;

        ReadOnlyMemory<byte> digits = token.Raw;
        if (wrongDigit)
            digits = (byte[])[(byte)'<', .. token.Raw.ToArray().Where(b => Hex(b) >= 0), (byte)'>'];
        return PdfObjectParser.DecodeHexString(digits).Bytes.ToArray();
    }

    // Decodes a string token to a UTF-16 / Latin-1 string for property dict values.
    private static string DecodeStringToUtf16(Token token, out bool wrongDigit)
    {
        var bytes = DecodeStringBytes(token, out wrongDigit);
        if (bytes.Length == 0) return string.Empty;
        // PDF strings: if starts with BOM (FE FF → UTF-16 BE, FF FE → UTF-16 LE), decode accordingly;
        // otherwise treat as PDFDocEncoding / Latin-1.
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        return Encoding.Latin1.GetString(bytes);
    }

    private static int Hex(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => -1,
    };

    // How far after an EI the content is looked at.
    private const int OperatorWindow = 128;

    /// <summary>
    /// Moves <paramref name="lexer"/> from the end of <c>ID</c> past the <c>EI</c> that ends the data.
    /// After the end mark of ASCIIHex or ASCII85 data it is the <c>EI</c> that follows the mark. An
    /// <c>EI</c> with white space before it, and white space or the end of the content after it, ends
    /// the data. An <c>EI</c> without white space before it (ISO 32000-1, 8.9.7, asks for none), or
    /// with a delimiter after it, ends the data where readable content follows.
    /// </summary>
    /// <returns>
    /// Where the <c>EI</c> taken has no white space before it and follows no end mark, the position of
    /// the next <c>EI</c>: past it the graphics state cannot be told for certain.
    /// <see cref="int.MaxValue"/> otherwise.
    /// </returns>
    internal static int SkipInlineImageData(PdfLexer lexer, ReadOnlySpan<byte> content)
        => SkipInlineImageData(lexer, content, out _);

    // passedOver: an EI was not taken as the end, so the bytes before the one taken may hold
    // operators that were meant to be read.
    private static int SkipInlineImageData(PdfLexer lexer, ReadOnlySpan<byte> content, out bool passedOver)
    {
        passedOver = false;
        var search = _inlineImageSearches.GetValue(lexer, _ => new InlineImageSearch());
        var filter = InlineImageFilter(content, search.DataStart, lexer.Position - 2);

        // A single white space follows ID.
        var start = lexer.Position;
        if (start < content.Length && IsWhitespace(content[start]))
            start++;
        search.DataStart = start;

        var marked = EndAfterMark(content, start, filter, search);
        if (marked >= 0)
        {
            lexer.Seek(marked);
            return int.MaxValue;
        }

        for (var i = start; (i = NextEndImage(content, i)) != int.MaxValue; i += 2)
        {
            var spacedBefore = i == 0 || IsWhitespace(content[i - 1]);
            if ((spacedBefore && (i + 2 == content.Length || IsWhitespace(content[i + 2])))
                || ReadableContentFollows(content, i + 2))
            {
                lexer.Seek(i + 2);
                return spacedBefore ? int.MaxValue : RememberedEndImage(content, i + 2, search);
            }

            passedOver = true;
        }

        lexer.Seek(content.Length);
        return int.MaxValue;
    }

    // Whether EI stands at i, with white space, a delimiter or the end of the content after it.
    private static bool IsEndImage(ReadOnlySpan<byte> content, int i)
        => i + 1 < content.Length && content[i] == (byte)'E' && content[i + 1] == (byte)'I'
            && (i + 2 == content.Length || IsWhitespace(content[i + 2])
                || "()<>[]{}/%"u8.Contains(content[i + 2]));

    // The position of the next EI from here that ends a word, int.MaxValue where there is none.
    private static int NextEndImage(ReadOnlySpan<byte> content, int from)
    {
        while (from < content.Length)
        {
            var found = content[from..].IndexOf("EI"u8);
            if (found < 0)
                break;
            from += found;
            if (IsEndImage(content, from))
                return from;
            from++;
        }

        return int.MaxValue;
    }

    // NextEndImage, remembered between the images of one content stream.
    private static int RememberedEndImage(ReadOnlySpan<byte> content, int from, InlineImageSearch search)
    {
        if (search.NextEnd < from)
            search.NextEnd = NextEndImage(content, from);
        return search.NextEnd;
    }

    // Whether the bytes from here, as far as they are looked at, are white space and printable
    // ASCII, and the first keyword in them is an operator or the content ends before one. A string or
    // a comment that does not end in them makes the answer no.
    private static bool ReadableContentFollows(ReadOnlySpan<byte> content, int from)
    {
        var window = content.Slice(from, Math.Min(OperatorWindow, content.Length - from));
        var cut = from + window.Length < content.Length;
        foreach (var b in window)
        {
            if (b is not (9 or 10 or 12 or 13 or (>= 0x20 and <= 0x7E)))
                return false;
        }

        var i = 0;
        while (i < window.Length)
        {
            var b = window[i];
            if (IsWhitespace(b) || b is (byte)'[' or (byte)']')
            {
                i++;
            }
            else if (b == (byte)'%')
            {
                while (i < window.Length && window[i] is not (10 or 13))
                    i++;
                if (i == window.Length && cut)
                    return false;
            }
            else if (b == (byte)'(')
            {
                var depth = 0;
                do
                {
                    if (window[i] == (byte)'\\')
                        i++;
                    else if (window[i] == (byte)'(')
                        depth++;
                    else if (window[i] == (byte)')')
                        depth--;
                    i++;
                }
                while (depth > 0 && i < window.Length);
                if (depth > 0)
                    return false;
            }
            else if (window[i..].StartsWith("<<"u8) || window[i..].StartsWith(">>"u8))
            {
                i += 2;
            }
            else if (b == (byte)'<')
            {
                var close = window[i..].IndexOf((byte)'>');
                if (close < 0)
                    return false;
                i += close + 1;
            }
            else if (b is (byte)'>' or (byte)')' or (byte)'{' or (byte)'}')
            {
                return false;
            }
            else
            {
                // A name, a number or a keyword: up to white space or a delimiter.
                var after = window[(i + 1)..].IndexOfAny(" \t\n\f\r()<>[]{}/%"u8);
                var length = after < 0 ? window.Length - i : after + 1;
                var word = window.Slice(i, length);
                i += length;
                if (b == (byte)'/' || word.IndexOfAnyExcept("0123456789+-."u8) < 0
                    || word.SequenceEqual("true"u8) || word.SequenceEqual("false"u8)
                    || word.SequenceEqual("null"u8))
                    continue;

                // A keyword at the end of the window may be cut short. EI and ID do not follow EI.
                var op = Encoding.Latin1.GetString(word);
                return !(cut && i == window.Length) && op is not ("EI" or "ID")
                    && ContentStreamOperatorRule.Iso32000Operators.Contains(op);
            }
        }

        return !cut;
    }

    // The first filter of the inline image whose ID starts at idStart, or null. BI is looked for
    // no further back than floor.
    private static string? InlineImageFilter(ReadOnlySpan<byte> content, int floor, int idStart)
    {
        var begin = idStart - 2;
        while (begin >= floor
            && !(content[begin] == (byte)'B' && content[begin + 1] == (byte)'I'
                && (begin == 0 || IsWhitespace(content[begin - 1]))
                && (IsWhitespace(content[begin + 2]) || content[begin + 2] == (byte)'/')))
            begin--;
        if (begin < floor || begin < 0)
            return null;

        var dictionary = content[(begin + 2)..idStart];
        var i = 0;
        while (TryReadWord(dictionary, ref i, out var key))
        {
            if (key[0] != (byte)'/' || DecodeName(key) is not ("F" or "Filter"))
                continue;

            if (!TryReadWord(dictionary, ref i, out var value)
                || (value[0] == (byte)'[' && !TryReadWord(dictionary, ref i, out value)))
                break;
            return value[0] == (byte)'/' ? DecodeName(value) : null;
        }

        return null;
    }

    // The next word of an inline image's dictionary: a name, a literal or hex string, << or >>,
    // another single delimiter, or a run of regular characters. White space and comments are passed.
    // False at the end.
    private static bool TryReadWord(ReadOnlySpan<byte> content, ref int i, out ReadOnlySpan<byte> word)
    {
        while (i < content.Length && (IsWhitespace(content[i]) || content[i] == (byte)'%'))
        {
            if (content[i] != (byte)'%')
                i++;
            else
                while (i < content.Length && content[i] is not (10 or 13))
                    i++;
        }

        word = default;
        if (i >= content.Length)
            return false;

        var start = i;
        var b = content[i];
        if (b == (byte)'(')
        {
            var depth = 0;
            do
            {
                if (content[i] == (byte)'\\')
                    i++;
                else if (content[i] == (byte)'(')
                    depth++;
                else if (content[i] == (byte)')')
                    depth--;
                i++;
            }
            while (depth > 0 && i < content.Length);
        }
        else if (content[i..].StartsWith("<<"u8) || content[i..].StartsWith(">>"u8))
        {
            i += 2;
        }
        else if (b == (byte)'<')
        {
            var close = content[i..].IndexOf((byte)'>');
            i = close < 0 ? content.Length : i + close + 1;
        }
        else if (b is (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'>' or (byte)')')
        {
            i++;
        }
        else
        {
            var after = content[(i + 1)..].IndexOfAny(" \0\t\n\f\r()<>[]{}/%"u8);
            i = after < 0 ? content.Length : i + after + 1;
        }

        i = Math.Min(i, content.Length);
        word = content[start..i];
        return true;
    }

    // Where reading goes on after ASCIIHex or ASCII85 data: past the EI that follows the end mark.
    // -1 for other data, and where no end mark with EI after it ends the bytes of the alphabet.
    private static int EndAfterMark(
        ReadOnlySpan<byte> content, int start, string? filter, InlineImageSearch search)
    {
        var i = start;
        int mark;
        if (filter is "AHx" or "ASCIIHexDecode")
        {
            while (i < content.Length && (IsWhitespace(content[i]) || Hex(content[i]) >= 0))
                i++;
            mark = i < content.Length && content[i] == (byte)'>' ? i + 1 : -1;
        }
        else if (filter is "A85" or "ASCII85Decode" && start > search.NoBase85MarkTo)
        {
            while (i < content.Length
                && (IsWhitespace(content[i]) || content[i] is >= (byte)'!' and <= (byte)'u' or (byte)'z'))
                i++;
            mark = content[i..].StartsWith("~>"u8) ? i + 2 : -1;
        }
        else
        {
            return -1;
        }

        if (mark >= 0)
        {
            while (mark < content.Length && IsWhitespace(content[mark]))
                mark++;
            if (IsEndImage(content, mark))
                return mark + 2;
        }

        if (filter is "A85" or "ASCII85Decode")
            search.NoBase85MarkTo = i;
        return -1;
    }

    // What the earlier searches in one content stream found.
    private sealed class InlineImageSearch
    {
        public int DataStart;
        public int NextEnd = -1;
        public int NoBase85MarkTo = -1;
    }

    private static readonly ConditionalWeakTable<PdfLexer, InlineImageSearch> _inlineImageSearches = new();

    private static bool IsWhitespace(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
}
