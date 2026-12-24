// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Actions;
using VellumPdf.Conformance.Rules.Annotations;
using VellumPdf.Conformance.Rules.Colour;
using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Conformance.Rules.Graphics;
using VellumPdf.Conformance.Rules.Metadata;
using VellumPdf.Conformance.Rules.Signature;
using VellumPdf.Conformance.Rules.Structure;
using VellumPdf.Conformance.Rules.Transparency;
using VellumPdf.Conformance.Rules.Ua;

namespace VellumPdf.Conformance.Rules;

/// <summary>
/// Maps each <see cref="PdfConformance"/> level to the ordered list of rules that define it.
/// Profiles are built from explicit, hand-written rule lists — no reflection, no assembly
/// scanning — so the validator is fully AOT- and trim-compatible.
/// </summary>
internal static class RuleRegistry
{
    // Baseline structural rules shared by every conformance level. As coverage grows
    // (issues #109–#113) each level's profile is composed from these plus its level-specific rules.
    private static readonly IConformanceRule[] CommonStructure =
    [
        new DocumentCatalogRule(),
    ];

    // ISO 19005-2 §6.1 file-structure rules (header, trailer, cross-reference table, objects,
    // streams, limits), plus the §6.8 embedded-file, §6.9 optional-content and §6.10/§6.11 catalog
    // rules. Shared by every PDF/A-2 level.
    private static readonly IConformanceRule[] PdfA2FileStructure =
    [
        new FileHeaderRule(),
        new FileTrailerRule(),
        new CrossReferenceRule(),
        new ObjectLayoutRule(),
        new HexStringRule(),
        new StreamRule(),
        new NumericLimitsRule(),
        new CatalogRestrictionsRule(),
        new OptionalContentRule(),
        new PermissionsRule(),
        new EmbeddedFileRule(),
        new EmbeddedFilePdfaRule(),
        new NameUtf8Rule(),
    ];

    // ISO 19005-2 §6.2.3-§6.2.4 colour / §6.2.10 transparency rules, plus the §6.1.13 DeviceN
    // limit. Shared by every PDF/A-2 level.
    private static readonly IConformanceRule[] PdfA2ColourAndTransparency =
    [
        new OutputIntentRule(),
        new IccProfileRule(),
        new OverprintRule(),
        new BlendModeRule(),
        new DeviceNColorantRule(),
        new DeviceNColorantsRule(),
        new SeparationConsistencyRule(),
    ];

    // ISO 19005-2 §6.1.10 / §6.1.13 / §6.2.2 / §6.2.5 graphics-state / §6.2.6 rendering-intent /
    // §6.2.8 image / §6.2.9 XObject rules. Shared by every PDF/A-2 level.
    private static readonly IConformanceRule[] PdfA2Graphics =
    [
        new ContentStreamOperatorRule(),
        new InlineImageFilterRule(),
        new InheritedResourceRule(),
        new GraphicsStateRule(),
        new GraphicsStateNestingRule(),
        new ForbiddenXObjectRule(),
        new Jpeg2000Rule(),
    ];

    // ISO 19005-2 §6.2.11 font rules. Shared by every PDF/A-2 level.
    private static readonly IConformanceRule[] PdfA2Fonts =
    [
        new FontEmbeddingRule(),
        new FontStructureRule(),
        new GlyphPresenceRule(),
        new CidRangeRule(),
        new CMapContentRule(),
    ];

    // ISO 19005-2 §6.6 metadata, §6.3 annotation, §6.5 action, and §6.4 interactive-form rules.
    // Shared by every PDF/A-2 level. The XMP rule keys off the level being validated, so it asserts
    // B / U / A as appropriate.
    private static readonly IConformanceRule[] PdfA2Document =
    [
        new XmpConformanceRule(),
        new MetadataRule(),
        new ExtensionSchemaRule(),
        new PropertyUsageRule(),
        new PropertyValueTypeRule(),
        new AnnotationRule(),
        new ActionRule(),
        new Forms.XfaRule(),
        new Forms.InteractiveFormRule(),
    ];

    // ISO 19005-2 §6.4.3 digital-signature rules and §6.1.12-2 DocMDP reference constraint.
    private static readonly IConformanceRule[] PdfA2Signatures =
    [
        new SignatureRule(),
        new DocMdpReferenceRule(),
    ];

    private static readonly IConformanceRule[] PdfA2BRules =
    [
        .. CommonStructure,
        .. PdfA2FileStructure,
        .. PdfA2ColourAndTransparency,
        .. PdfA2Graphics,
        .. PdfA2Fonts,
        .. PdfA2Document,
        .. PdfA2Signatures,
    ];

    // PDF/A-2u = PDF/A-2b plus the character-to-Unicode requirement (ISO 19005-2 §6.2.11.7.2).
    private static readonly IConformanceRule[] PdfA2URules =
    [
        .. PdfA2BRules,
        new ToUnicodeRule(),
        new ToUnicodeValueRule(),
    ];

    // PDF/A-2a = PDF/A-2u plus tagged logical structure (ISO 19005-2 §6.7; the rule reports under
    // §6.8, see its remarks) and §6.7 structure-type and language-tag rules.
    private static readonly IConformanceRule[] PdfA2ARules =
    [
        .. PdfA2URules,
        new LogicalStructureRule(),
        // §6.7.3.4-1/-2/-3 — structure element type conformance (non-standard mapping,
        // circular mapping, standard-type-to-non-standard remap):
        new A2aStructureTypeRule(),
        // §6.7.4-1 — /Lang value syntax (catalog + structure elements):
        new A2aLangSyntaxRule(),
        // §6.7.3.3 — real content that no structure element describes. Warning, not error: the
        // clause's own text states this as a should, not a shall. The reasoning is in
        // A2aContentItemTaggingRule's remarks.
        new A2aContentItemTaggingRule(),
    ];

