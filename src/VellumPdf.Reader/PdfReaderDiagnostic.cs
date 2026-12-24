// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace VellumPdf.Reader;

/// <summary>
/// How seriously <see cref="PdfDocumentReader.Diagnostics"/> rates one observation.
/// </summary>
public enum PdfReaderDiagnosticSeverity
{
    /// <summary>The reader recovered or normalised something and produced correct output — worth
    /// knowing about, not worth acting on.</summary>
    Info = 0,

    /// <summary>The document deviates from what it declares, and the reader's best-effort reading
    /// of it may not match what the producing application intended.</summary>
    Warning = 1,

    /// <summary>The reader could not make sense of the object at all and gave up on it.</summary>
    Error = 2,
}

/// <summary>
/// A condition the reader noticed while opening or decoding a document — a self-contradictory
/// stream, a filter it does not implement, a cross-reference table it had to repair — surfaced
/// through <see cref="PdfDocumentReader.Diagnostics"/> instead of an exception, so a caller can see
/// what the reader had to work around without every one of those conditions aborting the read.
/// </summary>
/// <remarks>
/// ISO 32000-2 Annex I.2 states the norm this channel exists to satisfy: "Upon the first error
/// that is caused by encountering an unrecognised feature, the PDF processor should notify the
/// user that an error has occurred but that no further errors will be reported. … Processing
/// should continue if possible." Annex I.1 frames the choice behind it: the PDF processor is free
/// "to ignore or inform the user about objects not understood[, and] the decision … is made on a
/// feature-by-feature basis, at the discretion of the PDF processor." Separately, §6.2 puts the
/// conformance obligation on the FILE ("Conforming PDF files shall adhere to all requirements of
/// this document"), not on every reader that opens one, and §6.3.2.1 lets a processor choose which
/// subsets of PDF functionality it supports at all — so nothing in ISO 32000-2 obliges a reader to
/// refuse a document merely because some part of it is malformed, redundant, or unsupported. This
/// channel is where the reader records that it took the best-effort path instead —
/// <see cref="PdfDocumentReader.WasReconstructed"/> is the one precedent for this that already
/// existed as its own boolean before this type did; every new notify-and-continue condition since
/// goes through here instead of growing another one.
/// <para>
/// Numeric values in <see cref="PdfReaderDiagnosticCode"/> are allocated in one hundred-wide block
/// per subsystem — see that enum's own remarks — precisely so a later milestone's codes can append
/// without renumbering an already-shipped one: the value is what a caller persists across the read
/// that produced it, and renumbering it out from under them is a breaking change even while this
/// package is still Preview and its surface can otherwise move freely.
/// </para>
/// </remarks>
public sealed class PdfReaderDiagnostic
{
    /// <summary>The specific condition observed.</summary>
    public PdfReaderDiagnosticCode Code { get; }

    /// <summary>How seriously to take <see cref="Code"/> — looked up from a fixed table keyed on
    /// the code, not chosen per call site, so the same code always reports the same severity.</summary>
    public PdfReaderDiagnosticSeverity Severity { get; }

    /// <summary>
    /// A human-readable description of what was observed. Not a compatibility contract: the
    /// wording may change across releases, so a caller that needs to branch on the condition
    /// should switch on <see cref="Code"/> instead of matching text here.
    /// </summary>
    public string Message { get; }

    /// <summary>The object number the observation concerns, or <see langword="null"/> when it does
    /// not concern one specific indirect object (e.g. a document-wide condition).</summary>
    public int? ObjectNumber { get; }

    /// <summary>The generation of <see cref="ObjectNumber"/>, or <see langword="null"/> when
    /// <see cref="ObjectNumber"/> itself is <see langword="null"/> or the generation was not part
    /// of what triggered the observation. For <see cref="PdfReaderDiagnosticCode.ObjectGenerationMismatch"/>
    /// specifically, this is the generation the REQUEST asked for, not the one the cross-reference
    /// table records for the object — the message names that one.</summary>
    public int? Generation { get; }

    /// <summary>The zero-based page index the observation concerns, or <see langword="null"/> when
    /// it was not made during a per-page walk. Populated by the page-tree walker's own
    /// <see cref="PdfReaderDiagnosticCode.PageAttributeInvalid"/> reports against a LEAF's own
    /// dictionary. A malformed attribute found on an ancestor page-tree node instead reports the
    /// same code once against that node, with <see langword="null"/> here, since no leaf has been
    /// reached yet at that point in the walk. A caller filtering diagnostics by page index alone
    /// misses those and must also look at reports with a null page index. Every other code either
    /// concerns no specific page (a document-wide condition) or is reported before a page index is
    /// known (a page-tree shape problem found while locating the pages in the first place), so it
    /// carries <see langword="null"/> here too.</summary>
    public int? PageIndex { get; }

    internal PdfReaderDiagnostic(
        PdfReaderDiagnosticCode code, string message, int? objectNumber, int? generation, int? pageIndex)
    {
        Code = code;
        Severity = PdfReaderDiagnosticSeverities.Of(code);
        Message = message;
        ObjectNumber = objectNumber;
        Generation = generation;
        PageIndex = pageIndex;
    }

    /// <summary>
    /// Formats as <c>"{Severity} {Code} page {PageIndex} obj {ObjectNumber} {Generation}:
    /// {Message}"</c>, for display and logging — not a parsing contract, so the exact spacing and
    /// segment order may still change across releases. The <c>page</c> segment is omitted when
    /// <see cref="PageIndex"/> is <see langword="null"/>; the <c>obj</c> segment is omitted
    /// entirely when <see cref="ObjectNumber"/> is <see langword="null"/>, and printed without
    /// <c>{Generation}</c> when <see cref="ObjectNumber"/> is set but <see cref="Generation"/> is
    /// not. The two segments are independent — a diagnostic can carry a page with no object, an
    /// object with no page, both, or neither.
    /// </summary>
    public override string ToString()
    {
        var pagePart = PageIndex is null ? string.Empty : $" page {PageIndex}";
        var objectPart = ObjectNumber is null
            ? string.Empty
            : Generation is null
                ? $" obj {ObjectNumber}"
                : $" obj {ObjectNumber} {Generation}";
        return $"{Severity} {Code}{pagePart}{objectPart}: {Message}";
    }
}

/// <summary>
/// Every condition <see cref="PdfDocumentReader"/> can report through
/// <see cref="PdfDocumentReader.Diagnostics"/>. Values are explicit and append-only — never
/// renumbered, since a value is what a caller persists — and allocated in a fixed hundred-wide
/// block per subsystem, so each milestone's own PR appends to its own block without a numbering
/// collision against a lane developed in parallel:
/// <list type="bullet">
/// <item><description><c>1xx</c> — file structure and streams (cross-reference recovery, object
/// resolution, filter decoding).</description></item>
/// <item><description><c>2xx</c> — page tree.</description></item>
/// <item><description><c>3xx</c> — content streams.</description></item>
/// <item><description><c>4xx</c> — fonts and Unicode mapping.</description></item>
/// <item><description><c>5xx</c> — images.</description></item>
/// <item><description><c>6xx</c> — text extraction.</description></item>
/// <item><description><c>9xx</c> — reserved for the channel's own bookkeeping (currently just
/// <see cref="DiagnosticsSuppressed"/>).</description></item>
/// </list>
/// </summary>
public enum PdfReaderDiagnosticCode
{
    // ── 1xx: file structure and streams ────────────────────────────────────────────────────────

