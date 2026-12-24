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
///         determinable language (via its direct enclosing struct element's <c>/Lang</c> or the
///         catalog <c>/Lang</c>).</item>
///   <item>7.2-25 (PDFormField): a form field with a <c>/TU</c> entry must have a determinable
///         language (via its associated struct element's <c>/Lang</c> or the catalog <c>/Lang</c>).</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>The innermost <c>/Lang</c> entry decides, and only one with text declares a language
/// (ISO 32000-1, 14.9.2.2 and 14.9.2.3): for 7.2-21 to 23 the element, its ancestors, then the
/// catalog. A null entry is no entry (7.3.9). veraPDF 1.30.4 takes an empty entry for a language,
/// so this rule reports more.</para>
///
/// <para><strong>7.2-24 and 7.2-25</strong> accept the <c>/Lang</c> of the direct structure parent
/// (through <c>/StructParent</c> and <c>/ParentTree</c>) or of the catalog, not one inherited from
/// an ancestor, which ISO 32000-1, 14.9.2.3 would allow. A <c>/Lang</c> of the annotation or field
/// dictionary does not count. So a file whose language stands on an ancestor only is reported
/// (#955). An empty <c>/Lang</c> on the nearest element that has one declares none, whatever the
/// catalog says.</para>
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
/// against veraPDF, before ISO 14289-1 was held. The 2026-11-21 audit against the clause text
/// (#428) found 7.2-24 and 7.2-25 broader, as above.</para>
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
            var state = tree.NearestLang(context, node);
            var declared = (state == LangState.Absent ? catalog : state) == LangState.Given;

            // Check each attribute independently; a node may carry more than one.
            if (dict.Get(_actualText) is not null && !declared)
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

            if (dict.Get(_alt) is not null && !declared)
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

            if (dict.Get(_e) is not null && !declared)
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
                if (!HasNonEmptyString(context.Resolve(annot.Get(_contents))))
                    continue;

                var parent = context.Resolve(annot.Get(_structParent)) is PdfInteger spInt
                    ? tree.StructParentOf(spInt.Value)
                    : null;
                if (DeclaredByParentOrCatalog(context, tree, parent, catalog))
                    continue;

                var subtype = (context.Resolve(annot.Get(PdfName.Subtype)) as PdfName)?.Value;
                var label = subtype is null ? "An annotation" : $"A /{subtype} annotation";
                context.Report(
                    "ISO14289-1:7.2-24",
                    Clause,
                    PreflightSeverity.Error,
                    $"{label} has a non-empty /Contents entry but no determinable natural language: "
                    + "neither its direct enclosing structure element nor the document catalog declares "
                    + "one, or a nearer /Lang names none (it is empty or not a text string). Give "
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
            if (field.Get(_tu) is not null)
            {
                // Field-dict /Lang does NOT satisfy (empirically confirmed).
                // Ancestor struct-element /Lang does NOT satisfy (empirically confirmed).
                var parent = context.Resolve(field.Get(_structParent)) is PdfInteger spInt
                    ? tree.StructParentOf(spInt.Value)
                    : null;

                if (!DeclaredByParentOrCatalog(context, tree, parent, catalog))
                {
                    var ft = (context.Resolve(field.Get(new PdfName("FT"))) as PdfName)?.Value;
                    var fieldLabel = ft is null ? "A form field" : $"A /{ft} form field";
                    context.Report(
                        "ISO14289-1:7.2-25",
                        Clause,
                        PreflightSeverity.Error,
                        $"{fieldLabel} has a /TU (tooltip) entry but no determinable natural language: "
                        + "neither its direct enclosing structure element nor the document catalog "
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

    // 7.2-24 and 7.2-25. An empty entry on the nearest element that has one hides every language
    // further out; a language counts from the direct parent or the catalog.
    private static bool DeclaredByParentOrCatalog(
        PreflightContext context, StructureTree tree, StructureTreeNode? parent, LangState catalog) =>
        tree.NearestLang(context, parent) != LangState.Unknown
        && (catalog == LangState.Given
            || (parent is not null && NaturalLanguage.Of(context, parent.Dict) == LangState.Given));

    // Returns true when the PDF object is a non-empty literal or hex string
    // (used for the /Contents check).
    private static bool HasNonEmptyString(PdfObject? obj) => obj switch
    {
        PdfLiteralString s => s.Bytes.Length > 0,
        PdfHexString h => h.Bytes.Length > 0,
        _ => false,
    };
}
