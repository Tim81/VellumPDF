// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Rendering;

// The report of a brace token a band does not replace. The templates are known before any layout,
// so this runs once per save, not once per page.
public sealed partial class DocumentRenderer
{
    // Longest token text a message quotes; the grammar puts no bound on a name.
    private const int QuotedTokenLimit = 64;

    /// <summary>
    /// Set by a document in strict mode: the save stops before any layout once a band's template
    /// holds a token no placeholder replaces, so the refusal costs no layout and the document can be
    /// saved once the template is fixed.
    /// </summary>
    internal bool StopOnUnknownBandToken { get; init; }

    // One item per band and token, in the order the bands are read: the document's header and
    // footer, then the bands of the page-label ranges. Returns whether anything was reported.
    private bool ReportUnknownBandTokens()
    {
        var subject = 0L;
        var reported = false;

        reported |= ReportBand(Header, RunningBandKind.Header, "the document's header", ref subject);
        reported |= ReportBand(Footer, RunningBandKind.Footer, "the document's footer", ref subject);
        if (_rangeBands is { } set)
            foreach (var site in set.Sites)
            {
                // A band the document also uses as the same kind is the document's, as for a cut.
                var own = site.Kind == RunningBandKind.Header ? Header : Footer;
                if (ReferenceEquals(own, site.Band)) continue;
                reported |= ReportBand(site.Band, site.Kind, site.Subject, ref subject);
            }

        _sink.CurrentKind = LayoutElementKind.Document;
        return reported;
    }

    private bool ReportBand(RunningBand? band, RunningBandKind kind, string subject, ref long ordinal)
    {
        if (band is null) return false;

        var found = new List<(string Token, string? Zone, int Count)>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var overflow = 0;

        void Note(string token, string? zone)
        {
            if (index.TryGetValue(token, out var at))
            {
                var (t, z, c) = found[at];
                found[at] = (t, z, c == int.MaxValue ? c : c + 1);
            }
            else if (found.Count < LayoutDiagnosticSink.MaxItems)
            {
                index[token] = found.Count;
                found.Add((token, zone, 1));
            }
            else
            {
                overflow++;
            }
        }

        if (band.IsZoned)
        {
            var zones = new[] { ("left zone", band.Left), ("center zone", band.Center), ("right zone", band.Right) };
            foreach (var (name, zone) in zones)
                foreach (var run in zone!.Runs)
                    BandTokens.ForEachUnknown(run.Text, band.ChapterToken, band.RangePagesToken, t => Note(t, name));
        }
        else if (band.Template is { } template)
        {
            BandTokens.ForEachUnknown(template, band.ChapterToken, band.RangePagesToken, t => Note(t, null));
        }

        _sink.CurrentKind = kind == RunningBandKind.Header ? LayoutElementKind.Header : LayoutElementKind.Footer;
        _sink.CurrentIndex = null;
        _sink.CurrentPage = null;

        foreach (var (token, zone, count) in found)
        {
            var quoted = token.Length <= QuotedTokenLimit ? token : string.Concat(token.AsSpan(0, QuotedTokenLimit), "...");
            var hint = token switch
            {
                "{chapter}" => " Set RunningBand.ChapterToken for the band to replace it.",
                "{rangepages}" => " Set RunningBand.RangePagesToken for the band to replace it.",
                _ => "",
            };
            var where = zone is null ? subject : string.Concat(subject, ", ", zone);
            _sink.Report(
                LayoutDiagnosticCode.UnknownBandToken,
                ordinal++,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The text of {where} holds {quoted}, which the band does not replace, so every page draws it as written.{hint}"),
                count);
        }

        if (overflow > 0) _sink.AddDropped(overflow);
        return found.Count > 0 || overflow > 0;
    }
}