    /// <summary>
    /// The cross-reference table was rebuilt by scanning the file (ISO 32000-2 Annex C.4,
    /// informative) instead of read from its own <c>startxref</c> chain. Reported alongside
    /// <see cref="PdfDocumentReader.WasReconstructed"/>, which predates this channel and stays for
    /// source compatibility.
    /// </summary>
    XrefReconstructed = 100,

    /// <summary>
    /// A compressed-object-stream member was dropped from the merged cross-reference table because
    /// its container had no live entry — see
    /// <see cref="PdfDocumentReader.DroppedOrphanedObjectStreamMembers"/>.
    /// </summary>
    OrphanedObjectStreamMembersDropped = 101,

    /// <summary>
    /// Reconstruction (ISO 32000-2 Annex C.4, informative) found what looked like an object-stream
    /// container while scanning the file, but the container could not actually be decoded. The
    /// decode itself happens later, in Phase B's container expansion in
    /// <see cref="PdfDocumentReader"/> — Phase A's scan only located the candidate. Best-effort
    /// recovery: expansion moves on to the next candidate rather than aborting.
    /// </summary>
    ObjectStreamContainerUnreadable = 102,

    /// <summary>
    /// An object's own <c>"N G obj"</c> header names a different object number than the one the
    /// cross-reference table declared for the offset it pointed at. The object resolves to
    /// <see langword="null"/> rather than the header's actual content.
    /// </summary>
    ObjectHeaderMismatch = 103,

    /// <summary>
    /// An indirect reference's generation did not match the cross-reference table's record for
    /// that object number (ISO 32000-2 §7.3.10) — e.g. <c>10 2 R</c> against a table that holds
    /// object 10 at generation 0. The reference resolves to <see langword="null"/>, not the
    /// mismatched generation's content.
    /// </summary>
    ObjectGenerationMismatch = 104,

    /// <summary>
    /// A stream's <c>/Filter</c> entry resolved to the null object. ISO 32000-2 §7.3.9 makes a
    /// null-valued dictionary entry equivalent to the entry being absent, so this is not an error —
    /// the stream is handed back unfiltered, exactly as if <c>/Filter</c> had been omitted.
    /// </summary>
    FilterNull = 105,

    /// <summary>
    /// An element of a <c>/Filter</c> array did not resolve to a name. ISO 32000-2 §7.3.8 Table 5
    /// defines <c>/Filter</c> as "the name, or an array of zero, one or several names, of
    /// filter(s)"; §7.4 defines the cascade those names form. The malformed element is dropped
    /// from the chain rather than applied.
    /// </summary>
    FilterArrayElementNotName = 106,

    /// <summary>
    /// <c>/Filter</c> resolved to something other than a name, an array, or the null object. The
    /// stream is treated as carrying no filter.
    /// </summary>
    FilterValueMalformed = 107,

    /// <summary>
    /// <c>/DecodeParms</c> (or <c>/DP</c>) resolved to something other than a dictionary, an array,
    /// or the null object, or an array element did not resolve to a dictionary. The malformed
    /// entry is treated as supplying no parameters for its filter.
    /// </summary>
    DecodeParmsMalformed = 108,

    /// <summary> No longer raised since 2.3.2 (#98): the TIFF predictor (ISO 32000-2 §7.4.4.4,
    /// predictor value 2) now un-predicts <c>/BitsPerComponent</c> 1, 2, 4, and 16 the same way it
    /// already did 8, so the "these samples are copied through still differenced" condition this
    /// code named cannot occur any more. <c>ApplyPredictor</c> still throws <see
    /// cref="InvalidDataException"/> for any <c>/BitsPerComponent</c> outside {1, 2, 4, 8, 16} (an
    /// existing check, unrelated to this code). Kept, not removed: values in this enum are
    /// append-only, and a caller may still hold a persisted report carrying it from a read made
    /// before #98.
    /// </summary>
    UnsupportedPredictor = 109,

    /// <summary>
    /// A stream declared a <c>/Filter</c> name this library does not implement. Decoding that
    /// stream throws rather than returning partial or incorrect output.
    /// </summary>
    UnknownFilter = 110,

    /// <summary>
    /// A stream's decoded size exceeded <see cref="PdfReaderOptions.MaxDecodedStreamBytes"/>.
    /// Decoding that stream throws rather than returning a truncated result.
    /// </summary>
    DecodedStreamLimitExceeded = 111,

    // ── 2xx: page tree ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The document has no usable page tree: the catalog's <c>/Pages</c> entry is absent, does not
    /// resolve to a dictionary, or that dictionary has no usable <c>/Kids</c> array (ISO 32000-2
    /// §7.7.2, §7.7.3.2). <see cref="PdfDocumentReader.PageCount"/> is 0 rather than the walk
    /// throwing, but unlike a truncated walk this is a total loss, not a partial one (there is no
    /// "less" to continue with), so it reports at <see cref="PdfReaderDiagnosticSeverity.Error"/>,
    /// the same severity a stream the reader abandons outright already uses.
    /// </summary>
    PageTreeMissing = 200,

    /// <summary>
    /// The same object number, the one a chain of indirect references ultimately resolves to
    /// rather than any single reference along the way, was reached twice while walking the page
    /// tree: as a page-tree node, a page object, or a <c>/Kids</c> array reached through an
    /// indirect reference, in any combination. ISO 32000-2 §7.7.3.2 forbids multiple indirect
    /// references to the same page tree node, and §7.7.3.3 forbids multiple indirect references
    /// to the same page object; both describe <c>/Kids</c> as a tree rather than a graph, so this
    /// is always a shape violation, whether it forms a genuine ancestor cycle, a redundant sibling
    /// reference, or two nodes sharing one <c>/Kids</c> array object; either way the repeat is
    /// skipped and the walk continues.
    /// </summary>
    PageTreeCycle = 201,

    /// <summary>
    /// The page tree nested deeper than <c>PageTreeWalker.MaxDepth</c> (256) levels. The walk stops
    /// descending into the subtree past that depth (its pages are not found) while siblings
    /// already queued elsewhere in the walk continue normally. Only the FIRST occurrence in a walk
    /// is retained past <see cref="PdfReaderOptions.MaxDiagnostics"/> (see that option's own doc);
    /// a later occurrence against a different node is an ordinary report and can still be dropped
    /// once the cap is reached.
    /// </summary>
    PageTreeDepthExceeded = 202,

    /// <summary>
    /// The page tree contains more than <c>PageTreeWalker.MaxLeaves</c> (100,000) page leaves. The
    /// walk stops entirely at that point; pages found up to the cap are still returned. Reported at
    /// most once per walk (the walk stops immediately after), so it is retained past
    /// <see cref="PdfReaderOptions.MaxDiagnostics"/> rather than risk going silent on exactly the
    /// document where a caller most needs to know the page list is incomplete.
    /// </summary>
    PageTreeLeafLimitExceeded = 203,