    // PDF/UA-1 (ISO 14289-1) is a distinct standard from PDF/A: it shares the baseline catalog
    // structure but has its own metadata, tagging, language, title, and tab-order requirements.
    private static readonly IConformanceRule[] PdfUA1Rules =
    [
        .. CommonStructure,
        new UaFileHeaderRule(),
        new UaMetadataRule(),
        new UaTaggingRule(),
        new UaSuspectsRule(),
        new UaLangRule(),
        new UaLangSyntaxRule(),
        new UaTitleRule(),
        new UaTabsRule(),
        new UaOptionalContentRule(),
        new UaEmbeddedFileRule(),
        new UaReferenceXObjectRule(),
        new UaXfaRule(),
        new UaTrapNetAnnotRule(),
        new UaLinkAnnotRule(),
        new UaAnnotContentsRule(),
        // Batch A3 — font clauses §7.21:
        new UaCidToGidMapRule(),
        new UaSymbolicFontRule(),
        // Batch A6 — TrueType cmap / Differences-compliance (§7.21.6-1/-2/-4):
        new UaTrueTypeCmapRule(),
        // Batch A4 — font clauses §7.21 (CMap, CharSet, CIDSet, CIDSystemInfo):
        new UaCMapRule(),
        new UaType1CharSetRule(),
        new UaCidSetRule(),
        new UaCidSystemInfoRule(),
        // Batch A5a — font clause §7.21.4.1-1 (rendering-mode-scoped embedding):
        new UaFontEmbeddingRule(),
        // Batch A5b — font clauses §7.21.8-1 (.notdef) and §7.21.7-2 (forbidden ToUnicode values):
        new UaNotdefGlyphRule(),
        new UaToUnicodeForbiddenRule(),
        // §7.21.7-1 — used-code Unicode mapping (derived; simple-font AGL model, composite skipped):
        new UaToUnicodeCharMappingRule(),
        // Batch A5c — font clause §7.21.4.1-2 (glyph presence, Tr-3-exempt):
        new UaGlyphPresenceRule(),
        // Batch A5d — §7.21.5-1 (glyph width consistency, Identity-H CIDFontType2 scope):
        new UaGlyphWidthRule(),
        // Batch B1 — structure-tree walker foundation (§7.1 role-map + §7.1-12 parent entry):
        new UaRoleMapRule(),
        new UaStructElemParentRule(),
        // Batch B9 — §7.1-5 non-standard structure type (SENonStandard):
        new UaNonStandardTypeRule(),
        // Batch B2 — §7.2 structure containment (table, list, TOC):
        new UaTableContainmentRule(),
        new UaListContainmentRule(),
        new UaTocContainmentRule(),
        // Batch B4 — §7.2 count and caption-position rules:
        new UaTableCountRule(),
        // Batch B7 — §7.2 table grid rules (intersection, column/row span consistency):
        new UaTableGridRule(),
        // Batch B3 — §7.3/§7.7 alt-text, §7.9 Note IDs, §7.4.4 heading structure:
        new UaAltTextRule(),
        new UaNoteIdRule(),
        new UaHeadingRule(),
        // Batch B5 — §7.18 annotation↔structure binding (7.18.1-1, 7.18.4-1, 7.18.5-1, 7.18.8-1):
        new UaAnnotStructureRule(),
        // Batch B6 — §7.2 natural-language determination (7.2-21/-22/-23/-24/-25):
        new UaNaturalLanguageRule(),
        // Batch B8 — §7.2 natural-language determination (7.2-2 outline, 7.2-33 XMP lang-alt):
        new UaOutlineLangRule(),
        // Batch C1 — §7.2 natural-language determination for marked-content sequences (7.2-30/-31/-32/-34):
        new UaMarkedContentLangRule(),
        // Batch C2 — §7.1-1/-2 artifact/tagged-content nesting (Artifact inside tagged; tagged inside Artifact):
        new UaArtifactTaggingRule(),
        // Batch C3 — §7.1-3 SESimpleContentItem: real content must be tagged or marked as Artifact:
        new UaSimpleContentItemRule(),
        // Batch B10 — §7.4.2 heading nesting, §7.5 connected headers:
        new UaHeadingNestingRule(),
        new UaTableHeaderRule(),
        // §5-3/5-4/5-5, §7.18.1-3, §7.18.4-2, §7.18.6.2-1/-2:
        new UaMediaClipRule(),
        new UaFormFieldAltRule(),
        new UaFormStructElemRule(),
        // §7.20-2 — Form XObject unique semantic parent (structure-linked form drawn from 2+ pages):
        new UaFormXObjectSemanticParentRule(),
        // §7.16-1 — encryption dictionary /P bit 10 (UA-1 only; PDF/A already forbids /Encrypt):
        new UaEncryptionPermissionsRule(),
    ];

    /// <summary>
    /// Returns the rule profile for <paramref name="conformance"/>, or <see langword="false"/>
    /// when no profile is registered yet for that level.
    /// </summary>
    public static bool TryGetProfile(PdfConformance conformance, out IReadOnlyList<IConformanceRule> rules)
    {
        switch (conformance)
        {
            case PdfConformance.PdfA2B:
                rules = PdfA2BRules;
                return true;
            case PdfConformance.PdfA2U:
                rules = PdfA2URules;
                return true;
            case PdfConformance.PdfA2A:
                rules = PdfA2ARules;
                return true;
            case PdfConformance.PdfUA1:
                rules = PdfUA1Rules;
                return true;
            default:
                rules = [];
                return false;
        }
    }
}
