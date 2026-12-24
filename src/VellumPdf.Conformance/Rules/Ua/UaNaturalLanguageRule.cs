// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Structure;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.2 natural-language determination rules (B6 batch):
/// <list type="bullet">
///   <item>7.2-21 (PDStructElem): a StructElem with <c>/ActualText</c> must have a determinable language.</item>
///   <item>7.2-22 (PDStructElem): a StructElem with <c>/Alt</c> must have a determinable language.</item>
///   <item>7.2-23 (PDStructElem): a StructElem with <c>/E</c> must have a determinable language.</item>
///   <item>7.2-24 (PDAnnot): an annotation with a non-empty <c>/Contents</c> must have a
///         determinable language (from its enclosing struct element, an ancestor of it, or the
///         catalog <c>/Lang</c>).</item>
///   <item>7.2-25 (PDFormField): a form field with a <c>/TU</c> entry must have a determinable
///         language (from its struct element, an ancestor of it, or the catalog <c>/Lang</c>).</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>The innermost <c>/Lang</c> entry decides, and only one with text declares a language
/// (ISO 32000-1, 14.9.2.2 and 14.9.2.3): the element, its ancestors, then the catalog. A null
/// entry is no entry (7.3.9). veraPDF 1.30.4 takes an empty entry for a language,
/// so this rule reports more.</para>
///
/// <para><strong>7.2-24 and 7.2-25</strong> take the element from <c>/StructParent</c> and the
/// <c>/ParentTree</c>. An element without <c>/Lang</c> inherits from its ancestors (14.9.2.3).
/// That <c>/Contents</c> and <c>/TU</c> have the language of the element that holds the object is
/// this library's reading: 14.9.2 names no annotation and no field entry. A <c>/Lang</c> of the
/// annotation or field dictionary does not count. veraPDF 1.30.4 asks the direct element
/// and the catalog only.</para>
///
/// <para>A string that begins with a language escape states its own language (14.9.2.1,
/// 7.9.2.2), and is not reported.</para>
///
/// <para><strong>An empty <c>/Contents</c> needs no language here.</strong> ISO 14289-1, 7.2 asks
/// for the natural language of text, and an empty string holds none. veraPDF 1.30.4 reports 7.2-24
/// for it when no language is declared.</para>
///
/// <para>An empty <c>/ActualText</c>, <c>/Alt</c> or <c>/E</c> still starts its check.</para>
///
/// <para><strong>7.2-33 (XMPLangAlt):</strong> not checked here; see
/// <see cref="UaOutlineLangRule"/>.</para>
///
/// <para>Cites ISO 14289-1:2014, 7.2. It was written from veraPDF's PDF/UA-1 profile and checked
/// against veraPDF, before ISO 14289-1 was held.</para>
/// </remarks>
internal sealed class UaNaturalLanguageRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.2-21-22-23-24-25";

    public string Clause => "ISO 14289-1:2014, 7.2";

    private static readonly PdfName _alt = new("Alt");
    private static readonly PdfName _actualText = new("ActualText");
    private static readonly PdfName _e = new("E");
    private static readonly PdfName _contents = new("Contents");
    private static readonly PdfName _tu = new("TU");
    private static readonly PdfName _structParent = new("StructParent");
    private static readonly PdfName _acroForm = new("AcroForm");
    private static readonly PdfName _fields = new("Fields");

    private const int MaxFieldDepth = 64;

    public void Evaluate(PreflightContext context)
    {
        var catalog = NaturalLanguage.Of(context, context.Catalog);
        var tree = StructureTree.Analyze(context);

        CheckStructElems(context, tree, catalog);
        CheckAnnotations(context, tree, catalog);
        CheckFormFields(context, tree, catalog);
    }

    // ── 7.2-21/22/23 ─────────────────────────────────────────────────────────

    private void CheckStructElems(PreflightContext context, StructureTree tree, LangState catalog)
    {
        foreach (var node in tree.AllNodes)
        {
            var dict = node.Dict;
            var declared = IsDeclared(context, tree, node, catalog);

            // Check each attribute independently; a node may carry more than one.
            if (dict.Get(_actualText) is not null && !declared
                && !TextEntry.StartsWithLanguageEscape(context, dict, _actualText))
            {
                context.Report(
                    "ISO14289-1:7.2-21",
                    Clause,
                    PreflightSeverity.Error,
                    "A structure element with an /ActualText entry has no determinable natural language: "
                    + "the nearest /Lang of the element, its ancestors or the document "
                    + "catalog names no language (it is empty or not a text string), or there is "
                    + "none. Give that entry a language or remove it; where there is none, give "
                    + "the element or the catalog a /Lang (ISO 14289-1:2014, 7.2, testNumber 21).");
            }

            if (dict.Get(_alt) is not null && !declared
                && !TextEntry.StartsWithLanguageEscape(context, dict, _alt))
            {
                context.Report(
                    "ISO14289-1:7.2-22",
                    Clause,
                    PreflightSeverity.Error,
                    "A structure element with an /Alt entry has no determinable natural language: "
                    + "the nearest /Lang of the element, its ancestors or the document "
                    + "catalog names no language (it is empty or not a text string), or there is "
                    + "none. Give that entry a language or remove it; where there is none, give "
                    + "the element or the catalog a /Lang (ISO 14289-1:2014, 7.2, testNumber 22).");
            }

            if (dict.Get(_e) is not null && !declared
                && !TextEntry.StartsWithLanguageEscape(context, dict, _e))
            {
                context.Report(
                    "ISO14289-1:7.2-23",
                    Clause,
                    PreflightSeverity.Error,
                    "A structure element with an /E (expansion) entry has no determinable natural language: "
                    + "the nearest /Lang of the element, its ancestors or the document "
                    + "catalog names no language (it is empty or not a text string), or there is "
                    + "none. Give that entry a language or remove it; where there is none, give "
                    + "the element or the catalog a /Lang (ISO 14289-1:2014, 7.2, testNumber 23).");
            }
        }
    }

    // ── 7.2-24 ───────────────────────────────────────────────────────────────

    private void CheckAnnotations(PreflightContext context, StructureTree tree, LangState catalog)
    {
        foreach (var page in context.EnumeratePages())
        {
            if (context.Resolve(page.Get(PdfName.Annots)) is not PdfArray annots)
                continue;

            for (var i = 0; i < annots.Count; i++)
            {
                if (context.Resolve(annots[i]) is not PdfDictionary annot)
                    continue;

                // Only fire when the annotation has a non-empty /Contents.
                if (!HasNonEmptyString(context.Resolve(annot.Get(_contents)))
                    || TextEntry.StartsWithLanguageEscape(context, annot, _contents))
                {
                    continue;
                }

                var parent = context.Resolve(annot.Get(_structParent)) is PdfInteger spInt
                    ? tree.StructParentOf(spInt.Value)
                    : null;
                if (IsDeclared(context, tree, parent, catalog))
                    continue;

                var subtype = (context.Resolve(annot.Get(PdfName.Subtype)) as PdfName)?.Value;
                var label = subtype is null ? "An annotation" : $"A /{subtype} annotation";
                context.Report(
                    "ISO14289-1:7.2-24",
                    Clause,
                    PreflightSeverity.Error,
                    $"{label} has a non-empty /Contents entry but no determinable natural language: "
                    + "neither its structure element, an ancestor of it nor the document catalog "
                    + "declares one, or a nearer /Lang names none (it is empty or not a text string). Give "
                    + "that entry a language or remove it; where there is none, give the element "
                    + "or the catalog a /Lang (ISO 14289-1:2014, 7.2, testNumber 24).");
            }
        }
    }

    // ── 7.2-25 ───────────────────────────────────────────────────────────────

    private void CheckFormFields(PreflightContext context, StructureTree tree, LangState catalog)
    {
        if (context.Resolve(context.Catalog.Get(_acroForm)) is not PdfDictionary acroForm)
            return;
        if (context.Resolve(acroForm.Get(_fields)) is not PdfArray fields)
            return;

        var visited = new HashSet<int>();
        WalkFields(context, tree, catalog, fields, visited, depth: 0);
    }

    private void WalkFields(
        PreflightContext context,
        StructureTree tree,
        LangState catalog,
        PdfArray fields,
        HashSet<int> visited,
        int depth)
    {
        if (depth > MaxFieldDepth)
            return;

        for (var i = 0; i < fields.Count; i++)
        {
            // Cycle guard.
            if (fields[i] is PdfIndirectReference r && !visited.Add(r.ObjectNumber))
                continue;
            if (context.Resolve(fields[i]) is not PdfDictionary field)
                continue;

            // Fire when the field has a /TU entry.
            if (field.Get(_tu) is not null
                && !TextEntry.StartsWithLanguageEscape(context, field, _tu))
            {
                // Field-dict /Lang does NOT satisfy (empirically confirmed).
                var parent = context.Resolve(field.Get(_structParent)) is PdfInteger spInt
                    ? tree.StructParentOf(spInt.Value)
                    : null;

                if (!IsDeclared(context, tree, parent, catalog))
                {
                    var ft = (context.Resolve(field.Get(new PdfName("FT"))) as PdfName)?.Value;
                    var fieldLabel = ft is null ? "A form field" : $"A /{ft} form field";
                    context.Report(
                        "ISO14289-1:7.2-25",
                        Clause,
                        PreflightSeverity.Error,
                        $"{fieldLabel} has a /TU (tooltip) entry but no determinable natural language: "
                        + "neither its structure element, an ancestor of it nor the document catalog "
                        + "declares one, or a nearer /Lang names none (it is empty or not a text string). "
                        + "Give that entry a language or remove it; where there is none, give the "
                        + "element or the catalog a /Lang (ISO 14289-1:2014, 7.2, testNumber 25).");
                }
            }

            // Recurse into child fields (/Kids).
            if (context.Resolve(field.Get(PdfName.Kids)) is PdfArray kids)
                WalkFields(context, tree, catalog, kids, visited, depth + 1);
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    // The nearest entry of the element and its ancestors decides; without one, the catalog.
    private static bool IsDeclared(
        PreflightContext context, StructureTree tree, StructureTreeNode? node, LangState catalog)
    {
        var state = tree.NearestLang(context, node);
        return (state == LangState.Absent ? catalog : state) == LangState.Given;
    }

    // Returns true when the PDF object is a non-empty literal or hex string
    // (used for the /Contents check).
    private static bool HasNonEmptyString(PdfObject? obj) => obj switch
    {
        PdfLiteralString s => s.Bytes.Length > 0,
        PdfHexString h => h.Bytes.Length > 0,
        _ => false,
    };
}