    /// <summary>
    /// An element of a <c>/Kids</c> array did not resolve to a dictionary: a name, a number, an
    /// array, or a dangling indirect reference, none of which ISO 32000-2 §7.7.3.2 permits as a
    /// page-tree node or page object. The element is skipped.
    /// </summary>
    PageTreeKidNotDictionary = 204,

    /// <summary>
    /// A page's <c>/MediaBox</c>, <c>/CropBox</c>, or <c>/Rotate</c>, its own or the value it
    /// would otherwise inherit (ISO 32000-2 §7.7.3.4), failed one of these:
    /// <list type="bullet">
    /// <item><description><c>/MediaBox</c> or <c>/CropBox</c> did not resolve to the shape a
    /// rectangle requires under §7.9.5 (a 4-element numeric array).</description></item>
    /// <item><description><c>/Rotate</c> did not resolve to a number at all (Table 31 types the
    /// entry as integer), or resolved to one that is not a multiple of 90, the rule §7.7.3.3
    /// Table 31 also sets for it.</description></item>
    /// <item><description><c>/MediaBox</c> specifically was absent everywhere in the chain even
    /// though Table 31 makes it Required.</description></item>
    /// <item><description>A resolved <c>/CropBox</c> shares no overlap at all with
    /// <c>/MediaBox</c> (ISO 32000-2 §14.11.2.1).</description></item>
    /// </list>
    /// <see cref="PdfReaderDiagnostic.Message"/> names which key and which condition. The reader
    /// substitutes a default (US Letter for a missing or malformed <c>/MediaBox</c>, the page's
    /// own <see cref="PdfReadPage.MediaBox"/> for a malformed or non-overlapping <c>/CropBox</c>,
    /// 0 for <c>/Rotate</c>) rather than leaving the attribute unset.
    /// </summary>
    PageAttributeInvalid = 205,

    /// <summary>
    /// A dictionary reached through <c>/Kids</c>, or the root named by the catalog's own
    /// <c>/Pages</c> entry, failed one of these shape rules (ISO 32000-2 §7.7.3.2 Table 30,
    /// §7.7.3.3 Table 31):
    /// <list type="bullet">
    /// <item><description>A <c>/Type /Pages</c> node has no usable <c>/Kids</c> of its own. It
    /// still counts as a node and contributes no children.</description></item>
    /// <item><description>A node (typed <c>/Pages</c> or untyped) also carries a
    /// <c>/Contents</c> entry: a Table 31 page-object key with no row in Table 30's node listing
    /// and, per §7.7.3.4, no inheritance path to any descendant either, so it describes nothing
    /// on a node, not a conformance violation on its own, just a meaningless entry the reader
    /// flags. It still counts as a node, and the content is never treated as a
    /// page.</description></item>
    /// <item><description>A <c>/Type /Page</c> object also carries a <c>/Kids</c> array. It is
    /// still used as a leaf, and the <c>/Kids</c> array is ignored.</description></item>
    /// <item><description>A <c>/Type</c> names neither a node nor a page object. It is skipped
    /// outright: neither a node nor a page.</description></item>
    /// </list>
    /// Only the stray-<c>/Contents</c> case applies to the root: the other three all fire inside
    /// <c>PageTreeWalker.ClassifyNode</c>, which classifies a dictionary reached through someone
    /// else's <c>/Kids</c>, a method the root never runs, since nothing points at it through
    /// <c>/Kids</c> in the first place. The root does share <c>ClassifyNode</c>'s own
    /// <c>/Type</c>-driven half, <c>PageTreeWalker.ClassifyByType</c> (both call it, so
    /// <c>/Type /Template</c> is skipped and an untyped dictionary falls back to its <c>/Kids</c>
    /// shape the same way at the root as anywhere else); the root's own stray-<c>/Contents</c>
    /// check runs separately, right after that shared classification, rather than inside
    /// <c>ClassifyNode</c>. A root whose own <c>/Type</c> does not classify it as a node at all
    /// never reaches that check and reports <see cref="PageTreeMissing"/> on its own instead; a
    /// root that DOES classify as a node but has no usable <c>/Kids</c> also reports
    /// <see cref="PageTreeMissing"/>, separately and not exclusively, since a stray
    /// <c>/Contents</c> on that same root can still fire this code alongside it.
    /// </summary>
    PageTreeNodeMalformed = 206,

    /// <summary>
    /// The walk examined more than <c>PageTreeWalker.MaxKidsExamined</c> (1,000,000) <c>/Kids</c>
    /// array elements in total. <see cref="PageTreeDepthExceeded"/> and
    /// <see cref="PageTreeLeafLimitExceeded"/> each bound one dimension of the tree; this bounds the
    /// walk's total work directly, since a branching factor of two or more makes the work a depth
    /// cap alone permits grow exponentially rather than linearly. The walk stops entirely at that
    /// point; pages found up to the cap are still returned. Reported at most once per walk for the
    /// same reason as <see cref="PageTreeLeafLimitExceeded"/>, and retained past
    /// <see cref="PdfReaderOptions.MaxDiagnostics"/> for the same reason too.
    /// </summary>
    PageTreeNodeLimitExceeded = 207,

    // ── 3xx: content streams ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The content-stream interpreter (ISO 32000-2 §7.8.2) hit an <see cref="InvalidDataException"/>
    /// from the lexer or object parser partway through a page's content, or a member of the page's
    /// <c>/Contents</c> array (§7.7.3.3 Table 31) did not resolve to a usable stream at all: a
    /// non-stream element, a reference that fails to resolve, or a stream whose filter chain could
    /// not be decoded (including one carrying an image filter, which this interpreter never
    /// attempts to decode as content). Operators already reported to the caller's visitor before
    /// the failure are kept either way, but the two cases end a different amount of the page's
    /// content (#402 round 3): an element that fails to resolve or decode is skipped, and
    /// interpretation resumes with the NEXT stream in a multi-stream <c>/Contents</c> array, since
    /// every element still contributes its own decoded bytes to one buffer built from the whole
    /// array before interpretation of any of it begins. A lexer or parser failure happens INSIDE
    /// that already-concatenated buffer, so it ends interpretation for the rest of the page's
    /// content outright, later <c>/Contents</c> array elements included, not merely the one
    /// stream the failure happened to fall in.
    /// <para>
    /// Two further cases report this same code but concern neither a <c>/Contents</c> element nor
    /// the page's own concatenated buffer (#402 round 4): a Form XObject's own content stream
    /// (§8.10) failing to decode, reported against that form's own object number and skipping only
    /// that one <c>Do</c> invocation's descent, the rest of the page's content (and any sibling
    /// invocation of the same form) unaffected; and an <see cref="InvalidDataException"/> reaching
    /// <c>ContentInterpreter.Run</c>'s own outer catch from a malformed indirect-reference chain met
    /// while resolving a resource, XObject, or nested Form XObject, which ends interpretation of the
    /// whole page (nothing narrower than the page itself is available to resume from at that point).
    /// </para>
    /// <para>
    /// A third case (#98) reports it against an annotation appearance stream's own object number:
    /// <c>ContentInterpreter.RunFormXObject</c> carries the same outer catch as <c>Run</c>, since
    /// it runs after <c>Run</c> has already returned for the page's own content and needs its own
    /// guard against the identical malformed-reference failure. Only that one appearance stream's
    /// interpretation ends; the annotation walk itself continues with the next one (see <see
    /// cref="AnnotationAppearanceUnusable"/> for the resolution failures the walk itself catches).
    /// </para>
    /// </summary>
    ContentStreamLexError = 300,

