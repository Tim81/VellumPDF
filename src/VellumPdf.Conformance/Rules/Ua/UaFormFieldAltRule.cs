// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Structure;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.18.1, testNumber 3 — form field alternate name requirement.
/// A widget of a form field shall be described by a <c>/TU</c> on its field, or by an <c>/Alt</c>
/// on the structure element that directly encloses it.
/// </summary>
/// <remarks>
/// Cites ISO 14289-1:2014, 7.18.1; the id follows veraPDF's testNumber 3. It was written from
/// veraPDF's PDF/UA-1 profile and checked against veraPDF, before ISO 14289-1 was held. The
/// 2026-11-21 audit against the clause text (#428) found it broader: the rule never reads
/// <c>/Contents</c>, which 7.18.1 accepts as the alternative description, so a widget with
/// <c>/Contents</c> and neither <c>/TU</c> nor <c>/Alt</c> still fails.
///
/// <para><strong>Exemptions (per §7.18):</strong> a Widget annotation is exempt from §7.18
/// requirements when it is hidden (<c>F &amp; 2</c>) or its <c>/Rect</c> lies entirely outside the
/// page's effective crop box.</para>
///
/// <para><strong>Which <c>/TU</c>:</strong> a widget with a <c>/T</c> is its own field (the merged
/// form), and one without takes the <c>/TU</c> of its <c>/Parent</c>. A null <c>/T</c>, direct or
/// through a reference, is no <c>/T</c> (ISO 32000-1, 7.3.9); veraPDF 1.30.4 reads a reference
/// to null as a name. Ancestors further up are not
/// read, as veraPDF 1.30.4 does not read them. Separately, a dictionary in the field tree that has
/// a <c>/TU</c> is not checked further on that visit; its <c>/Kids</c> are still walked. veraPDF
/// passes a widget with neither <c>/T</c> nor <c>/Parent</c>; this rule does not exempt it.</para>
///
/// <para><strong>An empty string describes nothing,</strong> a byte order mark alone included, and
/// neither does a value that is not a string. A string of spaces is accepted, as veraPDF 1.30.4
/// accepts it.</para>
///
/// <para><strong><c>/Alt</c> on the structure element:</strong> it is read on the direct enclosing
/// element of the widget (via <c>/StructParent</c> → <c>/ParentTree</c>), mirroring
/// <see cref="UaAnnotContentsRule"/>. An <c>/Alt</c> on the annotation dictionary does not count.
/// If the lookup fails, <c>/Alt</c> is treated as absent.</para>
///
/// <para>The rule walks the <c>/AcroForm</c> field tree, so it does not see a widget that the tree
/// does not reach.</para>
/// </remarks>
internal sealed class UaFormFieldAltRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.18.1-3";

    public string Clause => "ISO 14289-1:2014, 7.18.1";

    private static readonly PdfName _acroForm = new("AcroForm");
    private static readonly PdfName _fields = new("Fields");
    private static readonly PdfName _tu = new("TU");
    private static readonly PdfName _alt = new("Alt");
    private static readonly PdfName _structParent = new("StructParent");
    private static readonly PdfName _t = new("T");
    private static readonly PdfName _ft = new("FT");

    private const int MaxFieldDepth = 64;

    public void Evaluate(PreflightContext context)
    {
        if (context.Resolve(context.Catalog.Get(_acroForm)) is not PdfDictionary acroForm)
            return;
        if (context.Resolve(acroForm.Get(_fields)) is not PdfArray fields)
            return;

        var tree = StructureTree.Analyze(context);

        // Build a page-lookup map for Widget annotation exemption checks.
        var pagesByAnnot = BuildAnnotPageMap(context);

        var visited = new HashSet<int>();
        WalkFields(context, tree, fields, pagesByAnnot, visited, depth: 0);
    }

    // Builds a map from Widget annotation indirect-object-number → page dictionary.
    // Used by UaAnnotationHelper.IsExempt which needs a page reference.
    private static Dictionary<int, PdfDictionary> BuildAnnotPageMap(PreflightContext context)
    {
        var map = new Dictionary<int, PdfDictionary>();
        foreach (var page in context.EnumeratePages())
        {
            if (context.Resolve(page.Get(PdfName.Annots)) is not PdfArray annots)
                continue;
            for (var i = 0; i < annots.Count; i++)
            {
                if (annots[i] is not PdfIndirectReference r)
                    continue;
                if (context.Resolve(annots[i]) is not PdfDictionary annot)
                    continue;
                var subtype = (context.Resolve(annot.Get(PdfName.Subtype)) as PdfName)?.Value;
                if (subtype == "Widget")
                    map.TryAdd(r.ObjectNumber, page);
            }
        }
        return map;
    }

    private void WalkFields(
        PreflightContext context,
        StructureTree tree,
        PdfArray fields,
        Dictionary<int, PdfDictionary> pagesByAnnot,
        HashSet<int> visited,
        int depth)
    {
        if (depth > MaxFieldDepth)
            return;

        for (var i = 0; i < fields.Count; i++)
        {
            int objNum = -1;
            if (fields[i] is PdfIndirectReference r)
            {
                objNum = r.ObjectNumber;
                if (!visited.Add(objNum))
                    continue;
            }

            if (context.Resolve(fields[i]) is not PdfDictionary field)
                continue;

            // Inherit /FT from parent chain if not present locally (for diagnostics only).
            var ft = (context.Resolve(field.Get(_ft)) as PdfName)?.Value;

            // Collect Widget annotations associated with this field dict.
            // Case 1: the field IS also a Widget (merged form) — /Subtype /Widget on same dict.
            // Case 2: the /Kids array contains Widget annotation children (not sub-fields).
            var widgets = new List<(PdfDictionary Widget, int ObjNum)>();
            CollectWidgets(context, field, objNum, widgets);

            // Determine whether this is a terminal field (has widgets or no kids at all).
            var hasSelfWidget = IsWidget(context, field);
            var hasKids = context.Resolve(field.Get(PdfName.Kids)) is PdfArray;

            bool isTerminalField = hasSelfWidget || !hasKids;

            // Only evaluate leaf / terminal fields that have widget annotations.
            // Pure container fields without any widgets are not subject to the rule.
            if (widgets.Count > 0 || isTerminalField)
            {
                EvaluateField(context, tree, field, ft, widgets, pagesByAnnot);
            }

            // Recurse into /Kids for sub-fields.
            if (context.Resolve(field.Get(PdfName.Kids)) is PdfArray kids)
                WalkFields(context, tree, kids, pagesByAnnot, visited, depth + 1);
        }
    }

    private static bool IsWidget(PreflightContext context, PdfDictionary dict)
    {
        var subtype = (context.Resolve(dict.Get(PdfName.Subtype)) as PdfName)?.Value;
        return subtype == "Widget";
    }

    // Collects the Widget annotations that are direct /Kids of this field dict.
    private static void CollectWidgets(
        PreflightContext context,
        PdfDictionary field,
        int fieldObjNum,
        List<(PdfDictionary Widget, int ObjNum)> widgets)
    {
        // Case 1: merged field+widget — the field dict itself has /Subtype /Widget.
        if (IsWidget(context, field))
        {
            widgets.Add((field, fieldObjNum));
            return;
        }

        // Case 2: explicit /Kids children that are Widget annotations (not sub-fields).
        if (context.Resolve(field.Get(PdfName.Kids)) is not PdfArray kids)
            return;

        for (var i = 0; i < kids.Count; i++)
        {
            int childObjNum = -1;
            if (kids[i] is PdfIndirectReference cr)
                childObjNum = cr.ObjectNumber;

            if (context.Resolve(kids[i]) is not PdfDictionary child)
                continue;

            if (IsWidget(context, child))
                widgets.Add((child, childObjNum));
        }
    }

    private void EvaluateField(
        PreflightContext context,
        StructureTree tree,
        PdfDictionary field,
        string? ft,
        List<(PdfDictionary Widget, int ObjNum)> widgets,
        Dictionary<int, PdfDictionary> pagesByAnnot)
    {
        if (HasText(context, field, _tu))
            return;

        // No /TU here. Check each associated Widget annotation.
        // The field satisfies the rule when ALL non-exempt widgets are described.
        // The field VIOLATES the rule when ANY non-exempt widget is not.
        // If there are no non-exempt widgets, the field is exempt from the rule.
        bool anyNonExemptWidget = false;
        bool anyMissingAlt = false;

        foreach (var (widget, widgetObjNum) in widgets)
        {
            // Find the page for this widget (needed for crop-box exemption check).
            PdfDictionary? page = null;
            if (widgetObjNum >= 0)
                pagesByAnnot.TryGetValue(widgetObjNum, out page);

            // Hidden or outside crop box → exempt.
            if (page is not null && UaAnnotationHelper.IsExempt(context, widget, page))
                continue;

            // Also check the hidden-flag exemption directly on the widget dict even when
            // the page lookup failed (merged-form widget may not appear in page /Annots).
            if (page is null)
            {
                var flags = FlagValue(context, widget);
                if ((flags & 2) != 0) // Hidden flag
                    continue;
            }

            anyNonExemptWidget = true;

            if (HasFieldTu(context, widget))
                continue;

            // Check /Alt on the direct enclosing structure element.
            if (WidgetHasStructAlt(context, tree, widget))
                continue;

            anyMissingAlt = true;
            break; // One violation is sufficient to fire.
        }

        // If there are non-exempt widgets and at least one lacks /Alt → violation.
        if (anyNonExemptWidget && anyMissingAlt)
        {
            var fieldLabel = ft is null ? "A form field" : $"A /{ft} form field";
            context.Report(
                RuleId, Clause, PreflightSeverity.Error,
                $"{fieldLabel} has a visible Widget annotation with neither a non-empty /TU (alternate "
                + "field name) on its field nor a non-empty /Alt on its enclosing structure element. "
                + "ISO 14289-1:2014 §7.18.1 requires an alternative description "
                + "(ISO 14289-1:2014, 7.18.1, testNumber 3).");
        }
    }

    // One step to /Parent, never a walk, so a /Parent chain that loops cannot hang the rule.
    private static bool HasFieldTu(PreflightContext context, PdfDictionary widget)
    {
        var field = context.Resolve(widget.Get(_t)) is null or PdfNull
            ? context.Resolve(widget.Get(PdfName.Parent)) as PdfDictionary
            : widget;
        return field is not null && HasText(context, field, _tu);
    }

    private static bool HasText(PreflightContext context, PdfDictionary dict, PdfName key)
    {
        var bytes = context.Resolve(dict.Get(key)) switch
        {
            PdfLiteralString s => s.Bytes.Span,
            PdfHexString s => s.Bytes.Span,
            _ => default,
        };
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            bytes = bytes[2..];
        else if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            bytes = bytes[3..];
        return !bytes.IsEmpty;
    }

    private static bool WidgetHasStructAlt(PreflightContext context, StructureTree tree, PdfDictionary widget)
    {
        if (context.Resolve(widget.Get(_structParent)) is not PdfInteger spInt)
            return false;
        var node = tree.StructParentOf(spInt.Value);
        if (node is null)
            return false;
        return HasText(context, node.Dict, _alt);
    }

    private static long FlagValue(PreflightContext context, PdfDictionary dict)
    {
        if (context.Resolve(dict.Get(new PdfName("F"))) is PdfInteger fi)
            return fi.Value;
        if (context.Resolve(dict.Get(new PdfName("F"))) is PdfReal fr)
            return (long)fr.Value;
        return 0;
    }
}
