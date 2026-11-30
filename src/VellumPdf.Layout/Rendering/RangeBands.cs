// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// One band a page-label range carries, with the name a message gives it: the first range that
/// holds the instance, as <see cref="RangeBandSet"/> found it.
/// </summary>
internal readonly record struct RangeBandSite(RunningBand Band, RunningBandKind Kind, string Range)
{
    /// <summary>"the header of the range PageBreak 4 starts", the subject of a message.</summary>
    internal string Subject => $"the {(Kind == RunningBandKind.Header ? "header" : "footer")} of {Range}";

    /// <summary>The subject at the start of a sentence.</summary>
    internal string Title => string.Concat(char.ToUpperInvariant(Subject[0]).ToString(), Subject.AsSpan(1));
}

/// <summary>
/// The bands the page-label ranges of a document carry, known before any layout runs: the range
/// <see cref="Document.PageLabel"/> starts and the range of every top-level labelled
/// <see cref="PageBreak"/>. A range that a later range on the same page replaces is still held here,
/// because the height reserved on every page has to be known before it is known which pages exist.
/// </summary>
internal sealed class RangeBandSet
{
    private readonly List<RangeBandSite> _sites = [];
    private readonly Dictionary<(RunningBandKind, RunningBand), int> _index = [];

    private RangeBandSet() { }

    /// <summary>Every distinct band by kind and instance, in the order its range first appears.</summary>
    internal IReadOnlyList<RangeBandSite> Sites => _sites;

    /// <summary>The first band of a kind with a given instance, or -1.</summary>
    internal int IndexOf(RunningBandKind kind, RunningBand band) =>
        _index.TryGetValue((kind, band), out var i) ? i : -1;

    /// <summary>True when some range sets a header.</summary>
    internal bool HasHeader { get; private set; }

    /// <summary>True when some range sets a footer.</summary>
    internal bool HasFooter { get; private set; }

    /// <summary>
    /// The largest height over the headers of the ranges, valid when <see cref="HasHeader"/>.
    /// </summary>
    internal double HeaderMax { get; private set; }

    /// <summary>The largest height over the footers of the ranges, valid when <see cref="HasFooter"/>.</summary>
    internal double FooterMax { get; private set; }

    /// <summary>The site of the header that sets <see cref="HeaderMax"/>: the first of the tallest.</summary>
    internal RangeBandSite? HeaderTallest { get; private set; }

    /// <summary>The site of the footer that sets <see cref="FooterMax"/>: the first of the tallest.</summary>
    internal RangeBandSite? FooterTallest { get; private set; }

    /// <summary>
    /// Reads the ranges the document holds, or returns null when none of them sets a band or says it
    /// has none, which is every document that does not use the feature.
    /// </summary>
    internal static RangeBandSet? Scan(IReadOnlyList<IRenderer> renderers, PageLabelRange? documentLabel)
    {
        RangeBandSet? set = null;
        HashSet<PageLabelRange>? seen = null;

        void Visit(PageLabelRange range, string name)
        {
            if (range.Header is null && range.Footer is null && !range.NoHeader && !range.NoFooter) return;
            seen ??= [];
            if (!seen.Add(range)) return;
            set ??= new RangeBandSet();
            if (range.Header is { } header) set.Add(header, RunningBandKind.Header, name);
            if (range.Footer is { } footer) set.Add(footer, RunningBandKind.Footer, name);
        }

        if (documentLabel is not null) Visit(documentLabel, "the range Document.PageLabel starts");
        for (var i = 0; i < renderers.Count; i++)
            if (renderers[i] is PageBreakRenderer { PageBreak.PageLabel: { } range })
                Visit(range, $"the range PageBreak {i.ToString(CultureInfo.InvariantCulture)} starts");

        return set;
    }

    private void Add(RunningBand band, RunningBandKind kind, string range)
    {
        var height = band.EffectiveHeight;

        // A band held by two ranges is named after the first.
        RangeBandSite site;
        if (_index.TryGetValue((kind, band), out var known))
            site = _sites[known];
        else
        {
            site = new RangeBandSite(band, kind, range);
            _index[(kind, band)] = _sites.Count;
            _sites.Add(site);
        }

        // Strictly larger, so a tie keeps the first range that holds the height.
        if (kind == RunningBandKind.Header)
        {
            if (!HasHeader || height > HeaderMax)
            {
                HeaderMax = height;
                HeaderTallest = site;
            }

            HasHeader = true;
        }
        else
        {
            if (!HasFooter || height > FooterMax)
            {
                FooterMax = height;
                FooterTallest = site;
            }

            HasFooter = true;
        }
    }
}

/// <summary>
/// What the save refuses about the bands of the page-label ranges that needs the document's
/// conformance claim, before any layout runs. A band that is a decoration still has to follow the
/// rules the claim puts on every font and link of the file.
/// </summary>
internal static class RangeBandChecks
{
    internal static void Run(IReadOnlyList<RangeBandSite> sites, PdfConformance claim)
    {
        if (claim == PdfConformance.None) return;

        foreach (var site in sites)
        {
            var band = site.Band;
            if (DrawsWithStandard14(band) is { } font)
                throw new InvalidOperationException(
                    $"{site.Title} is set in {font}, which is not embedded, and the document claims {ClaimName(claim)}. " +
                    $"{(claim == PdfConformance.PdfUA1 ? "ISO 14289-1:2014, 7.21.4.1" : "ISO 19005-2:2011, 6.2.11.4.1")} requires every font it uses to be embedded. " +
                    "Nothing has been laid out, so the document can be saved once the band's font is an embedded one or the claim is dropped.");

            // The draw writes a link only over text that is not white space, so a band of only white
            // space has no link to refuse, as the document's band has none.
            if (claim == PdfConformance.PdfUA1 && !band.IsZoned && band.Style.LinkUri is not null
                && !string.IsNullOrWhiteSpace(band.Template))
                throw new InvalidOperationException(
                    $"{site.Title} links to a URI, which a PDF/UA-1 claim refuses: the link would be untagged, and " +
                    "ISO 14289-1:2014, 7.18.5 does not allow that. " +
                    "Nothing has been laid out, so the document can be saved once the link is removed or the claim changed.");
        }
    }

    // The name of the first not embedded Standard 14 font the band can draw text in, or null. A band
    // with no text draws no font, so it is not refused for one.
    private static string? DrawsWithStandard14(RunningBand band)
    {
        if (!band.IsZoned)
            return band.Template.Length > 0 && !band.Style.FontRef.IsEmbedded ? Name(band.Style.FontRef) : null;

        foreach (var zone in new[] { band.Left!, band.Center!, band.Right! })
            foreach (var run in zone.Runs)
                if (run.Text.Length > 0 && !run.Style.FontRef.IsEmbedded)
                    return Name(run.Style.FontRef);
        return null;
    }

    private static string Name(FontReference font) => new PdfFontResource(font.Standard14, "F").BaseFontName;

    private static string ClaimName(PdfConformance claim) => claim switch
    {
        PdfConformance.PdfA2b => "PDF/A-2b",
        PdfConformance.PdfA2u => "PDF/A-2u",
        PdfConformance.PdfA2a => "PDF/A-2a",
        PdfConformance.PdfUA1 => "PDF/UA-1",
        _ => claim.ToString(),
    };
}