    /// <summary>
    /// A content-stream keyword token is not one of the 73 operators ISO 32000-2 Annex A Table A.1
    /// lists, and it did not appear inside a <c>BX</c>/<c>EX</c> compatibility section (§7.8.2). ISO
    /// 32000-2 says "an error shall occur" for this case outside such a section; this reader instead
    /// reports it and continues, the same notify-and-continue choice every other diagnostic in this
    /// channel makes. Reported at most once per page, because the sink's dedupe key is
    /// (code, object, page) and this report carries no object number: a second distinct
    /// unrecognised name on the same page is deduped away rather than reported. Silent inside a
    /// compatibility section, per Table 33's own text: "Unrecognised operators ... shall be ignored
    /// without error."
    /// </summary>
    UnknownOperator = 301,

    /// <summary>
    /// A content stream's operand-stack discipline broke down in one of several ways this interpreter
    /// groups under one code rather than one each, since every case has the same remedy: drop the
    /// offending operator (or, for an unbalanced <c>Q</c>/<c>EMC</c>, drop the pop) and keep
    /// interpreting. Every case here is producer-side except a numeric literal whose value exceeds
    /// this reader's own <see cref="long"/> or <see cref="double"/> range, which is reported here,
    /// rather than as <see cref="ContentLimitExceeded"/>, because what gets dropped is the operand
    /// itself, not an operator or a push; see <see cref="ContentLimitExceeded"/> for the cases that
    /// are this reader's own processing ceiling instead. Covers: a number token that does not parse,
    /// is not finite, or carries a second sign character (<c>--5</c>, <c>-+5</c>: §7.3.3 allows only
    /// "an optional sign"), a dictionary operand on an operator other than <c>BDC</c>/<c>DP</c>
    /// (§7.8.2: "Dictionaries shall be permitted as operands only by certain specific operators"), a
    /// known operator invoked with the wrong operand count for its own arity (Annex A Table A.1), an
    /// operand of the wrong type where the arity is otherwise right: a <c>TJ</c> whose single operand
    /// is not an array (§9.4.3); a non-numeric operand to <c>cm</c>, <c>Tc</c>, <c>Tw</c>, <c>Tz</c>,
    /// <c>TL</c>, <c>Tf</c>'s second, <c>Tr</c>, <c>Ts</c>, <c>Td</c>, <c>TD</c>, or <c>Tm</c>; a
    /// non-name operand to <c>Tf</c>'s first, to <c>Do</c>, or to
    /// <c>gs</c>/<c>cs</c>/<c>CS</c>/<c>sh</c> (this reader reads that operand for its own resource
    /// lookup, the same reason <c>Do</c>'s own name operand is checked); a non-string operand to
    /// <c>'</c>, or a non-numeric first or second or non-string third operand to <c>"</c> (Table 107)
    /// (#402 rounds 3 and 4; every operator this interpreter recognises but does not name above only
    /// forwards its own operands to the visitor untouched, so their operand types are the visitor's to
    /// type-check, not this interpreter's); a <c>Do</c> that occurred inside a text object (§8.2
    /// Figure 9 admits no operator of Table 50's XObjects category there), an unbalanced <c>Q</c> with
    /// no matching <c>q</c> on the graphics-state stack, or an unbalanced <c>EMC</c> with no matching
    /// <c>BMC</c>/<c>BDC</c> (§14.6.1). An unbalanced <c>q</c> still open at the end of a content
    /// stream is not reported: nothing downstream of this interpreter needs the graphics state
    /// restored past the last operator it saw.
    /// </summary>
    OperandStackMalformed = 302,

    /// <summary>
    /// A Form XObject <c>Do</c> (ISO 32000-2 §8.10) recursed past
    /// <see cref="PdfReaderOptions.MaxFormXObjectDepth"/> levels deep. Descent into that subtree
    /// stops; the <c>Do</c> operator itself is still reported to the caller's visitor, only the
    /// recursive walk into the form's own content is skipped.
    /// </summary>
    FormXObjectDepthExceeded = 303,

    /// <summary>
    /// A Form XObject's own content, directly or through a chain of nested <c>Do</c> invocations,
    /// draws itself again: the same indirect object number already open on the interpreter's own
    /// recursion stack (ISO 32000-2 §8.10 describes no cycle of this kind as legal; a form's content
    /// is ordinary content that may invoke any XObject, so nothing in the format itself prevents a
    /// producer from writing one). Reported once per cycle found; the recursive invocation that
    /// would close the cycle is skipped rather than recursing forever.
    /// </summary>
    FormXObjectCycle = 304,

    /// <summary>
    /// A single page invoked Form XObjects (<c>Do</c> invocations that reached the form, counted
    /// across the whole page, not per subtree, and including one whose content then failed to
    /// decode or was skipped for the run's own content budget (#402 round 3)) more than 4096
    /// times. ISO 32000-2 places no limit of its own on how deeply or how often a page may invoke
    /// <c>Do</c> (§8.10); this cap is this reader's own bound against a wide, shallow invocation
    /// graph a depth cap alone would not catch. Descent into any further form stops for the rest of
    /// the page; operators already reported before the budget was reached are kept, and
    /// interpretation of the page's own (non-form) content continues past the point where the
    /// budget was hit. Reported through <c>DiagnosticSink.ReportRetained</c>: a condition that ends
    /// the page's own form recursion for good is worth surfacing even once
    /// <see cref="PdfReaderOptions.MaxDiagnostics"/> is spent on earlier, unrelated conditions.
    /// </summary>
    FormXObjectBudgetExceeded = 305,

    /// <summary>
    /// A <c>Do</c>, <c>gs</c>, <c>Tf</c>, <c>cs</c>/<c>CS</c>, or <c>sh</c> operator, or an inline
    /// image's <c>/CS</c> (<c>/ColorSpace</c>) entry, named a resource absent from the applicable
    /// <c>/Resources</c> subdictionary (ISO 32000-2 §7.8.3): the page's own, or, inside a Form
    /// XObject, that form's own <c>/Resources</c> falling back to its parent's when absent
    /// (§8.10.2). Also covers <c>Do</c> naming an <c>/XObject</c> entry that IS present but is not
    /// a usable XObject stream (#402 round 3): not an indirect reference, does not resolve to a
    /// stream, or resolves to one whose <c>/Subtype</c> is missing, is not a name, or names neither
    /// <c>/Form</c> nor <c>/Image</c> (Table 86). The operator is still reported to the caller's
    /// visitor either way; only the interpreter's own attempt to resolve or use the name failed.
    /// </summary>
    ResourceMissing = 306,

