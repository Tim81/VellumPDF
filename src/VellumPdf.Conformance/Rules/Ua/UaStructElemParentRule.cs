// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Structure;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.1 testNumber 12 (PDF/UA-1: PDStructElem — every structure element shall contain a
/// <c>/P</c> (parent) entry). ISO 14289-1 7.1 says nothing about <c>/P</c>; the requirement is ISO
/// 32000-1 Table 323, reached through ISO 14289-1 6.2, and the rule reports the clause 7.1 (#428).
/// </summary>
/// <remarks>
/// The veraPDF predicate (object PDStructElem, clause 7.1, testNumber 12) is:
/// <c>containsParent == true</c>. Translated: every StructElem dictionary in the tree shall
/// carry a <c>/P</c> entry (pointing to its parent StructElem or to the StructTreeRoot).
///
/// <para>FP-safety notes:</para>
/// <para>
/// (1) The StructTreeRoot itself is NOT a StructElem — we walk the tree starting from the
///     StructTreeRoot's /K children, so the root is never in the node list.
/// </para>
/// <para>
/// (2) We read <c>/P</c> directly from the raw StructElem dict using <c>Dict.Get()</c> —
///     a key is "present" when it exists in the dict regardless of its resolved value. The
///     veraPDF predicate is <c>containsParent</c> (key presence), not a type check.
/// </para>
/// <para>
/// (3) Malformed nodes (non-dict /K entries, MCR/OBJR kids) are silently skipped by the
///     walker and never appear in <see cref="StructureTree.AllNodes"/>.
/// </para>
///
/// <para>
/// Compared with veraPDF on a hand-built tagged file, with and without the /P of one element (#613):
/// (a) without /P, 1.30.4, the version CI runs, fails clause 7.1, testNumbers 12 and 3; 1.30.2
///     fails 7.1-3 and not 7.1-12;
/// (b) with /P, neither version fails 7.1-12 or 7.1-3.
/// </para>
/// </remarks>
internal sealed class UaStructElemParentRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.1-12";

    public string Clause => "ISO 14289-1:2014, 7.1";

    private static readonly PdfName _p = new("P");

    public void Evaluate(PreflightContext context)
    {
        var tree = StructureTree.Analyze(context);
        if (tree.AllNodes.Count == 0)
            return; // No structure tree — UaTaggingRule covers the missing-StructTreeRoot case.

        foreach (var node in tree.AllNodes)
        {
            // Check key presence only: the veraPDF predicate is containsParent (exists), not type.
            if (node.Dict.Get(_p) is null)
            {
                context.Report(
                    RuleId,
                    Clause,
                    PreflightSeverity.Error,
                    $"A structure element (/{node.RawType ?? "<no /S>"}) is missing the required "
                    + "/P (parent) entry. PDF/UA-1 §7.1 requires every structure element to contain a "
                    + "parent reference.");
                return; // report at most once per document
            }
        }
    }
}
