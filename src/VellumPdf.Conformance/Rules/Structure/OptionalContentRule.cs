// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Structure;

/// <summary>
/// ISO 19005-2 §6.9 (Optional content). Each optional content configuration dictionary — the value
/// of the catalog's <c>/OCProperties</c> <c>/D</c> key and every element of the <c>/Configs</c>
/// array — shall contain a non-empty <c>/Name</c> string (§6.9-1), and those names shall be unique
/// across all configuration dictionaries, compared as the text they stand for (§6.9-2); a configuration dictionary that carries an
/// <c>/Order</c> array shall reference, in that array, every optional content group in the file
/// (§6.9-3); and a configuration dictionary shall not contain the <c>/AS</c> (automatic state) key
/// (§6.9-4).
/// </summary>
/// <remarks>
/// Cites ISO 19005-2:2011, 6.9. Its behaviour was checked against veraPDF's PDF/A-2 profile, and
/// ISO 19005-2 was not held when it was written. The 2026-11-21 audit against the clause text
/// (#418) found agreement, with one edge case: refusing an empty <c>/Name</c> string goes slightly
/// beyond "shall contain the Name key". These are object-graph checks on the configuration
/// dictionaries reached from the catalog's <c>/OCProperties</c>: the <c>/Order</c> array is walked
/// recursively (its nested grouping arrays and leading label strings are handled) and the optional
/// content groups it references are compared against the <c>/OCGs</c> array.
/// </remarks>
internal sealed class OptionalContentRule : IConformanceRule
{
    public string RuleId => "ISO19005-2:6.9-1-config-name";

    public string Clause => "ISO 19005-2:2011, 6.9";

    private const int MaxDepth = 64;

    private static readonly PdfName _ocProperties = new("OCProperties");
    private static readonly PdfName _d = new("D");
    private static readonly PdfName _configs = new("Configs");
    private static readonly PdfName _ocgs = new("OCGs");
    private static readonly PdfName _order = new("Order");
    private static readonly PdfName _name = new("Name");
    private static readonly PdfName _as = new("AS");

    public void Evaluate(PreflightContext context)
    {
        if (context.Resolve(context.Catalog.Get(_ocProperties)) is not PdfDictionary ocProperties)
            return;

        var configs = new List<PdfDictionary>();
        if (context.Resolve(ocProperties.Get(_d)) is PdfDictionary defaultConfig)
            configs.Add(defaultConfig);
        if (context.Resolve(ocProperties.Get(_configs)) is PdfArray configArray)
            for (var i = 0; i < configArray.Count; i++)
                if (context.Resolve(configArray[i]) is PdfDictionary config)
                    configs.Add(config);

        foreach (var config in configs)
            CheckConfig(context, config);

        CheckNameUniqueness(context, configs);
        CheckOrderCompleteness(context, ocProperties, configs);
    }

    private void CheckConfig(PreflightContext context, PdfDictionary config)
    {
        // §6.9-1: each configuration dictionary shall contain a Name key with a non-empty string value.
        if (!TextEntry.HasText(context, config, _name))
            context.Report(
                RuleId, Clause, PreflightSeverity.Error,
                "An optional content configuration dictionary lacks a non-empty /Name string, which "
                + "PDF/A-2 requires (§6.9).");

        // §6.9-4: the AS key shall not appear in any configuration dictionary.
        if (config.Get(_as) is not null)
            context.Report(
                "ISO19005-2:6.9-4-config-as", Clause, PreflightSeverity.Error,
                "An optional content configuration dictionary contains an /AS entry, which is not "
                + "permitted in PDF/A-2 (§6.9).");
    }

    // §6.9-2: the /Name values shall be unique across all configuration dictionaries.
    private void CheckNameUniqueness(PreflightContext context, List<PdfDictionary> configs)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var config in configs)
            if (ConfigName(context, config) is { } name && !seen.Add(name))
            {
                context.Report(
                    "ISO19005-2:6.9-2-config-name-unique", Clause, PreflightSeverity.Error,
                    $"Two optional content configuration dictionaries have the same /Name ({Shown(name)}). "
                    + "The names are compared as text, whatever encoding each is written in, and PDF/A-2 "
                    + "requires them to be unique (ISO 19005-2, §6.9). Give each configuration a name of its own.");
                return; // One report suffices; the verdict is unaffected by the count.
            }
    }

    // A comparison key of TextString as the message shows it: the text, cut after forty characters.
    private static string Shown(string key)
    {
        if (key[0] != 'T')
            return "the same bytes, which do not decode as text";

        var text = key[1..];
        if (text.Length == 0)
            return "both are empty";
        if (text.Length <= 40)
            return $"\"{text}\"";

        var cut = char.IsHighSurrogate(text[39]) ? 39 : 40;
        return $"\"{text[..cut]}...\"";
    }

    // §6.9-3: a configuration dictionary's /Order array (if present) shall reference every OCG.
    private void CheckOrderCompleteness(PreflightContext context, PdfDictionary ocProperties, List<PdfDictionary> configs)
    {
        if (context.Resolve(ocProperties.Get(_ocgs)) is not PdfArray ocgs)
            return;

        var allOcgs = new HashSet<int>();
        for (var i = 0; i < ocgs.Count; i++)
            if (ocgs[i] is PdfIndirectReference r)
                allOcgs.Add(r.ObjectNumber);
        if (allOcgs.Count == 0)
            return;

        foreach (var config in configs)
        {
            if (config.Get(_order) is not { } orderObj)
                continue;
            var referenced = new HashSet<int>();
            CollectOrderRefs(context, orderObj, referenced, 0);
            if (!allOcgs.IsSubsetOf(referenced))
            {
                context.Report(
                    "ISO19005-2:6.9-3-order-complete", Clause, PreflightSeverity.Error,
                    "An optional content configuration dictionary has an /Order array that does not "
                    + "reference every optional content group in the file (§6.9).");
                return;
            }
        }
    }

    // Gathers the OCG object numbers referenced by an /Order value: an /Order is an array whose
    // elements are OCG references or nested grouping arrays (optionally led by a label string).
    private static void CollectOrderRefs(PreflightContext context, PdfObject? node, HashSet<int> into, int depth)
    {
        if (depth > MaxDepth)
            return;
        if (node is PdfIndirectReference r)
        {
            if (context.Resolve(r) is PdfArray nested)
                CollectOrderRefs(context, nested, into, depth + 1);
            else
                into.Add(r.ObjectNumber);
            return;
        }
        if (context.Resolve(node) is PdfArray array)
            for (var i = 0; i < array.Count; i++)
                CollectOrderRefs(context, array[i], into, depth + 1);
    }

    // The text of the string value, which §6.9-2 compares. A string without text (empty, or a lone
    // byte order mark) is compared too, so two such names are reported here beside §6.9-1.
    private static string? ConfigName(PreflightContext context, PdfDictionary config)
        => context.Resolve(config.Get(_name)) switch
        {
            PdfLiteralString s => TextString.ComparisonKey(s.Bytes.Span),
            PdfHexString s => TextString.ComparisonKey(s.Bytes.Span),
            _ => null,
        };
}