    /// <summary>
    /// An inline image (ISO 32000-2 §8.9.7) could not be delimited, one of its dictionary entries
    /// was itself invalid, or this run's own resync-probe budget ran out before a candidate
    /// <c>EI</c> could be confirmed (#402 round 3; see <c>ContentInterpreter.ProbeOnce</c>): a
    /// filter this interpreter never applies to inline image data (<c>JBIG2Decode</c>,
    /// <c>JPXDecode</c>, or <c>Crypt</c>: §8.9.7 itself excludes all three from inline-image use),
    /// a missing <c>ID</c> or <c>EI</c> operator, an <c>ID</c> that data follows without white space
    /// where neither <c>ASCIIHexDecode</c> nor <c>ASCII85Decode</c> is one of the filters, a missing, non-integer, or non-positive <c>/W</c>
    /// or <c>/H</c>, a missing <c>/BPC</c> or one whose value is not 1, 2, 4, or 8 (or, from PDF
    /// 1.5, 16) where the image's shape requires one to compute the data length (Table 87 types
    /// <c>/W</c> and <c>/H</c> as integer and restricts <c>/BPC</c>'s own value to that fixed set;
    /// "positive" for <c>/W</c>/<c>/H</c> is this reader's own requirement, not the table's own
    /// wording), a dictionary value that is an indirect reference, which §7.8.2 does not permit in
    /// a content stream (that entry is ignored; a reference nested inside an array or dictionary
    /// value is not examined), an <c>/L</c> present but not an integer, or negative (§8.9.7, Table
    /// 91; PDF 2.0), an <c>/L</c> naming a length past the end of the stream (a computed length
    /// that overruns the stream instead falls back to the <c>EI</c> scan below with no report of
    /// its own), a computed length (from <c>/L</c> or from the image's own shape) that does not
    /// land on the following <c>EI</c> operator, in which case this reader retries the <c>EI</c>
    /// scan before giving up, or the resync probe spending its whole per-run byte budget before it
    /// could confirm a candidate <c>EI</c>, in which case that candidate is accepted unverified
    /// rather than left unresolved. The inline-image callback is raised whenever the image was
    /// delimited AND its filter chain is one this reader accepts on an inline image, including
    /// after an <c>/L</c>-past-the-end or did-not-land-on-<c>EI</c> recovery, or a
    /// probe-budget-exhausted acceptance (#402 round 4: a disallowed filter delimits the image just
    /// as successfully as an accepted one, so "was delimited" alone is not what decides whether the
    /// callback fires). A disallowed filter (<c>JBIG2Decode</c>, <c>JPXDecode</c>, or <c>Crypt</c>)
    /// still delimits the image, so interpretation of the rest of the content stream continues past
    /// its <c>EI</c>, but skips the callback for that image; when the image could not be delimited
    /// at all (no <c>ID</c>, no <c>EI</c>) interpretation of that stream stops there instead, since
    /// nothing past that point can be resynchronised reliably.
    /// Reported at most once per content stream (the page's own content, or one Form XObject) per
    /// page: the sink's dedupe key is (code, object, page), and every image on one content stream
    /// reports against that stream's own object number (or, for the page's own top-level content
    /// specifically, <see langword="null"/>), so a second report of this code against the same
    /// content stream, whether from another image or from a second malformation of the same one,
    /// is not listed separately, but the same page's own content and each Form XObject it draws
    /// dedupe independently, since each carries a distinct object number here: a page invoking two
    /// forms that each carry their own malformed inline image lists two reports (#402 round 4).
    /// </summary>
    InlineImageMalformed = 307,

    /// <summary>
    /// This run's combined decoded-content budget, 64 MiB shared across the page's own
    /// <c>/Contents</c> (ISO 32000-2 §7.7.3.3 Table 31) and every Form XObject it draws (§8.10), was
    /// exceeded. <c>/Contents</c> is concatenated across every stream in its array with a newline
    /// inserted between streams so a token is never glued across a stream boundary; a Form XObject
    /// is counted again on every invocation, not once per distinct form object, since the
    /// interpretation work a repeatedly-drawn form costs scales with invocations, not with how many
    /// distinct form objects a page names. Interpretation proceeds up to the point the budget ran
    /// out and stops there; operators reported before that point are kept. Reported through
    /// <c>DiagnosticSink.ReportRetained</c>, and at most once per run: the truncation this reports
    /// also drives the run's own remaining budget to exactly zero, so no later stream in the same
    /// run can trigger a second report.
    /// </summary>
    ContentStreamTooLarge = 308,

    /// <summary>
    /// A content stream hit one of this reader's own processing ceilings rather than being
    /// malformed by its producer: more than 64 operands accumulated before an operator (§7.8.2
    /// gives an operator's own operand count no declared bound of its own), an array or dictionary
    /// operand (a <c>TJ</c> array, §9.4.3, being the usual one) carrying more than 8192 tokens
    /// counted at every nesting depth, more than 64 nested <c>q</c> saves, marked-content nesting
    /// (§14.6.1) past the same 64-deep cap, an inline image dictionary (§8.9.7) value that is an
    /// array or dictionary carrying more than 8192 tokens by that same count, or an inline image
    /// dictionary carrying more than 64 key-value pairs. Split out from
    /// <see cref="OperandStackMalformed"/> (#402) so a caller can tell "this file hit a limit of
    /// this reader" apart from "this file is malformed", a distinction the two codes sharing one
    /// value made impossible to draw.
    /// <para>
    /// Recovery differs by which ceiling fired. For the operand-count, composite-token, and depth
    /// ceilings, the offending operator, or push, is dropped and interpretation continues, the
    /// same recovery <see cref="OperandStackMalformed"/> uses. For the two inline-image ceilings,
    /// the image itself is dropped and interpretation of that content stream (the page's content,
    /// or the one Form XObject being drawn) ends there instead, the way
    /// <see cref="InlineImageMalformed"/> ends it when an image cannot be delimited at all: the
    /// drop happens before the image's data has been delimited, so nothing past that point can be
    /// resynchronised reliably either. A <c>q</c>, <c>BMC</c>, or <c>BDC</c> dropped for any
    /// ceiling other than the two inline-image ones still consumes its matching <c>Q</c> or
    /// <c>EMC</c> silently, so a conformant file is not also charged an
    /// <see cref="OperandStackMalformed"/> for this reader's own ceiling.
    /// </para>
    /// <para>
    /// The inline image dictionary's 64-pair cap rejects nothing §8.9.7 itself requires: §8.9.7
    /// says entries other than the ones Table 91 lists "shall be ignored" and sets no count, so a
    /// dictionary of 65 ignorable entries is not, by that clause, non-conformant. A dictionary
    /// that uses only the keys Table 91 defines, under their full names or the abbreviations the
    /// same table gives them, has at most 21 pairs, and Table 92 adds abbreviations for values
    /// (colour spaces and filters), not further keys. The cap exists to bound how much work a
    /// hostile dictionary can make this reader do per pair, not to reject a legal one.
    /// </para>
    /// </summary>
    ContentLimitExceeded = 309,

    /// <summary>
    /// A <c>gs</c>-invoked graphics state parameter dictionary's own <c>/Font</c> array (ISO
    /// 32000-2 §8.4.5 Table 57) did not match the shape Table 57 requires: its first element is
    /// neither an indirect reference to a font dictionary nor a direct font dictionary (the entry
    /// is ignored; whatever font <c>Tf</c>, or an earlier conforming <c>gs</c>, already bound stays
    /// in effect), or it IS a direct font dictionary, which Table 57's own text requires to be an
    /// indirect reference instead (accepted anyway and used as the font: a direct font dictionary
    /// resolves the same way an indirect one does, so rejecting it would trade a working binding
    /// for an unresolvable one over a wording technicality). Split out from
    /// <see cref="OperandStackMalformed"/> into its own code (#417 round 5) because that code's
    /// sink dedupes on <c>(code, object, page)</c>: an unbalanced <c>Q</c> or any of that code's
    /// other, unrelated cases reported first on the same page silently absorbed this one, so a
    /// document that mixed the two defects never reported the font problem at all.
    /// <para>
    /// The object this reports against is the ExtGState dictionary itself (its indirect reference,
    /// when it has one), not the content stream that names it via <c>gs</c> (#417 round 8): two
    /// content streams share one object number apiece, so keying on the stream instead would
    /// collapse two DIFFERENT malformed ExtGStates named from the same stream into a single
    /// report, and when the two arms above disagree, the survivor's message then asserts an
    /// outcome that is false for whichever one it ate. A direct (non-indirect-reference) ExtGState
    /// dictionary has no object number of its own, so two DIFFERENT direct ExtGState dictionaries
    /// on the SAME page still collapse into one report the same way <see
    /// cref="FontTypeUnsupported"/> (405) collapses two direct font dictionaries; an indirect
    /// reference does not share this gap.
    /// </para>
    /// </summary>
    ExtGStateFontMalformed = 310,

    // ── 4xx: fonts and Unicode mapping ──────────────────────────────────────────────────────────

    /// <summary>
    /// A simple font's resource dictionary was not a dictionary at all, had no usable
    /// <c>/BaseFont</c>, named a <c>/Subtype</c> this reader knows nothing about (not
    /// <c>/Type0</c> or <c>/Type3</c>, which are silent until this reader gains readers for them),
    /// or the reader could not resolve the font dictionary or one of its entries because building
    /// it hit this reader's own indirect-object resolution depth limit. ISO 32000-2 §9.6.2.1
    /// Table 109 makes <c>/Type</c>, <c>/Subtype</c> and <c>/BaseFont</c> all required entries of
    /// a font dictionary. Reported once per font.
    /// </summary>
    FontUnreadable = 400,

    /// <summary>
    /// A simple font's <c>/Encoding</c> (ISO 32000-2 §9.6.5) was neither a known encoding name nor
    /// an encoding dictionary, its <c>/BaseEncoding</c> named an encoding this reader does not
    /// know or was itself an unresolved indirect reference, its <c>/Differences</c> was present
    /// but not an array, or a <c>/Differences</c> element was out of range, named a glyph longer
    /// than this reader's own name-length bound, was of a type §9.6.5.1 does not permit there
    /// (only integers and names), or was an indirect reference, which §7.3.10 permits but this
    /// reader does not follow inside the array. Every element condition except the over-long name
    /// stops the array from being applied any further. Reported once per font.
    /// </summary>
    FontEncodingMalformed = 401,

    /// <summary>
    /// A simple font's <c>/FirstChar</c>, <c>/LastChar</c>, or <c>/Widths</c> (ISO 32000-2 Table
    /// 109) was missing, mistyped, holding a non-number element, out of range, or shorter than
    /// <c>LastChar - FirstChar + 1</c> requires, or the font had no <c>/Widths</c> at all and is
    /// not one of the standard 14 fonts (§9.6.2.1). A malformed <c>/Widths</c> is not repaired
    /// from the standard 14 font's own AFM metrics even when the font is one of them; every code
    /// keeps <c>MissingWidth</c>. Reported once per font.
    /// </summary>
    FontWidthsMalformed = 402,

    /// <summary>
    /// No code in this font has a route to Unicode: it names no <c>/ToUnicode</c> stream, and no
    /// glyph name its encoding assigns is one the Adobe Glyph List, or the ZapfDingbats glyph
    /// list, maps (§9.10.2). Reported once per font.
    /// </summary>
    FontNoUnicodeRoute = 403,

    /// <summary>
    /// A glyph was decoded whose character code has no Unicode mapping, while at least one other
    /// code in the same font does. Reported once per font, on the first such glyph decoded. Not
    /// reported while the font names a <c>/ToUnicode</c> stream this reader does not parse yet,
    /// since that stream may map the code (§9.10.2 gives it priority over the glyph-name route).
    /// </summary>
    UnmappedGlyphs = 404,

    /// <summary>
    /// A <c>/Font</c> resource's <c>/Subtype</c> is <c>/Type0</c> or <c>/Type3</c>: this reader
    /// decodes simple fonts only (Type1, MMType1, TrueType) as of #98, so text shown through a font
    /// of either type produces no characters and no advance, distinct from <see
    /// cref="FontUnreadable"/> (400), which means the font dictionary itself is broken rather than
    /// merely of a type this reader cannot decode yet. Reported once per font PER PAGE, not once
    /// per font overall: the dedupe key <c>DiagnosticSink</c> reports through is <c>(code, object
    /// number, page index)</c>, so the same font used on two pages is reported once on each. A
    /// direct (non-indirect-reference) font dictionary has no object number of its own, so two
    /// DIFFERENT direct font dictionaries on the SAME page both dedupe on <see
    /// langword="null"/> and collapse into a single report, undercounting how many actually
    /// unsupported fonts that page uses; an indirect reference does not share this gap. Reported
    /// from <c>PdfDocumentReader.GetFontReader</c> rather than the text-extraction visitor: only
    /// <c>GetFontReader</c> can tell "unsupported type" apart from "already reported unreadable"
    /// without asking the visitor to reimplement that distinction.
    /// </summary>
    FontTypeUnsupported = 405,

    // ── 5xx: images ─────────────────────────────────────────────────────────────────────────────

    /// <summary> An image dictionary's own required entries (ISO 32000-2 Table 87) were missing or
    /// invalid: <c>/Width</c> or <c>/Height</c> absent, non-integer, or outside 1..<see
    /// cref="int.MaxValue"/> (the image is skipped); <c>/BitsPerComponent</c> absent, non-integer,
    /// or outside {1, 2, 4, 8, 16} on a <c>Raw</c>-encoded image whose filter chain does not end in
    /// <c>RunLengthDecode</c> (skipped; a <c>CCITTFaxDecode</c>, <c>JBIG2Decode</c>, or
    /// <c>DCTDecode</c> image, or a <c>RunLengthDecode</c>-terminated chain, instead keeps the
    /// fixed depth Table 87 gives it regardless of what the dictionary says, reported through <see
    /// cref="ImageBitsPerComponentOverridden"/>); an <c>/ImageMask true</c> image also
    /// carrying <c>/ColorSpace</c> or <c>/Mask</c>, neither of which Table 87 permits on a mask
    /// (both ignored, the mask itself kept); a <c>/DecodeParms /BitsPerComponent</c> that disagrees
    /// with the image dictionary's own value (the dictionary's value wins); a malformed CCITT
    /// parameter (Table 11's own default is used instead); a <c>/DecodeParms /ColorTransform</c>
    /// outside {0, 1} (Table 13 permits only those two; treated as absent); an <c>/SMaskInData</c>
    /// outside {0, 1, 2} on a <c>JPXDecode</c> image (Table 87; treated as 0); or an
    /// <c>/SMaskInData</c> present on any other encoding (Table 87 scopes the entry to
    /// <c>JPXDecode</c> images and calls it meaningless otherwise; ignored). <see
    /// cref="PdfReaderDiagnostic.Message"/> names which.
    /// </summary>
    ImageDictionaryInvalid = 500,

    /// <summary> An image's <c>/ColorSpace</c> could not be turned into a usable colour space:
    /// absent where Table 87 requires it, <c>/Pattern</c> (Table 88 marks Pattern
    /// "Not permitted with images"), a name that resolves to nothing this reader understands, or a
    /// malformed Indexed, ICCBased, or DeviceN space (§8.6.6.3, §8.6.5, §8.6.6.5). A
    /// <c>Raw</c>-encoded image is skipped, since its sample buffer cannot be laid out without a
    /// component count; a passthrough image (DCT, JPX, JBIG2, CCITT) is kept with its colour space
    /// exposed as <see langword="null"/>, since its payload is still verbatim and useful without
    /// one.
    /// </summary>
    ImageColorSpaceUnsupported = 501,

    /// <summary> An image's <c>/Decode</c> array (ISO 32000-2 §8.9.5.2) was not an array of numbers
    /// whose length is exactly twice the colour space's component count (or, for an image mask,
    /// exactly two, per Table 87's <c>Decode</c> row and §8.9.6.2; or, for an Indexed space,
    /// exactly two, per Table 88). Exposed as <see langword="null"/> rather than
    /// applied either way: this reader never applies a <c>/Decode</c> array to the samples it
    /// returns.
    /// </summary>
    ImageDecodeArrayInvalid = 502,

    /// <summary>
    /// An image's <c>/SMask</c> or <c>/Mask</c> could not be used as documented there: an
    /// <c>/SMask</c> whose own <c>/ColorSpace</c> is not DeviceGray (Table 143 requires it), a
    /// <c>/Mask</c> stream without <c>/ImageMask true</c> (§8.9.6.3 requires the mask stream to be
    /// an image mask), a mask carrying its own <c>/Mask</c> or <c>/SMask</c> (Table 143 requires
    /// both absent on a soft mask; this reader does not chain masks a second level regardless), or
    /// <c>/SMaskInData</c> non-zero beside a present <c>/SMask</c> (Table 87: "If this entry has a
    /// non-zero value, SMask shall not be specified"). The offending entry is dropped; the parent
    /// image is kept.
    /// </summary>
    ImageMaskInvalid = 503,

    /// <summary>
    /// A <c>Raw</c>-encoded image's decoded sample buffer was shorter than
    /// <c>rowBytes * Height</c> (ISO 32000-2 §8.9.3). The image is kept with the short buffer,
    /// unpadded: this reader does not invent trailing sample bytes a producer never wrote, and
    /// its <c>CanEncodePng</c> is false, since a PNG encoder would read past the buffer's end.
    /// </summary>
    ImageSampleDataShort = 504,

    /// <summary>
    /// Table 87's own filter rule, or <c>/ImageMask true</c>, forced an image's effective
    /// <c>/BitsPerComponent</c> to a value other than the one the dictionary states, or supplied
    /// one where the dictionary carried none at all (missing, non-integer, or outside
    /// {1, 2, 4, 8, 16}): a <c>CCITTFaxDecode</c> or <c>JBIG2Decode</c> image is always 1-bit; a
    /// <c>DCTDecode</c> image, or one whose last filter is <c>RunLengthDecode</c>, is always 8-bit;
    /// an image mask is always 1-bit. Reported at most once per image, before anything is sized
    /// from the corrected depth.
    /// </summary>
    ImageBitsPerComponentOverridden = 505,

    /// <summary>
    /// A <c>JPXDecode</c> image's payload did not begin with the ISO/IEC 15444-1 JP2 signature box.
    /// ISO 32000-2 §7.4.9 requires "a full JPX file structure", so a bare codestream (starting
    /// <c>FF 4F FF 51</c>, SOC then SIZ) is non-conforming rather than an alternative shape this
    /// reader treats as equally valid; it is still returned, as <c>.j2k</c>. A payload matching
    /// neither shape is also returned, as <c>.jp2</c>, on the same basis. Informational: the bytes
    /// are exposed unchanged either way, so nothing about extraction failed.
    /// </summary>
    ImageJpxSignatureUnrecognised = 506,

    /// <summary> One image's own decoded size (<c>rowBytes * Height</c> for a <c>Raw</c> image, or
    /// the stored body length for a passthrough one) exceeded <see
    /// cref="PdfReaderOptions.MaxDecodedStreamBytes"/>. That image is skipped before any decode is
    /// attempted; later images in the same call are unaffected. Carries the image's own object
    /// number, unlike <see cref="ImageExtractionBudgetExhausted"/> and <see
    /// cref="ImageOccurrenceLimitExceeded"/> below, which are call-wide.
    /// </summary>
    ImageLimitExceeded = 507,

    /// <summary>
    /// An image's filter chain could not be decoded: a filter this reader does not implement threw,
    /// or a decode bound (a decompression-bomb cap, an invalid predictor parameter) was hit. The
    /// underlying condition already carries its own <c>1xx</c> code through the same diagnostics
    /// channel; this code says only that the image itself could not be extracted as a result. The
    /// image is skipped.
    /// </summary>
    ImageDataUnreadable = 508,

    /// <summary> An annotation's appearance stream (ISO 32000-2 §12.5.5, Table 170) could not be
    /// walked for images: the page's <c>/Annots</c> is not an array; an element is not a
    /// dictionary; an <c>/AP /N</c> entry is neither a stream nor a dictionary of appearance
    /// states; an appearance stream's own <c>/Subtype</c> is <c>/Image</c> rather than <c>/Form</c>
    /// (an absent <c>/Subtype</c> is treated as a form by this reader, not a case §12.5.5 itself
    /// addresses); an object <c>/Annots</c>, an annotation, or an appearance stream references
    /// could not be resolved at all (a malformed indirect-reference chain); or one of this reader's
    /// own per-page bounds on <c>/Annots</c> elements, appearance-state sub-dictionary entries, or
    /// distinct appearance streams was reached. Reported at most once per page.
    /// </summary>
    AnnotationAppearanceUnusable = 509,

    /// <summary>
    /// The sum of every buffer one <c>ExtractImages</c> call holds (sample buffers, passthrough
    /// payloads, ICC profiles, palettes, JBIG2 globals, inline-image copies) reached
    /// <see cref="PdfReaderOptions.MaxDecodedStreamBytes"/>. Reported once per call through
    /// <c>DiagnosticSink.ReportRetained</c>, keyed <c>(510, null, null)</c>; every image
    /// this call has not yet decoded is skipped without decoding from that point on.
    /// </summary>
    ImageExtractionBudgetExhausted = 510,

    /// <summary> One <c>ExtractImages</c> call reached <c>100,000</c> image occurrences: drawn
    /// image XObjects, inline images, and derived masks (a <c>/SMask</c> or <c>/Mask</c> counts
    /// against this the same as a drawn image) all share one counter. Reported once per call
    /// through <c>DiagnosticSink.ReportRetained</c>; every further occurrence in the same call is
    /// skipped without decoding.
    /// </summary>
    ImageOccurrenceLimitExceeded = 511,

    // ── 6xx: text extraction ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// One <c>ExtractText</c> call reached one of <c>TextCallBudget</c>'s own ceilings: glyphs per
    /// page, characters per page, runs per page, or the call-wide character total. <see
    /// cref="PdfReaderDiagnostic.Message"/> names which. Reported once per call through
    /// <c>DiagnosticSink.ReportRetained</c>, since a condition that truncates the extracted text
    /// must stay visible even once the ordinary diagnostics cap is already full; the rest of the
    /// page that tripped it is skipped and the walk continues to the next page.
    /// </summary>
    TextExtractionLimitExceeded = 600,

    /// <summary>
    /// A text-showing operator (<c>Tj</c>, <c>TJ</c>, <c>'</c>, or <c>"</c>) ran before any <c>Tf</c>
    /// had set a font. §9.3.1 Table 103's <c>Tf</c> row gives font and size no initial value: they
    /// "shall be specified explicitly by using Tf before any text is shown." No characters or
    /// advance come from a show operator this applies to. Reported once per page.
    /// </summary>
    TextShownWithoutFont = 601,

    // ── 9xx: reserved ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <see cref="PdfReaderOptions.MaxDiagnostics"/> was reached; this is the one entry recorded in
    /// its place for every report dropped after it, with the drop count folded into its own
    /// message so the list stays bounded without silently going quiet about how much it left out.
    /// The count is reports dropped, not distinct conditions dropped: past the cap the reader
    /// stops tracking which (code, object, page) triples it has already seen, so a triple first
    /// encountered there is counted again on every recurrence, while one already seen below the
    /// cap keeps being deduped and never adds to the count at all. A handful of page-tree codes
    /// (<see cref="PageTreeLeafLimitExceeded"/>, <see cref="PageTreeNodeLimitExceeded"/>, and the
    /// first <see cref="PageTreeDepthExceeded"/> of a walk) are exempt from the cap entirely and
    /// never reach this sentinel path at all; see <see cref="PdfReaderOptions.MaxDiagnostics"/>.
    /// </summary>
    DiagnosticsSuppressed = 900,
}

/// <summary>
/// The single source of truth for which <see cref="PdfReaderDiagnosticSeverity"/> each
/// <see cref="PdfReaderDiagnosticCode"/> reports. A <c>switch</c> with no <c>default</c> arm on
/// purpose: appending a code here without adding its case is a compile error (CS8509, and this
/// project treats warnings as errors), not a runtime gap discovered later.
/// </summary>
internal static class PdfReaderDiagnosticSeverities
{
    // No `default`/discard arm: every arm below names one PdfReaderDiagnosticCode member. The C#
    // compiler cannot treat this as exhaustive on its own — a plain enum's underlying int admits
    // values no member names, so a switch expression over one is never provably complete, with or
    // without full member coverage — which is why the trailing arm below still has to exist. What
    // it buys instead is that the trailing arm is UNREACHABLE for every currently defined code: the
    // PdfReaderDiagnosticCodeTests KAT calls this for every value Enum.GetValues reports and asserts
    // none of them throws, so a future PR that appends a code here without adding its arm fails that
    // test immediately rather than shipping a code with no severity.
    internal static PdfReaderDiagnosticSeverity Of(PdfReaderDiagnosticCode code) => code switch
    {
        PdfReaderDiagnosticCode.XrefReconstructed => PdfReaderDiagnosticSeverity.Info,
        PdfReaderDiagnosticCode.OrphanedObjectStreamMembersDropped => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ObjectStreamContainerUnreadable => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ObjectHeaderMismatch => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ObjectGenerationMismatch => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FilterNull => PdfReaderDiagnosticSeverity.Info,
        PdfReaderDiagnosticCode.FilterArrayElementNotName => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FilterValueMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.DecodeParmsMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.UnsupportedPredictor => PdfReaderDiagnosticSeverity.Warning,
        // Both throw InvalidDataException today — the reader abandons the object entirely rather
        // than handing back partial or wrong bytes, which is the Error condition this severity is
        // reserved for (as opposed to a condition where decoding continues on known-wrong content).
        PdfReaderDiagnosticCode.UnknownFilter => PdfReaderDiagnosticSeverity.Error,
        PdfReaderDiagnosticCode.DecodedStreamLimitExceeded => PdfReaderDiagnosticSeverity.Error,
        // No "less" to continue with: see the code's own doc comment.
        PdfReaderDiagnosticCode.PageTreeMissing => PdfReaderDiagnosticSeverity.Error,
        PdfReaderDiagnosticCode.PageTreeCycle => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageTreeDepthExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageTreeLeafLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageTreeKidNotDictionary => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageAttributeInvalid => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageTreeNodeMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.PageTreeNodeLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ContentStreamLexError => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.UnknownOperator => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.OperandStackMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FormXObjectDepthExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FormXObjectCycle => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FormXObjectBudgetExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ResourceMissing => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.InlineImageMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ContentStreamTooLarge => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ContentLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ExtGStateFontMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FontUnreadable => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FontEncodingMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FontWidthsMalformed => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.FontNoUnicodeRoute => PdfReaderDiagnosticSeverity.Info,
        PdfReaderDiagnosticCode.UnmappedGlyphs => PdfReaderDiagnosticSeverity.Info,
        PdfReaderDiagnosticCode.FontTypeUnsupported => PdfReaderDiagnosticSeverity.Warning,

        PdfReaderDiagnosticCode.ImageDictionaryInvalid => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageColorSpaceUnsupported => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageDecodeArrayInvalid => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageMaskInvalid => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageSampleDataShort => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageBitsPerComponentOverridden => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageJpxSignatureUnrecognised => PdfReaderDiagnosticSeverity.Info,
        PdfReaderDiagnosticCode.ImageLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageDataUnreadable => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.AnnotationAppearanceUnusable => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageExtractionBudgetExhausted => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.ImageOccurrenceLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.TextExtractionLimitExceeded => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.TextShownWithoutFont => PdfReaderDiagnosticSeverity.Warning,
        PdfReaderDiagnosticCode.DiagnosticsSuppressed => PdfReaderDiagnosticSeverity.Warning,
        _ => throw new UnreachableException($"No severity is mapped for {code}."),
    };
}
