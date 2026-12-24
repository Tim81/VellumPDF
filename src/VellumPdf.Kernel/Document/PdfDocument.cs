// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Encryption;
using VellumPdf.Fonts;
using VellumPdf.Forms;
using VellumPdf.Images;
using VellumPdf.IO;
using VellumPdf.IO.Linearization;

namespace VellumPdf.Document;

/// <summary>
/// Top-level document model. Owns pages, manages the object graph, and
/// serialises a complete single-revision PDF file.
/// </summary>
public sealed partial class PdfDocument : IDisposable
{
    private readonly List<PdfPage> _pages = [];
    private readonly Dictionary<Standard14, Fonts.PdfFontResource> _fontCache = new();

    // Per-page image registrations: page → list of (image, resourceName)
    private readonly Dictionary<PdfPage, List<(PdfImageXObject Image, string Name)>> _pageImages = new();

    // Embedded TrueType fonts: ordered list of known handles
    private readonly List<EmbeddedFontHandle> _embeddedFonts = [];

    // Dedup cache: font content hash → handle, so loading the same font twice shares one subset.
    private readonly Dictionary<string, EmbeddedFontHandle> _embeddedFontByHash = new();

    // Handles from another document that pages here were registered with, in the order they were
    // first registered. Whether each is resolved to one of this document's own embeddings is decided
    // at save, so it does not depend on whether UseTrueTypeFont ran before or after the
    // registration.
    private readonly List<EmbeddedFontHandle> _foreignFontHandles = [];

    // Per-page embedded font usage: page → set of handle resource names
    private readonly Dictionary<PdfPage, HashSet<string>> _pageEmbeddedFonts = new();

    // Per-page link annotations
    private readonly Dictionary<PdfPage, List<PdfLinkAnnotation>> _pageAnnotations = new();

    // AcroForm fields registered via AddTextField / AddCheckBox / AddChoiceField
    private readonly List<PdfFormField> _formFields = [];

    // Document outline (bookmark) entries, in insertion order
    private readonly List<PdfOutlineEntry> _outlineEntries = [];

    // Named destinations and page-label ranges (#262). Allocated on first use, so a document that
    // uses neither allocates nothing for them and its catalog gains no key.
    private NamedDestinationTable? _destinations;
    private PageLabelTable? _pageLabels;

    // Structure tree — populated by RegisterStructElem during layout/draw
    private readonly PdfStructureTree _structureTree = new();
    private bool _tagged;

    private int _fontCounter;
    private int _ttFontCounter;
    private bool _disposed;
    private bool _written;

    // The font of the form's text, from SetFormFont (#671).
    private FormFont? _formFont;

    // Tracks field /T names for duplicate detection (§83c).
    // "Signature1" is reserved here so a caller-added form field cannot collide with the
    // signature field that the signing path emits (which would produce a malformed AcroForm
    // with two terminal fields of the same fully-qualified name, ISO 32000-2 §12.7.4.2).
    private readonly HashSet<string> _fieldNames = new(StringComparer.Ordinal) { "Signature1" };

    // Encryption settings supplied via Encrypt(). Null = no encryption.
    private PdfEncryptionSettings? _encryptionSettings;

    // OutputIntent configuration. Defaults to sRGB when Conformance != None.
    private byte[]? _outputIntentProfile;
    private int _outputIntentComponents = 3;
    private string _outputIntentIdentifier = "sRGB IEC61966-2.1";
    private string? _outputIntentInfo;
    // The method that gave the identifier, for a refusal to name.
    private string _outputIntentSetter = nameof(SetPdfAOutputIntent);

    // Per-page ICC colour space registrations: page → list of (icc, components, name)
    private readonly Dictionary<PdfPage, List<(byte[] Icc, int Components, string Name)>> _pageColorSpaces = new();
    // Written form of each resource name to the name, per page: a registration is one lookup (ISO 32000-2, 7.3.7).
    private readonly Dictionary<PdfPage, Dictionary<string, string>> _pageImageForms = new();
    private readonly Dictionary<PdfPage, Dictionary<string, string>> _pageColorSpaceForms = new();

    /// <summary>Document metadata (title, author, producer, …) written to the /Info dictionary.</summary>
    public PdfDocumentInfo Info { get; } = new();

    /// <summary>Default page size for new pages. Defaults to A4.</summary>
    public PdfRectangle DefaultPageSize { get; set; } = PageSize.A4;

    /// <summary>
    /// Optional fixed timestamp used for XMP CreateDate/ModifyDate and document ID computation.
    /// When null, <see cref="DateTimeOffset.UtcNow"/> at the time of the first <see cref="Save"/>
    /// call is used. Set to a fixed value for deterministic output.
    /// </summary>
    public DateTimeOffset? Timestamp { get; set; }

    private byte[]? _documentId;

    /// <summary>
    /// Optional fixed document <c>/ID</c> (the permanent element of the PDF <c>/ID</c> array;
    /// 16 bytes is conventional). When null, the ID is derived from <c>Info.Title</c>,
    /// <c>Info.Producer</c> (<c>VellumPdf</c> when null), the page count and <see cref="Timestamp"/>;
    /// the page content does not enter it. Pinning <see cref="Timestamp"/> gives a stable derived ID
    /// for a Timestamp from 1970 onward. Before 1970 the hashed text of the instant carries a minus
    /// sign that follows the current culture, so pin this property as well to remove the dependence.
    ///
    /// <para>Encrypted documents stay non-deterministic regardless of these pins, because each save
    /// draws fresh random salts and IVs. A signature's time comes from the signing options, not from
    /// <see cref="Timestamp"/>.</para>
    /// </summary>
    /// <remarks>
    /// The array is defensively copied on get and set, so mutating it afterwards has no effect on the
    /// output. It must be exactly 16 bytes: the writer emits no <c>/ID</c> at all for any other
    /// length, and ISO 32000-2 Table 15 REQUIRES <c>/ID</c> once <c>/Encrypt</c> is present — so a
    /// wrong length silently produced an encrypted document qpdf rejects with "invalid /ID in trailer
    /// dictionary". Rejected at the setter instead, where the caller can still see which value was
    /// wrong.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="value"/> is neither null nor exactly 16 bytes long.
    /// </exception>
    public byte[]? DocumentId
    {
        get => _documentId is null ? null : (byte[])_documentId.Clone();
        set
        {
            if (value is not null && value.Length != 16)
            {
                throw new ArgumentException(
                    $"A document /ID must be exactly 16 bytes; got {value.Length}. Any other length is "
                    + "written as no /ID at all, which is invalid for an encrypted document.",
                    nameof(value));
            }

            _documentId = value is null ? null : (byte[])value.Clone();
        }
    }

    /// <summary>
    /// Requested PDF/A conformance level.
    /// When non-<see cref="PdfConformance.None"/>:
    /// XMP pdfaid schema is included, /ID is written, and /MarkInfo /Marked true is set.
    /// PDF/A-2a additionally implies <see cref="Tagged"/> = true.
    /// </summary>
    /// <remarks>
    /// <b>A ToUnicode value of U+FEFF, U+FFFE or U+0000 is written as another character under
    /// PDF/A-2u, PDF/A-2a and PDF/UA-1.</b> ISO 19005-2, 6.2.11.7.2, and ISO 14289-1, 7.21.7, allow
    /// no such value, so a glyph that only U+FEFF reaches is named U+2060, the word joiner, and one
    /// that only U+FFFE or U+0000 reaches is named U+FFFD. The save does not refuse the text and
    /// the drawing is unchanged, but text extraction returns U+2060 or U+FFFD where the text held
    /// the character. "Reaches" counts the characters this document drew or measured in the font,
    /// not every character the font's cmap maps: a glyph that another such character also reaches
    /// keeps that character's entry, and when several of these three characters share a glyph it
    /// gets one entry, for the lowest, so U+0000 and U+FEFF on one glyph give U+FFFD. PDF/A-2b and
    /// no claim keep the font's own mapping, and a Kernel caller gets no report.
    /// <para><b>Do not pass</b> U+FEFF, which is also a byte order mark, as text under these
    /// claims; remove it first.</para>
    /// <para><b>PDF/UA-1 is stamped whether or not the document meets it.</b> Without a title, which
    /// is <see cref="PdfDocumentInfo.Title"/> null or empty, the metadata stream has no
    /// <c>dc:title</c>, which ISO 14289-1, 7.1 requires. Without a language, which is
    /// <see cref="Language"/> null, empty or only white space, the catalog has no <c>/Lang</c>, which
    /// veraPDF's rules 7.2-33 (a title or subject), 7.2-2 (bookmarks) and 7.2-34 (text without a Lang of its own) require for ISO 14289-1, 7.2. Both files are written and refused by
    /// that validator. <b>Do not claim PDF/UA-1 without setting both.</b> A Kernel caller gets no
    /// report; version 3.0 will refuse such a save. The Layout package's <c>Document</c> reports
    /// both as diagnostics and refuses them under its strict mode.</para>
    /// <para><b>Under a PDF/A-2 <see cref="Conformance"/> a string over 32,767 bytes and more than 8,388,607 indirect
    /// objects are refused</b> (ISO 19005-2, 6.1.13), with <see cref="InvalidOperationException"/> from the save or
    /// <see cref="PrepareForSigning"/>; <see cref="Save(System.IO.Stream)"/> lists the strings and says which refusal
    /// spends the document. An outline title, a document information entry and an <c>AltText</c> of Latin text that
    /// is over the limit only as UTF-16 is written one byte a character instead, and a shown string over the limit is
    /// written as several <c>Tj</c> operators, so neither is refused. Content bytes set directly on a page are not
    /// read or divided.</para>
    /// <para><b>A form field that is not tagged and described is refused under PDF/UA-1</b> at the save, as
    /// <see cref="Save(System.IO.Stream)"/> describes.</para>
    /// <para><b>A form field that shows text is refused at the save under a claim without
    /// <see cref="SetFormFont"/>.</b></para>
    /// <para><b>A link whose flags ISO 19005-2, 6.3.2 does not allow is refused at the save under a PDF/A-2
    /// claim:</b> one without <see cref="PdfAnnotationFlags.Print"/>, or with <see cref="PdfAnnotationFlags.Hidden"/>,
    /// <see cref="PdfAnnotationFlags.Invisible"/>, <see cref="PdfAnnotationFlags.ToggleNoView"/> or
    /// <see cref="PdfAnnotationFlags.NoView"/>. See <see cref="PdfLinkAnnotation.Flags"/>.</para>
    /// </remarks>
    public PdfConformance Conformance { get; set; } = PdfConformance.None;

    /// <summary>
    /// When true, <see cref="Save"/> uses PDF 1.5+ object streams (§7.5.7) and a
    /// cross-reference stream (§7.5.8) instead of the classic xref table.
    /// This produces smaller output by compressing non-stream indirect objects.
    ///
    /// Default is false; the default (classic xref) path is byte-for-byte unchanged.
    ///
    /// <para>
    /// Restrictions:
    /// <list type="bullet">
    ///   <item>Cannot be combined with <see cref="Encrypt"/> — throws
    ///         <see cref="NotSupportedException"/>.</item>
    ///   <item>Ignored by <see cref="PrepareForSigning"/> — the signing path
    ///         always uses the classic xref for byte-range compatibility.</item>
    /// </list>
    /// </para>
    /// </summary>
    public bool UseObjectStreams { get; set; } = false;

    /// <summary>
    /// When true, <see cref="Save"/> writes a linearized ("fast web view") PDF: objects
    /// are re-ordered so a viewer can render the first page before the whole file downloads,
    /// with a linearization parameter dictionary, a first-page cross-reference section,
    /// and hint streams.
    ///
    /// Default is false.
    ///
    /// Linearization buffers the entire output in memory during save in order to
    /// back-fill byte offsets once all object positions are known.
    ///
    /// <para>
    /// Restrictions:
    /// <list type="bullet">
    ///   <item>Cannot be combined with <see cref="UseObjectStreams"/> — linearization uses
    ///         the classic cross-reference table only; throws <see cref="NotSupportedException"/>.</item>
    ///   <item>Cannot be combined with <see cref="Encrypt"/> — linearization computes byte
    ///         offsets over the cleartext layout; throws <see cref="NotSupportedException"/>.</item>
    ///   <item>Ignored by the <see cref="PrepareForSigning"/> path — an incremental signature
    ///         revision appends a second cross-reference section, which is incompatible with
    ///         linearization.</item>
    /// </list>
    /// </para>
    /// </summary>
    public bool Linearize { get; set; } = false;

    /// <summary>
    /// When true, a /StructTreeRoot is written and marked-content sequences
    /// around paragraphs and headings are registered as /StructElem objects.
    /// Default is false; set to true explicitly or implied by <see cref="PdfConformance.PdfA2a"/>.
    /// </summary>
    public bool Tagged
    {
        get => _tagged || Conformance == PdfConformance.PdfA2a || Conformance == PdfConformance.PdfUA1;
        set => _tagged = value;
    }

    /// <summary>
    /// Optional document language tag, such as <c>"en-US"</c> or <c>"fr"</c>. A file with no conformance
    /// claim is PDF 2.0, where ISO 32000-2, 14.9.2.2 names BCP 47; the PDF 1.7 file of a PDF/A-2 or
    /// PDF/UA-1 claim takes RFC 3066 (ISO 32000-1, 14.9.2.2).
    /// When non-null and non-whitespace, written as <c>/Lang</c> in the catalog and
    /// <c>dc:language</c> in the XMP metadata stream.
    /// Valid in any PDF; required by PDF/A-2a and PDF/UA-1 (set it explicitly —
    /// no value is auto-defaulted for any conformance level).
    /// Leading and trailing whitespace is trimmed when the value is written.
    /// </summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The
    /// catalog <c>/Lang</c> is a text string: a value made only of U+0020 to U+007E is written as
    /// it stands, and any other as UTF-16BE with a byte order mark (ISO 32000-2, 7.9.2.2.1).
    /// UTF-16BE cannot hold an unpaired surrogate, so <c>Save</c> writes U+FFFD in its place. The
    /// XMP <c>dc:language</c> element leaves out U+FFFE, U+FFFF and the control codes XML 1.0 does
    /// not allow (U+0000 to U+0008, U+000B, U+000C, U+000E to U+001F; fifth edition, 2.2), and
    /// shows U+FFFD for a lone surrogate. The catalog entry keeps those characters.
    /// <para><b>A value that is not a language tag is written as given.</b> A tag is a first subtag of 1 to 8 ASCII letters (A to Z, either case), then subtags of 1 to 8 ASCII letters or digits (0 to 9), each after a hyphen (RFC 3066, section 2.1); no registry is read. ISO 19005-2, 6.7.4 (level A) and
    /// ISO 14289-1, 7.2 require one, so a file that claims either and holds <c>not a tag</c> breaks
    /// its claim. A Kernel caller gets no report. <b>Do not pass</b> such a value under those claims;
    /// version 3.0 will refuse it. The Layout package's <c>Document</c> reports it as a diagnostic.</para>
    /// <para><b>Do not pass</b> a lone surrogate, U+FFFE, U+FFFF or such a control code. Today the
    /// first is substituted and the others are left out of the XMP packet only; version 3.0 will
    /// refuse all of them.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    public string? Language { get; set; }

    /// <summary>Adds a new page using <see cref="DefaultPageSize"/> and returns it.</summary>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a width or height under 3 or over 14,400 units, or a coordinate
    /// beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    public PdfPage AddPage() => AddPage(DefaultPageSize);

    /// <summary>Adds a new page of the given <paramref name="size"/> and returns it.</summary>
    /// <remarks>
    /// <b>Under a PDF/A-2 claim the save refuses a page whose width or height, as written, is under
    /// 3 or over 14,400 units</b>, with <see cref="InvalidOperationException"/>, because ISO
    /// 19005-2, 6.1.13 allows no other page boundary and the file would not comply. This call
    /// accepts it. A page cannot be resized or removed, so a new size needs a new document. <b>Do
    /// not pass</b> such a size without a claim.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a width or height under 3 or over 14,400 units, or a coordinate
    /// beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    public PdfPage AddPage(PdfRectangle size)
    {
        var page = new PdfPage(size) { Owner = this };
        _pages.Add(page);
        return page;
    }

    /// <summary>The pages in this document, in order.</summary>
    public IReadOnlyList<PdfPage> Pages => _pages;

    private static readonly IReadOnlyList<NotdefGlyphWarning> NoNotdefGlyphs = [];

    /// <summary>
    /// The characters the document's finished pages wrote as glyph 0 (<c>.notdef</c>), one entry
    /// per character and font resource, in page order, with the counts of all pages added together.
    /// </summary>
    /// <remarks>
    /// <b>Nothing here is refused and nothing throws.</b> The property takes no input, and a save
    /// is not refused for glyph 0. ISO 19005-2, 6.2.11.8, and ISO 14289-1, 7.21.8, forbid a
    /// reference to <c>.notdef</c> in a PDF/A-2 or PDF/UA-1 file, so this list is how a caller of
    /// the Kernel finds out before a validator does.
    /// <para>The list is built on each read from what each page's last
    /// <see cref="PdfCanvas.Finish"/> stored, so it holds what the content streams hold. A page
    /// whose canvas was never finished contributes nothing, drawing after <c>Finish</c> counts only
    /// once <c>Finish</c> runs again, and a page whose <see cref="PdfPage.ContentBytes"/> was set
    /// directly contributes nothing. At most 1,000 entries are held;
    /// <see cref="NotdefGlyphsDropped"/> counts the occurrences past that.
    /// <see cref="Save(System.IO.Stream)"/>,
    /// <see cref="SaveAsync(System.IO.Stream, System.Threading.CancellationToken)"/> and
    /// <see cref="PrepareForSigning"/> draw nothing and leave the list as it was, whether they
    /// succeed or throw.</para>
    /// <para>The character is null for glyph ids written through
    /// <see cref="PdfCanvas.ShowGlyphs(System.ReadOnlySpan{ushort})"/>; see
    /// <see cref="NotdefGlyphWarning.Character"/>. <b>Do not</b> read an empty list as proof that
    /// the file holds no glyph 0: it does not see content bytes set directly, and it does not see
    /// an unfinished page.</para>
    /// <para>Reading the list while another thread calls <see cref="PdfCanvas.Finish"/> on one of
    /// the document's pages is not supported.</para>
    /// </remarks>
    public IReadOnlyList<NotdefGlyphWarning> NotdefGlyphs => GatherNotdefGlyphs().Entries;

    /// <summary>
    /// The number of glyph-0 writes not listed in <see cref="NotdefGlyphs"/> because a page's list
    /// or the document's list already held 1,000 entries, saturating at <see cref="int.MaxValue"/>.
    /// </summary>
    /// <remarks>
    /// <b>Nothing here is refused and nothing throws.</b> The value is computed on each read, like
    /// <see cref="NotdefGlyphs"/>, and has the same boundary. <b>Do not</b> read zero as proof that
    /// the file holds no glyph 0 the list does not see. Reading it while another thread calls
    /// <see cref="PdfCanvas.Finish"/> on one of the document's pages is not supported.
    /// </remarks>
    public int NotdefGlyphsDropped => GatherNotdefGlyphs().Dropped;

    private (IReadOnlyList<NotdefGlyphWarning> Entries, int Dropped) GatherNotdefGlyphs()
    {
        NotdefGlyphTally? merged = null;
        var dropped = 0;
        foreach (var page in _pages)
        {
            if (page.NotdefTally is not { } tally) continue;
            dropped = NotdefGlyphTally.Saturate(dropped, tally.Dropped);
            merged ??= new NotdefGlyphTally();
            foreach (var e in tally.Entries)
                merged.Add(e.Character, e.FontResourceName, e.FontName, e.Count);
        }

        if (merged is null) return (NoNotdefGlyphs, dropped);
        return (merged.Entries, NotdefGlyphTally.Saturate(dropped, merged.Dropped));
    }

    /// <summary>
    /// Returns a <see cref="PdfFontResource"/> for a Standard-14 font, creating
    /// and caching one with an auto-assigned resource name (F1, F2, …) on first call.
    /// </summary>
    public Fonts.PdfFontResource UseFont(Standard14 font)
    {
        if (!_fontCache.TryGetValue(font, out var res))
        {
            res = new Fonts.PdfFontResource(font, $"F{++_fontCounter}");
            _fontCache[font] = res;
        }
        return res;
    }

    /// <summary>
    /// Registers a TrueType font for embedding and returns a handle.
    /// The handle's <see cref="EmbeddedFontHandle.ResourceName"/> is the PDF resource name
    /// (e.g. "TT1"). Call <see cref="RegisterEmbeddedFontUsage"/> during drawing to record
    /// per-page usage so <see cref="Save"/> wires each page's resource dictionary.
    /// </summary>
    /// <remarks>
    /// A variable font (one with an <c>fvar</c> table) is accepted. When its outlines are glyf, or
    /// CFF that this library subsets, it is drawn as its default instance: the embedded program
    /// leaves out its variation tables, so no other instance can be drawn. A CFF font that is not
    /// subset (CID-keyed, with a <c>CFF </c> table that does not parse, or one that forbids
    /// subsetting) is embedded whole and keeps its variation tables. A variable font whose
    /// outlines are in a <c>CFF2</c> table has no <c>CFF </c> table: this call accepts it, and the save throws
    /// <see cref="InvalidOperationException"/> with the message "Font is missing required table
    /// 'CFF '.". <b>Do not pass</b> a CFF2 font and expect it to embed.
    /// <para><b>Do not pass</b> a font whose <c>fsType</c> states Restricted License or bitmap-only
    /// embedding without a licence that permits the embedding. This document embeds it and reports
    /// nothing; read <see cref="EmbeddedFontHandle.EmbeddingRestrictions"/>. A later major version
    /// refuses it under a conformance claim.</para>
    /// <para>A font whose OS/2 <c>fsType</c> forbids subsetting is embedded whole; see
    /// <see cref="TrueTypeFontEmbedder.BuildFontFileStream"/>.</para>
    /// </remarks>
    /// <exception cref="NotSupportedException">
    /// The font's <c>cmap</c> has no Unicode subtable this library reads (format 0, 4 or 6, or
    /// format 12 on platform 3 / encoding 10 or platform 0 / encoding 4, or on platform 0 /
    /// encoding 10 beside a 16-bit subtable). Also, when format 12 is the only such subtable, the
    /// font is refused if that subtable is malformed, if its encoding records repeat or are out of
    /// order, if a non-Macintosh subtable has a non-zero language, if a format 8, 10, 12 or 13
    /// subtable has a non-zero reserved field, if the only format 12 record is platform 0 /
    /// encoding 10, if a required table is missing or short, if <c>unitsPerEm</c> is 0, if a
    /// <c>loca</c> range lies outside <c>glyf</c>, if a composite glyph names a component at or
    /// past <c>numGlyphs</c>, if the composite glyphs form a cycle, or if the <c>CFF </c> table
    /// does not parse; the message names the rule.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <b>A font whose PostScript name holds the null character is refused</b> (<c>ParamName</c>
    /// <c>fontData</c>), and the font is not registered, because a name holds no null character
    /// (ISO 32000-2, 7.3.5). Under a PDF/A <see cref="Conformance"/> the save also refuses a font whose name is too
    /// long or is not valid UTF-8; see <see cref="Save(System.IO.Stream)"/>.
    /// </exception>
    public EmbeddedFontHandle UseTrueTypeFont(byte[] fontData)
    {
        // Dedup by content so loading the same font twice shares one embedded subset.
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fontData));
        if (_embeddedFontByHash.TryGetValue(hash, out var existing))
            return existing;

        var resourceName = $"TT{++_ttFontCounter}";
        var embedder = new TrueTypeFontEmbedder(fontData, resourceName);
        // Refused before the font is registered, and the resource number is given back, so a refused
        // call leaves the document as it was.
        if (embedder.PostScriptName.Contains('\0', StringComparison.Ordinal))
        {
            _ttFontCounter--;
            NameRules.RefuseNull(embedder.PostScriptName, nameof(fontData));
        }

        var handle = new EmbeddedFontHandle(embedder, this, hash);
        _embeddedFonts.Add(handle);
        _embeddedFontByHash[hash] = handle;
        return handle;
    }

    /// <summary>
    /// The own embedding of the font program of <paramref name="foreign"/>, when this document embedded
    /// that program under the same resource name; otherwise <see langword="null"/>.
    /// </summary>
    private EmbeddedFontHandle? OwnEmbeddingOf(EmbeddedFontHandle foreign) =>
        _embeddedFontByHash.TryGetValue(foreign.FontHash, out var own) && own.ResourceName == foreign.ResourceName
            ? own
            : null;

    /// <summary>
    /// Refuses, before anything is written, what the destinations and page labels need that only
    /// the finished page list can say: a link that names a destination nobody added, and a label
    /// range that starts past the last page. It runs at save, after every
    /// <c>AddNamedDestination</c>, <c>AddPageLabelRange</c>, <c>AddPage</c> and
    /// <c>RegisterLinkAnnotation</c> call has been made, so the order of those calls does not
    /// matter. After it passes, the two tables' <c>Build</c> methods cannot throw, so no refusal
    /// about them lands after the document is marked written. It is not part of
    /// <see cref="ValidateSaveOptions"/> or <see cref="EnsureCanSave"/>, because the layout engine
    /// runs those before it appends the pages, when every label range would look as if it started
    /// past the end.
    /// </summary>
    private void RefuseUnresolvedNavigation()
    {
        // The same walk as the save loops: written pages only, so a link on a page this document
        // does not own, which is never written, is not judged.
        for (var i = 0; i < _pages.Count; i++)
        {
            if (!_pageAnnotations.TryGetValue(_pages[i], out var annots))
                continue;
            foreach (var annot in annots)
            {
                if (annot?.DestName is { } linkName && !(_destinations?.Contains(linkName) ?? false))
                {
                    throw new InvalidOperationException(
                        $"A link on page {i + 1} names the destination '{linkName}', but no destination with that name was added. " +
                        "Call AddNamedDestination for it; the document can still be saved.");
                }
            }
        }

        _pageLabels?.RefuseRangePast(_pages.Count);
    }

    /// <summary>
    /// Refuses, before anything is written, what the content kids of the structure tree need this document to judge: a page
    /// that is not one of its pages, a link that is not registered once on its page, a field or radio button that names no widget,
    /// and the other conditions <see cref="PdfStructureTree.RefuseUnresolvable"/> lists. It runs at save with the checks of
    /// <see cref="RefuseUnresolvedNavigation"/>, for the same reason: every <c>RegisterLinkAnnotation</c>, <c>AddTextField</c> and
    /// the like may be called in any order, so only the finished document can answer. A document that is not tagged has no
    /// tree to check.
    /// </summary>
    internal void RefuseUnresolvableStructure()
    {
        _widgetElements = null;
        if (!Tagged)
            return;
        // Tables for the lookups, so that resolving N references costs N lookups and not N scans. The table of a radio
        // group's buttons is built at the first question about that group, the others before the walk.
        var lookups = new StructureLookups(_pages, _pageAnnotations, _formFields);
        _widgetElements = _structureTree.RefuseUnresolvable(new StructureChecks
        {
            Claim = Conformance,
            IsOwnPage = page => ReferenceEquals(page.Owner, this),
            PageNumber = lookups.PageNumber,
            Registrations = lookups.Registrations,
            FieldProblem = (name, export) => DescribeFieldReferenceProblem(lookups, name, export),
        });
        LastStructureCheckSteps = lookups.Steps;
    }

    // The Form element that references each widget, from the last structure check.
    private IReadOnlyDictionary<(string Name, string? Export), PdfStructElem>? _widgetElements;

    // ISO 14289-1, 7.18.4 puts a widget in a Form tag and 7.18.1 gives it an alternative description (#777). It runs after
    // the other checks and before anything is written, so a refused document stays usable. The signature widget is not one
    // of _formFields and is not judged.
    private void RefuseUntaggedOrUnnamedWidgets()
    {
        if (Conformance != PdfConformance.PdfUA1)
            return;

        foreach (var field in _formFields)
        {
            if (field is PdfFormField.RadioGroupField group)
            {
                foreach (var option in group.RadioOptions)
                    RefuseUntaggedOrUnnamed(field, option.Page, option.Rect, option.ExportValue);
            }
            else
            {
                RefuseUntaggedOrUnnamed(field, field.Page, field.Rect, null);
            }
        }
    }

    private void RefuseUntaggedOrUnnamed(PdfFormField field, PdfPage? page, PdfRectangle? rect, string? export)
    {
        // A null here comes from a list the caller changed after the call; the field builder answers for it.
        if (page is null || rect is null || IsOnAnotherDocumentsPage(page) || IsOffPage(rect, page.MediaBox))
            return;

        var element = _widgetElements?.GetValueOrDefault((field.Name, export));
        var described = field.Options.Description is not null || !string.IsNullOrWhiteSpace(element?.AltText);
        if (element is not null && described)
            return;

        // A field that cannot be written at all keeps the exception it threw before this check existed.
        RequireWritableFields();
        // The message below offers to set Conformance to None, which saves no text that the form font cannot draw.
        RefuseUndrawableFormText();

        var message = DescribeUnnamedWidget(field.Name, export, _pages.IndexOf(page) + 1, element, described);
        throw new InvalidOperationException(FormTextIsRefused() ? WithFormTextToo(message) : message);
    }

    // Whether the check of the form font, which runs after the widget check, would refuse this document as it stands.
    private bool FormTextIsRefused()
    {
        try
        {
            RefuseUnusableFormFont();
            return false;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            return true;
        }
    }

    // The widget message ends by saying that the document can be saved after either change, which is not so where the
    // text of the form is refused too (#671).
    private static string WithFormTextToo(string message) =>
        message.Replace(
            "Nothing was written, so the document can be saved after either change.",
            "Nothing was written. With the claim kept, the next save also refuses the text of the form until " +
            "PdfDocument.SetFormFont gives it a usable font.",
            StringComparison.Ordinal);

    private static string DescribeUnnamedWidget(string name, string? export, int page, PdfStructElem? element, bool described)
    {
        var field = $"the form field '{Shorten(name)}' on page {page.ToString(CultureInfo.InvariantCulture)}";
        var what = export is null
            ? $"The form field '{Shorten(name)}' on page {page.ToString(CultureInfo.InvariantCulture)}"
            : $"The radio button '{Shorten(export)}' of {field}";
        var reference = export is null ? "AddFormFieldReference(name)" : "AddFormFieldReference(name, exportValue)";
        const string Claim = " The document claims PDF/UA-1, and ISO 14289-1, ";
        const string Tag = "7.18.4 requires a widget annotation to be nested in a Form tag";
        const string Name = "7.18.1 requires an annotation without Contents to have an alternative description, " +
            "which a screen reader uses to name the field";
        const string Else = ", or set Conformance to None. Nothing was written, so the document can be saved after either change.";
        // A field cannot be removed and its options cannot be changed, so this is no repair of the refused document.
        const string Added = " FormFieldOptions.Description is set when the field is added, so using it needs a new document.";

        if (element is not null)
        {
            return $"{what} has no description.{Claim}{Name}, so the saved file would not comply. Set AltText on the Form " +
                "element that references it (a blank one does not count)" + Else + Added;
        }

        var register = $"Register a PdfStructElem of type Form with RegisterStructElem and call {reference} on it";
        return described
            ? $"{what} has no Form structure element.{Claim}{Tag}, so the saved file would not comply. {register}" + Else
            : $"{what} has no Form structure element and no description.{Claim}{Tag}, and {Name}, so the saved file would " +
                $"not comply. {register}, and set AltText on that element" + Else + Added;
    }

    // A widget there is shown by no page of this file.
    private bool IsOnAnotherDocumentsPage(PdfPage? page) => page is not null && !ReferenceEquals(page.Owner, this);

    // Builds the fields aside, with nothing added to a page, so that a field that cannot be written at all throws the
    // exception the write would throw, while nothing is written yet.
    private void RequireWritableFields() => AcroFormBuilder.Build(
        _formFields, new PdfObjectRegistry(), [], new PdfFontResource(Standard14.Helvetica, "Helv"), Conformance);

    // A form font, with or without a claim, has a glyph for every character it is to show (#671). This runs before the
    // other refusals of form text, so that "set Conformance to None" in their messages is a way out. A character no
    // appearance can show is refused here too, with the exception the write would throw.
    private void RefuseUndrawableFormText()
    {
        if (_formFont is null)
            return;

        foreach (var field in _formFields)
        {
            if (AcroFormBuilder.DrawnText(field) is not { } drawn)
                continue;
            var (what, name, text) = drawn;
            if (AcroFormBuilder.IsOutsideWinAnsi(text))
                RequireWritableFields();
            if (AcroFormBuilder.MissingGlyph(text, _formFont) is not { } missing)
                continue;
            var (written, lookedUp) = missing;
            RequireWritableFields();

            var font = $"the form font '{Shorten(_formFont.Name)}'";
            var clause = Conformance == PdfConformance.PdfUA1 ? "ISO 14289-1, 7.21.8" : "ISO 19005-2, 6.2.11.8";
            var why = Conformance == PdfConformance.None
                ? "The appearance would not show the value."
                : $"The document claims {ClaimName(Conformance)}, and {clause} forbids a reference to the .notdef glyph.";
            var lacks = written == lookedUp
                ? $"shows {CodePoint(written)}, and {font} has no glyph for it."
                : $"shows {CodePoint(written)}, which is drawn with the glyph of {CodePoint(lookedUp)}, and {font} has " +
                    "no glyph for that.";
            var needed = written == lookedUp ? "the character" : CodePoint(lookedUp);
            throw new ArgumentException(
                $"{what} '{Shorten(name)}' {lacks} {why} Call PdfDocument.SetFormFont with a font that has {needed}, " +
                "which replaces this one. No member changes what a field already added shows, so another text needs a " +
                "new document. Nothing was written, so the document can be changed and saved again.",
                "value");
        }
    }

    private static string CodePoint(char c) => "U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture);

    // A file under a claim shows form text in an embedded font only (ISO 19005-2, 6.2.11.4.1; ISO 14289-1, 7.21.4.1).
    // A missing form font is not held against a field on another document's page, which no page of this file shows. The
    // font's own checks hold whenever it is written, which is when any field takes text. It runs before anything is
    // written, so each way out a message offers works on this document.
    private void RefuseUnusableFormFont()
    {
        RefuseUndrawableFormText();

        if (Conformance == PdfConformance.None)
            return;

        var shown = new List<(string What, string Name, string Text)>();
        var written = false;
        foreach (var field in _formFields)
        {
            if (AcroFormBuilder.DrawnText(field) is not { } drawn)
                continue;
            written = true;
            if (!IsOnAnotherDocumentsPage(field.Page))
                shown.Add(drawn);
        }

        if (!written)
            return;

        const string End = " Nothing was written, so the document can be saved after the change.";
        var pdfUa = Conformance == PdfConformance.PdfUA1;
        var claims = $"The document claims {ClaimName(Conformance)}";
        var clause = pdfUa ? "ISO 14289-1, 7.21.4.1" : "ISO 19005-2, 6.2.11.4.1";

        if (_formFont is null)
        {
            var first = shown.FindIndex(f => f.Text.Length > 0);
            if (first < 0)
                return;

            RequireWritableFields();

            var (what, name, _) = shown[first];
            throw new InvalidOperationException(
                $"{what} '{Shorten(name)}' shows text, and the document claims {ClaimName(Conformance)}. Its appearance " +
                $"would use Helvetica, which is not embedded ({clause}). Call PdfDocument.SetFormFont with a TrueType " +
                "font that may be embedded, or set Conformance to None. A field with nothing to show needs no font, but " +
                "no member changes what a field already added shows, so that needs a new document." + End);
        }

        if (_formFont.ForbidsEmbedding)
        {
            RequireWritableFields();
            throw new InvalidOperationException(
                $"The form font '{Shorten(_formFont.Name)}' may not be embedded: its OS/2 fsType, " +
                $"0x{_formFont.FsType.ToString("X4", CultureInfo.InvariantCulture)}, says Restricted License " +
                $"embedding or bitmaps only. {claims}, and {clause} allows only a font program that may legally be " +
                "embedded. Call PdfDocument.SetFormFont with another font, which replaces this one, or set " +
                "Conformance to None." + End);
        }

        if (!pdfUa && NameRules.PdfARefusal(_formFont.Name, 0, fontName: true) is { } why)
        {
            RequireWritableFields();
            throw new ArgumentException(
                $"The PostScript name '{NameRules.Quote(_formFont.Name)}' of the form font {why}. Call " +
                "PdfDocument.SetFormFont with a font whose name is printable ASCII and at most 127 characters, or " +
                "set Conformance to None." + End,
                "fontData");
        }
    }

    private static string ClaimName(PdfConformance claim) => claim switch
    {
        PdfConformance.PdfA2b => "PDF/A-2b",
        PdfConformance.PdfA2u => "PDF/A-2u",
        PdfConformance.PdfA2a => "PDF/A-2a",
        _ => "PDF/UA-1",
    };

    // At most 40 characters of a name, cut between two characters.
    private static string Shorten(string value) =>
        value.Length <= 40 ? value : value[..(char.IsHighSurrogate(value[39]) ? 39 : 40)] + "...";

    // ISO 19005-2, 6.3.2: every annotation but a Popup has Print set and Hidden, Invisible, ToggleNoView and
    // NoView clear. Under a PDF/A-2 claim a link that breaks this is refused; a link is the only annotation whose
    // flags a caller sets. It runs last of the checks before the write, so that a document that a check before
    // the write refused keeps that exception.
    private void RefuseLinkFlags()
    {
        if (!PdfALimits.Applies(Conformance))
            return;

        const PdfAnnotationFlags Judged = PdfAnnotationFlags.Print | PdfAnnotationFlags.Hidden
            | PdfAnnotationFlags.Invisible | PdfAnnotationFlags.ToggleNoView | PdfAnnotationFlags.NoView;
        for (var i = 0; i < _pages.Count; i++)
        {
            if (!_pageAnnotations.TryGetValue(_pages[i], out var links))
                continue;
            for (var k = 0; k < links.Count; k++)
            {
                var link = links[k];
                if ((link.Flags & Judged) == PdfAnnotationFlags.Print)
                    continue;

                // Such a link keeps the exception it has always had.
                var direct = link is { Uri: null, DestName: null, DestPage: { } target }
                    && ReferenceEquals(target.Owner, this);
                if (FailsWhereItIsWritten(link, direct))
                    continue;

                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Link {k + 1} on page {i + 1} has the annotation flags {link.Flags}. The document claims {PdfALimits.ClaimName(Conformance)}, and ISO 19005-2, 6.3.2 requires the Print flag set and the Hidden, Invisible, ToggleNoView and NoView flags clear, so the saved file would not comply. A registered link cannot be changed or removed. Set Conformance to None and save this document again, or create a new document and leave Flags at its default, PdfAnnotationFlags.Print. Nothing was written."));
            }
        }
    }

    // ISO 14289-1, 7.18.5 puts every link in a Link element, and 7.18.1 exempts a hidden annotation and one outside the
    // page box (#745). It runs after RefuseUnresolvableStructure, which collects what the tree references and answers for
    // a referenced link without Contents, and before anything is written.
    private void RefuseUntaggedLinks()
    {
        if (Conformance != PdfConformance.PdfUA1)
            return;

        var referenced = _structureTree.ReferencedLinks;
        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            if (!_pageAnnotations.TryGetValue(page, out var links))
                continue;
            foreach (var link in links)
            {
                // A null rectangle fails where it is written, with the exception it has always had.
                if (link?.Rect is null || referenced.Contains((page, link)) || IsExemptFromLinkRules(link.Rect, link.Flags, page.MediaBox))
                    continue;

                // The message can offer to set Conformance to None, which saves no text that the form font cannot draw.
                RefuseUndrawableFormText();
                throw new InvalidOperationException(DescribeUntaggedLink(link, i + 1, links));
            }
        }
    }

    private static string DescribeUntaggedLink(PdfLinkAnnotation link, int page, List<PdfLinkAnnotation> onPage)
    {
        var target = link.Uri is { } uri ? $"to the URI '{Shorten(uri)}'"
            : link.DestName is { } name ? $"to the destination '{Shorten(name)}'"
            : link.DestPage is not null ? "to a page"
            : "with no target";
        var what = $"The link {target} on page {page.ToString(CultureInfo.InvariantCulture)}, rectangle " +
            Compared(link.Rect);
        const string Claim = " The document claims PDF/UA-1, and ISO 14289-1, ";
        const string Tag = "7.18.5 requires a link to be tagged as a Link element that holds a reference to it";

        if (link.UntaggedRemedy is { } remedy)
            return $"{what}, is not referenced by a Link element in the structure tree.{Claim}{Tag}, so the saved file " +
                $"would not comply. {remedy}";

        var registrations = 0;
        foreach (var other in onPage)
        {
            if (ReferenceEquals(other, link))
                registrations++;
        }

        if (registrations > 1)
        {
            return $"{what}, is registered more than once on that page and is not referenced by a Link element in the " +
                $"structure tree.{Claim}{Tag}, and a link registered twice cannot be referenced: a registration cannot be " +
                "undone. Set Conformance to None and save this document again, or create a new document that registers the " +
                "link once, with Contents set, and references it with AddLinkReference. Nothing was written.";
        }

        if (string.IsNullOrWhiteSpace(link.Contents))
        {
            return $"{what}, is not referenced by a Link element in the structure tree and has no Contents.{Claim}{Tag}, " +
                "with an alternate description in Contents, so the saved file would not comply. Contents is set when the " +
                "link is created, so this link cannot be tagged now. Set Conformance to None and save this document again, " +
                "or create a new document, set Contents on the link and reference it with AddLinkReference. Nothing was " +
                "written.";
        }

        return $"{what}, is not referenced by a Link element in the structure tree.{Claim}{Tag}, so the saved file " +
            "would not comply. Register a PdfStructElem of type Link with RegisterStructElem, call AddLinkReference with " +
            "the page and the link on it, and save again. Or set Conformance to None. Nothing was written, so the document can be changed and saved again.";
    }

    // A rectangle with the five decimals it is written with, which IsOffPage compares.
    private static string Compared(PdfRectangle r) =>
        $"[{PdfNumberFormat.FormatReal(r.LlX)} {PdfNumberFormat.FormatReal(r.LlY)} " +
        $"{PdfNumberFormat.FormatReal(r.UrX)} {PdfNumberFormat.FormatReal(r.UrY)}]";

    // What ISO 14289-1, 7.18.1 exempts of a link, and a rectangle that is not finite, which fails where it is written.
    internal static bool IsExemptFromLinkRules(PdfRectangle rect, PdfAnnotationFlags flags, PdfRectangle box) =>
        (flags & PdfAnnotationFlags.Hidden) != 0
        || !double.IsFinite(rect.LlX) || !double.IsFinite(rect.LlY) || !double.IsFinite(rect.UrX) || !double.IsFinite(rect.UrY)
        || IsOffPage(rect, box);

    // Whether a rectangle misses the page box, or only touches it, with both as they are written. ISO 14289-1, 7.18.1
    // exempts an annotation outside the CropBox, and the Kernel writes no CropBox, so it is the MediaBox.
    internal static bool IsOffPage(PdfRectangle rect, PdfRectangle box)
    {
        static double Written(double value) =>
            double.IsFinite(value) ? double.Parse(PdfNumberFormat.FormatReal(value), CultureInfo.InvariantCulture) : value;
        static (double Low, double High) Span(double one, double other) =>
            (Math.Min(Written(one), Written(other)), Math.Max(Written(one), Written(other)));

        var (left, right) = Span(rect.LlX, rect.UrX);
        var (bottom, top) = Span(rect.LlY, rect.UrY);
        var (boxLeft, boxRight) = Span(box.LlX, box.UrX);
        var (boxBottom, boxTop) = Span(box.LlY, box.UrY);
        return !(right > boxLeft && left < boxRight && top > boxBottom && bottom < boxTop);
    }

    // The rectangle of the invisible signature widget: no height and no width (ISO 32000-1, 12.7.4.5). It is at 0 0, except
    // under PDF/UA-1 on a page that has 0 0 inside its box, where a widget there would have to be tagged (14289-1, 7.18.1):
    // it then sits on the lower-left corner of the box, which counts as outside.
    // The document time-stamp widget takes the same rectangle.
    internal static PdfArray SignatureWidgetRect(PdfConformance claim, PdfRectangle box)
    {
        if (claim != PdfConformance.PdfUA1 || IsOffPage(new PdfRectangle(0, 0, 0, 0), box))
            return new PdfArray([new PdfInteger(0), new PdfInteger(0), new PdfInteger(0), new PdfInteger(0)]);
        var x = Math.Min(box.LlX, box.UrX);
        var y = Math.Min(box.LlY, box.UrY);
        return new PdfArray([new PdfReal(x), new PdfReal(y), new PdfReal(x), new PdfReal(y)]);
    }

    /// <summary>The entries inserted and the lookups made by the last structure check; the tests read it to assert linear growth.</summary>
    internal long LastStructureCheckSteps { get; private set; }

    /// <summary>The elements entered and the child links followed by the last structure check's walks of the tree.</summary>
    internal long LastStructureWalkSteps => _structureTree.LastCheckWalkSteps;

    /// <summary>The elements the last build of the structure tree entered; 0 when a save was refused before it.</summary>
    internal long LastStructureBuildSteps => _structureTree.LastBuildSteps;

    // Why a reference to a form field names no widget, or null when it does. A radio group has one widget per button, so
    // it is referenced by (name, export value); every other kind has one widget and is referenced by name alone.
    private string? DescribeFieldReferenceProblem(StructureLookups lookups, string name, string? exportValue)
    {
        var field = lookups.Field(name);
        if (field is null)
            return PdfStructureTree.FieldNotFound;
        if (field is PdfFormField.RadioGroupField group)
        {
            if (exportValue is null)
                return "is a radio group, which has one widget per button. Pass the export value of the button too.";
            var option = lookups.Button(group, exportValue);
            if (option is null)
                return "has no radio button with that export value.";
            // A field's page is not checked where the field is added, so a page of another document saves today; the
            // structure tree needs a reference to that page and cannot resolve one.
            return ReferenceEquals(option.Value.Page.Owner, this) ? null : "is on a page that is not one of this document's pages.";
        }

        if (exportValue is not null)
            return "is not a radio group, so it has no export value to choose a button by.";
        return ReferenceEquals(field.Page.Owner, this) ? null : "is on a page that is not one of this document's pages.";
    }

    // The page of each widget the form fields write, for the object references that name them.
    private void FillWidgetPages(StructureAnnotationPlan plan)
    {
        foreach (var field in _formFields)
        {
            if (field is PdfFormField.RadioGroupField group)
            {
                foreach (var option in group.RadioOptions)
                    plan.WidgetPages[(group.Name, option.ExportValue)] = option.Page;
            }
            else
            {
                plan.WidgetPages[(field.Name, null)] = field.Page;
            }
        }
    }

    /// <summary>
    /// Refuses, before anything is written, a handle from another document whose resource name this
    /// document defines no font under: the page would name a font its resources do not hold.
    /// It runs at save, once every <c>UseTrueTypeFont</c> call has been made, so the order of those
    /// calls and the registration does not matter.
    /// </summary>
    private void RefuseUndefinedForeignFonts()
    {
        foreach (var foreign in _foreignFontHandles)
        {
            if (OwnEmbeddingOf(foreign) is null && !_embeddedFonts.Exists(f => f.ResourceName == foreign.ResourceName))
            {
                throw new ArgumentException(
                    $"The embedded font {foreign.ResourceName} belongs to a different document, and this " +
                    "document defines no font under that resource name. A handle returned by one " +
                    "document's UseTrueTypeFont cannot be used on another; embed the font through the " +
                    "document that saves the page.",
                    "handle");
            }
        }
    }

    // PDF header and binary comment (raw bytes >= 128, ISO 32000 7.5.2). PDF/A-2 is defined against PDF 1.7, so
    // conformance documents declare %PDF-1.7 (veraPDF rule 6.1.2); other documents use the 2.0 baseline.
    private void WriteHeader(PdfWriter writer)
    {
        writer.WriteAscii("%PDF-"u8);
        if (Conformance == PdfConformance.None)
            writer.WriteAscii("2.0"u8);
        else
            writer.WriteAscii("1.7"u8);
        writer.WriteAscii("\n%"u8);
        writer.WriteRaw([0xE2, 0xE3, 0xCF, 0xD3]);
        writer.WriteAscii("\n"u8);
    }

    /// <summary>
    /// Refuses, before anything is written, the names a PDF/A claim cannot hold: an embedded font whose
    /// name, with the subset tag that is written, is longer than 127 bytes, holds a character above U+00FF
    /// or is written as bytes that are not valid UTF-8 (ISO 19005-2, 6.1.8 and 6.1.13), and an image,
    /// colour-space or marked-content name longer than 127 bytes, a property-list string over 32,767 bytes or
    /// a BBox number beyond the real range (6.1.13). Under no claim there is nothing
    /// to refuse here: the null character is refused where the name enters, not at save.
    /// </summary>
    private void RefuseUnwritableNames()
    {
        if (Conformance is not (PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a))
            return;
        foreach (var handle in _embeddedFonts)
        {
            var name = handle.PostScriptName;
            // The six-letter tag and the plus sign are 7 bytes; a program written whole has neither.
            // The tag is looked up only when it decides the length.
            var prefix = NameRules.WrittenBytes(name).Length is > NameRules.MaxPdfABytes - 7 and <= NameRules.MaxPdfABytes
                && !handle.Embedder.WritesSubsetTag()
                ? 0
                : 7;
            if (NameRules.PdfARefusal(name, prefix, fontName: true) is { } why)
            {
                throw new ArgumentException(
                    $"The PostScript name '{NameRules.Quote(name)}' of the embedded font {handle.ResourceName} {why}. " +
                    $"The document claims {PdfALimits.ClaimName(Conformance)}, so the saved file would not comply. " +
                    "A font stays in the document once it is added: in a new document, use a font whose name table " +
                    "gives a PostScript name that is printable ASCII and at most 63 characters, or set Conformance " +
                    $"to None.{LimitRetryNote}",
                    "handle");
            }
        }

        if (Tagged && _structureTree.LongestTableHeaderScope() is { } scope
            && NameRules.PdfARefusal(scope, 0, fontName: false) is { } scopeWhy)
        {
            throw NameRefusal(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The table header scope '{NameRules.Quote(scope)}' of a structure element is {NameRules.WrittenBytes(scope).Length} bytes."),
                NameAllows, "Set a shorter TableHeaderScope", retry: null, "value");
        }

        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            var names = (_pageImages.TryGetValue(page, out var images) ? images.Select(image => image.Name) : [])
                .Concat(_pageColorSpaces.TryGetValue(page, out var spaces) ? spaces.Select(s => s.Name) : []);
            foreach (var name in names)
            {
                if (name is not null && NameRules.PdfARefusal(name, 0, fontName: false) is { } why)
                {
                    throw NameRefusal(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Page {number} has the resource name '{NameRules.Quote(name)}' of {NameRules.WrittenBytes(name).Length} bytes."),
                        NameAllows, "Register a shorter name in a new document",
                        " A registered name cannot be removed or replaced.", "resourceName");
                }
            }

            if (page.LongestMarkedContentTag is { } tag && NameRules.PdfARefusal(tag, 0, fontName: false) is { } tagWhy)
            {
                throw NameRefusal(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Page {number} has the marked-content tag '{NameRules.Quote(tag)}' of {NameRules.WrittenBytes(tag).Length} bytes."),
                    NameAllows, "Draw the page again on a new PdfCanvas with a shorter tag", retry: null, "tag");
            }

            var values = page.PropertyListExtremes;
            if (values.StringBytes > PdfALimits.MaxStringBytes)
            {
                var preview = values.StringPreview is null ? "" : $" '{values.StringPreview}'";
                throw NameRefusal(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Page {number} has a marked-content property list whose {values.StringParameter} string{preview} is {values.StringBytes} bytes."),
                    string.Create(CultureInfo.InvariantCulture, $"no string longer than {PdfALimits.MaxStringBytes} bytes"),
                    "Draw the page again on a new PdfCanvas with a shorter value", retry: null, values.StringParameter);
            }

            if (values.BBoxMagnitude > PdfALimits.MaxReal)
            {
                throw NameRefusal(
                    $"Page {number} has an artifact BBox with a number of magnitude {PdfALimits.Show(values.BBoxMagnitude)}.",
                    RealAllows, "Draw the page again on a new PdfCanvas with a smaller box", retry: null, "bbox");
            }
        }
    }

    // The refusals of RefuseUnwritableNames keep ArgumentException and its ParamName.
    private ArgumentException NameRefusal(string what, string allows, string remedy, string? retry, string? paramName) =>
        new(PdfALimits.Message(Conformance, what, allows, remedy, LimitRetryNote ?? retry), paramName);

    /// <summary>The fonts this document embeds, in the order they were added.</summary>
    internal IReadOnlyList<EmbeddedFontHandle> EmbeddedFontHandles => _embeddedFonts;

    /// <summary>The resource names that some page has registered through
    /// <see cref="RegisterEmbeddedFontUsage"/>: the fonts a save writes into a page's
    /// resources.</summary>
    internal HashSet<string> UsedEmbeddedFontNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var used in _pageEmbeddedFonts.Values)
            names.UnionWith(used);
        return names;
    }

    /// <summary>
    /// Whether a page that draws <paramref name="handle"/> passes the check
    /// <see cref="RefuseUndefinedForeignFonts"/> makes at save: the handle is this document's own,
    /// or this document defines a font under its resource name. It reads the same two tests, so a
    /// caller that must know before it draws, without registering the usage, gets the save's
    /// answer. Removed in 3.0 (#688) with the list's own check of what it can draw.
    /// </summary>
    internal bool CanDrawFont(EmbeddedFontHandle handle) =>
        ReferenceEquals(handle.Owner, this)
        || OwnEmbeddingOf(handle) is not null
        || _embeddedFonts.Exists(f => f.ResourceName == handle.ResourceName);

    // The same font program embedded here under the same resource name: the content stream names the
    // foreign handle's resource, and this document's own embedding defines that name, so the glyphs
    // the foreign embedder registered are added to this subset. Where the name is defined here for a
    // different program, the file is valid and the text shows the wrong glyphs; that is kept without a
    // merge, since the subsets are of different fonts.
    private void MergeForeignFontUsage()
    {
        foreach (var foreign in _foreignFontHandles)
            OwnEmbeddingOf(foreign)?.Embedder.AddUsageFrom(foreign.Embedder);
    }

    /// <summary>
    /// Records that <paramref name="page"/> uses the embedded font identified by
    /// <paramref name="handle"/>. Called by the layout engine during the draw phase
    /// so that <see cref="Save"/> can register the font reference on the correct pages.
    /// </summary>
    /// <remarks>
    /// <b>A handle from another document is refused when this document is saved, if it defines no
    /// font under the handle's resource name.</b> <see cref="Save"/>, <see cref="SaveAsync"/> and
    /// <see cref="PrepareForSigning"/> throw <see cref="ArgumentException"/> (<c>ParamName</c>
    /// <c>handle</c>) before anything is written; this call never does. Usage is recorded by resource
    /// name, and that name is a counter local to the document that issued it, so a name this document
    /// never issued would be saved on the page with no <c>/Font</c> entry to define it. Whether the
    /// name is defined is decided once every <see cref="UseTrueTypeFont"/> call has been made, so
    /// registering the handle before this document embeds its own font is accepted. When the font
    /// this document defines under that name is the same font program, the glyphs the foreign handle
    /// registered are added to this document's subset at save.
    /// <para><b>Do not pass</b> a handle from another document. When this document defines the name
    /// for a different font program, the handle is accepted: the page is saved with a valid font
    /// dictionary, and the text drawn through the handle is shown in this document's font of that name,
    /// with the wrong glyphs. Nothing reports it, and 3.0 refuses a foreign handle whatever
    /// this document holds.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page"/> or <paramref name="handle"/> is <see langword="null"/>.
    /// </exception>
    public void RegisterEmbeddedFontUsage(PdfPage page, EmbeddedFontHandle handle)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(handle);
        if (!ReferenceEquals(handle.Owner, this) && !_foreignFontHandles.Contains(handle))
            _foreignFontHandles.Add(handle);

        if (!_pageEmbeddedFonts.TryGetValue(page, out var set))
        {
            set = [];
            _pageEmbeddedFonts[page] = set;
        }
        set.Add(handle.ResourceName);
    }

    // A null name is stored as before and fails in Save, so it claims nothing.
    private void ClaimImageName(PdfPage page, string? resourceName)
    {
        if (resourceName is null)
            return;
        if (!_pageImageForms.TryGetValue(page, out var forms))
        {
            forms = new(StringComparer.Ordinal);
            _pageImageForms[page] = forms;
        }

        NameRules.ClaimForm(forms, resourceName, nameof(resourceName), "page's XObject dictionary");
    }

    /// <summary>
    /// Registers an image XObject on the given page, returning the resource name.
    /// The image stream (and its SMask if present) are allocated in the object
    /// registry and written during <see cref="Save"/>.
    /// </summary>
    /// <remarks>
    /// <b>A name that holds the null character, or that is written as the same bytes as another name on
    /// the page, is refused at this call</b> with <see cref="ArgumentException"/> (<c>ParamName</c>
    /// <c>resourceName</c>), and nothing is added. ISO 32000-2, 7.3.5 excludes the null character from a
    /// name, and 7.3.7 allows a key once, while a character above U+00FF is written as one Latin-1 byte, so two names that differ
    /// only there would be one key. <b>Under a PDF/A claim a name longer than 127 bytes is refused by
    /// the save</b> (ISO 19005-2, 6.1.13), before anything is written; see <see cref="Save(System.IO.Stream)"/>.
    /// No member removes or replaces a registered name, so a refused one needs a new document, or
    /// <see cref="Conformance"/> set to <see cref="PdfConformance.None"/>.
    /// <para><b>Do not pass</b> a character above U+00FF, or one from U+0080 to U+00FF. The first is written as
    /// the closest Latin-1 byte or <c>?</c>, the second as one Latin-1 byte (<c>#XX</c>), which is not UTF-8. Both are accepted today, and
    /// version 3.0 will refuse them.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="resourceName"/> holds the null character, or is written as the same bytes as a
    /// different name already registered on <paramref name="page"/> (<c>ParamName</c> <c>resourceName</c>).
    /// </exception>
    /// <exception cref="ArgumentException">Raised from the save, not from this call, under a
    /// PDF/A-2 claim, for a name longer than 127 bytes (<c>ParamName</c>
    /// <c>resourceName</c>).</exception>
    public string RegisterImageXObject(PdfPage page, PdfImageXObject image, string resourceName)
    {
        // A null page is refused first, so a call that is wrong in both ways keeps that exception type.
        ArgumentNullException.ThrowIfNull(page);
        NameRules.RefuseNull(resourceName, nameof(resourceName));
        ClaimImageName(page, resourceName);
        if (!_pageImages.TryGetValue(page, out var list))
        {
            list = [];
            _pageImages[page] = list;
        }
        list.Add((image, resourceName));
        return resourceName;
    }

    /// <summary>
    /// Registers a /Link annotation on the given page.
    /// The annotation is written as an indirect object during <see cref="Save"/>.
    /// </summary>
    /// <remarks>
    /// <b>A null annotation on one of this document's pages is refused at this call,</b> with
    /// <see cref="ArgumentNullException"/>, because no save could write it. Nothing is stored, so the document
    /// can still be saved. <b>Do not pass</b> null for a page of another document or after the save: it is
    /// accepted today and never written.
    /// <para><b>A link that sets <see cref="PdfLinkAnnotation.DestName"/> together with
    /// <see cref="PdfLinkAnnotation.Uri"/> (an empty string counts) or
    /// <see cref="PdfLinkAnnotation.DestPage"/> is refused at this call,</b> before the annotation
    /// is stored. ISO 32000-2, Table 176 does not permit <c>Dest</c> beside an <c>A</c> entry, and
    /// a page and a name would both fill <c>Dest</c>. A link without a <c>DestName</c> is not
    /// checked here.</para>
    /// <para><b>Silently ignored:</b> a link registered on a page that is not one of this
    /// document's pages is never written, <c>DestName</c> included. A
    /// <see cref="PdfLinkAnnotation.DestPage"/> that is not one of the document's pages gives a
    /// link with no <c>/A</c>, no <c>/Dest</c> and no <c>Uri</c>. A link registered after the
    /// document was written is accepted and never written.</para>
    /// <para><b>Do not pass</b> an annotation with both <see cref="PdfLinkAnnotation.Uri"/> and
    /// <see cref="PdfLinkAnnotation.DestPage"/>. The save writes the <c>/A</c> action and drops the
    /// page without a message. It is accepted today, and 3.0 will refuse it.</para>
    /// <para>A link on one of this document's pages whose name no destination carries is refused
    /// later, by <see cref="Save(Stream)"/>, <see cref="SaveAsync"/> and
    /// <see cref="PrepareForSigning"/>, not here, because the destination may still be
    /// added.</para>
    /// <para><b>A link that a structure element references through <see cref="PdfStructElem.AddLinkReference"/> shall be registered
    /// exactly once on that page.</b> Registering it twice, or not at all, is refused later by the same three calls with
    /// <see cref="InvalidOperationException"/>, not here, because the link may still be registered.</para>
    /// <para><b>Under <see cref="PdfConformance.PdfUA1"/> a link that no <c>Link</c> element references is refused.</b>
    /// <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> throw <see cref="InvalidOperationException"/> for it, not
    /// this call (ISO 14289-1, 7.18.5); see <see cref="Save(Stream)"/>. Set <see cref="PdfLinkAnnotation.Contents"/> when the
    /// link is created, because it cannot be added later.</para>
    /// <para><b>Under a PDF/A-2 claim a <see cref="PdfLinkAnnotation.Uri"/> over 32,767 bytes as written, which is
    /// percent-encoded, is refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// <para><b>Under a PDF/A-2 claim a link without <see cref="PdfAnnotationFlags.Print"/>, or with
    /// <see cref="PdfAnnotationFlags.Hidden"/>, <see cref="PdfAnnotationFlags.Invisible"/>,
    /// <see cref="PdfAnnotationFlags.ToggleNoView"/> or <see cref="PdfAnnotationFlags.NoView"/>, is refused by
    /// <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c></b> with <see cref="InvalidOperationException"/>,
    /// before anything is written (ISO 19005-2, 6.3.2), because the file would not comply.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the URI over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="InvalidOperationException">Raised from <c>Save</c>, <c>SaveAsync</c> or
    /// <c>PrepareForSigning</c>, not from this call, under PDF/UA-1, for a link on one of this document's pages that
    /// no <c>Link</c> element references, unless it is hidden or lies outside the page (ISO 14289-1, 7.18.1 and
    /// 7.18.5).</exception>
    /// <param name="page">The page that holds the link.</param>
    /// <param name="annotation">The link.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is
    /// <see langword="null"/>; its <c>ParamName</c> is <c>key</c>, from the lookup that stores the
    /// link, not <c>page</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="annotation"/> is <see langword="null"/>,
    /// <paramref name="page"/> is one of this document's pages and the document is not written yet
    /// (<c>ParamName</c> <c>annotation</c>).</exception>
    /// <exception cref="ArgumentException"><paramref name="annotation"/> sets
    /// <see cref="PdfLinkAnnotation.DestName"/> together with <see cref="PdfLinkAnnotation.Uri"/>
    /// or <see cref="PdfLinkAnnotation.DestPage"/> (<c>ParamName</c>
    /// <c>annotation</c>).</exception>
    public void RegisterLinkAnnotation(PdfPage page, PdfLinkAnnotation annotation)
    {
        RefuseNullAnnotation(page, annotation);
        if (annotation is { DestName: not null } named)
        {
            if (named.Uri is not null)
                throw new ArgumentException("A link cannot set both DestName and Uri: ISO 32000-2, Table 176 does not permit Dest beside an A entry.", nameof(annotation));
            if (named.DestPage is not null)
                throw new ArgumentException("A link cannot set both DestName and DestPage: both would fill the Dest entry.", nameof(annotation));
        }

        if (!_pageAnnotations.TryGetValue(page, out var list))
        {
            list = [];
            _pageAnnotations[page] = list;
        }
        list.Add(annotation);
    }

    // A null annotation on a page of this document would fail the save once it had marked the document
    // written. On another document's page, or after the write, it never reaches a save loop, so it is accepted
    // there. A method of its own, so that the test for null does not mark the parameters as maybe null.
    private void RefuseNullAnnotation(PdfPage? page, PdfLinkAnnotation? annotation)
    {
        if (annotation is null && !_written && ReferenceEquals(page?.Owner, this))
            throw new ArgumentNullException(nameof(annotation));
    }

    /// <summary>
    /// Adds a named destination: <paramref name="name"/> stands for the point
    /// (<paramref name="left"/>, <paramref name="top"/>) of <paramref name="page"/>, in default
    /// user space at the viewer's current zoom (<c>/XYZ left top null</c>, ISO 32000-2, Table 149).
    /// A save writes the destinations into the catalog's <c>/Names</c> tree under <c>/Dests</c>
    /// (12.3.2.4), where a link finds one through <see cref="PdfLinkAnnotation.DestName"/> and an
    /// outside reference finds one by name (<c>#nameddest=</c>). Nothing is written until a save.
    /// </summary>
    /// <remarks>
    /// <b>A name outside the rule, a repeated name, a foreign page and a bad coordinate are
    /// refused at this call.</b> A name has 1 to 127 characters, each one of
    /// <c>A-Z a-z 0-9 . _ - :</c>; the rule is this library's and narrower than 7.9.6 needs, so
    /// that a name is the same bytes in every encoding and within the limits of ISO 19005-2, 6.1.13
    /// for a name object and a string. <c>left</c> and <c>top</c> must be finite and
    /// within ±3.403 × 10^38, the real range of ISO 32000-1, Table C.1, which this library applies
    /// by its own choice. A document that has been written, or disposed, refuses a further
    /// destination, because it could not reach the file; that check comes before the arguments are
    /// checked, so a null argument on such a document throws <see cref="ObjectDisposedException"/>
    /// or <see cref="InvalidOperationException"/>, not <see cref="ArgumentNullException"/>.
    /// <para><b>Silently ignored:</b> that no link names the destination, which is still written
    /// because an outside reference can use it; and coordinates that lie outside the page's media
    /// box, which are written as given because ISO 32000-2 sets no rule for them. Names are written
    /// in ordinal order, whatever order they were added in.</para>
    /// <para>A link on one of this document's pages that names a destination which was never added
    /// is refused by <see cref="Save(Stream)"/>, not here, so the destination can still be added
    /// and the save repeated.</para>
    /// </remarks>
    /// <param name="name">The destination's name.</param>
    /// <param name="page">A page returned by this document's <see cref="AddPage()"/>.</param>
    /// <param name="left">Horizontal position of the point, in default user space.</param>
    /// <param name="top">Vertical position of the point, in default user space.</param>
    /// <exception cref="ObjectDisposedException">The document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The document has already been
    /// written.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="page"/>
    /// is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, longer than 127
    /// characters, holds a character outside <c>A-Z a-z 0-9 . _ - :</c>, or was added before
    /// (<c>ParamName</c> <c>name</c>); or <paramref name="page"/> is not one of this document's
    /// pages (<c>ParamName</c> <c>page</c>).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="left"/> or
    /// <paramref name="top"/> is NaN, infinite, or has a magnitude above 3.403 × 10^38.</exception>
    public void AddNamedDestination(string name, PdfPage page, double left, double top)
    {
        EnsureCanAddNavigation();
        DestinationName.Validate(name, nameof(name));
        ArgumentNullException.ThrowIfNull(page);
        // _pages changes only in AddPage, so a page that is not this document's now never will be.
        if (!ReferenceEquals(page.Owner, this))
            throw new ArgumentException(
                "The page was not returned by this document's AddPage. A destination names its page by an indirect reference " +
                "to a page object (ISO 32000-2, 12.3.2.2), and this document's file holds no object for that page. Pass a page " +
                "that this document's AddPage returned.",
                nameof(page));
        (_destinations ??= new NamedDestinationTable()).Add(name, page, left, top);
    }

    /// <summary>
    /// Starts a page-label range at <paramref name="startPageIndex"/>: that page and the pages
    /// after it, up to the next range, are labelled in <paramref name="style"/> with
    /// <paramref name="prefix"/> in front, counting from <paramref name="firstNumber"/> (ISO
    /// 32000-2, 12.4.2 and Table 161). A save writes the ranges as the catalog's <c>/PageLabels</c>
    /// number tree. Nothing is written until a save.
    /// </summary>
    /// <remarks>
    /// <b>A negative index, a first number below 1, an undefined style, a second range at the same
    /// start and a bad prefix are refused at this call.</b> A prefix may have at most 16,382
    /// characters and may not hold an unpaired surrogate. It is written as UTF-16BE, and 16,382
    /// characters are the most that fit the 32,767-byte string limit of ISO 19005-2, 6.1.13
    /// (derived from ISO 32000-1, Table C.1), which this library applies to the prefix whatever the
    /// conformance level. A document that has been written, or disposed, refuses a further range.
    /// <para><b>A range that starts at or after the page count is refused by the save.</b>
    /// <see cref="Save(Stream)"/>, <see cref="SaveAsync"/> and <see cref="PrepareForSigning"/>
    /// throw <see cref="InvalidOperationException"/> before anything is written, because no page
    /// can show the range. The index is not compared with the page count here, so a range may be
    /// added before its pages exist. A range cannot be removed, so the way to retry is to add
    /// pages.</para>
    /// <para><b>Silently ignored:</b> the order of the calls, since ranges are sorted by start; an
    /// empty <paramref name="prefix"/>, which is the same as none; and a
    /// <see cref="PdfPageLabelStyle.None"/> range with no prefix, which labels its pages with the
    /// empty string. When no range starts at page 0, the save adds one there that numbers in
    /// decimal from 1, because 12.4.2 requires a value for page index 0; those pages read as they
    /// do without labels.</para>
    /// </remarks>
    /// <param name="startPageIndex">Zero-based index of the range's first page.</param>
    /// <param name="style">How the numeric part is written.</param>
    /// <param name="prefix">Text put before the numeric part; <see langword="null"/> or empty for
    /// none.</param>
    /// <param name="firstNumber">The number of the range's first page; 1 or more.</param>
    /// <exception cref="ObjectDisposedException">The document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">The document has already been
    /// written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startPageIndex"/> is negative,
    /// <paramref name="firstNumber"/> is below 1, or <paramref name="style"/> is not a member of
    /// <see cref="PdfPageLabelStyle"/>.</exception>
    /// <exception cref="ArgumentException">A range already starts at
    /// <paramref name="startPageIndex"/> (<c>ParamName</c> <c>startPageIndex</c>), or
    /// <paramref name="prefix"/> holds an unpaired surrogate or is longer than 16,382 characters
    /// (<c>ParamName</c> <c>prefix</c>).</exception>
    public void AddPageLabelRange(int startPageIndex, PdfPageLabelStyle style, string? prefix = null, int firstNumber = 1)
    {
        EnsureCanAddNavigation();
        (_pageLabels ??= new PageLabelTable()).Set(startPageIndex, style, prefix, firstNumber);
    }

    // What a member that adds to the document shares: a disposed document and one that is already
    // written both refuse, because the addition could not reach the file.
    private void EnsureCanAddNavigation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_written)
            throw new InvalidOperationException(
                "This document has already been written; create a new PdfDocument to write again.");
    }

    /// <summary>
    /// Adds a bookmark entry that will be written into the document outline tree.
    /// Entries are rendered in the order they are added.
    /// </summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate in the title is written as U+FFFD.</b> The title is a text
    /// string (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of, so
    /// <c>Save</c> writes U+FFFD in its place. A title without one keeps its characters.
    /// <para><b>A null entry or a null title is accepted here and makes the save throw.</b> This call
    /// only stores the entry. <b>Do not pass</b> either, or a lone surrogate. The surrogate is
    /// substituted today, and version 3.0 will refuse all three.</para>
    /// <para><b>An entry whose <see cref="PdfOutlineEntry.DestPage"/> is a page this document did not return
    /// from <see cref="AddPage()"/> is refused at this call,</b> with <see cref="ArgumentException"/> (<c>ParamName</c>
    /// <c>entry</c>), because a destination's first element is an indirect reference to a page object
    /// of the document that holds the outline (ISO 32000-2, 12.3.2.2), and a page of another document
    /// has none here. Nothing is added, so the document saves as if the call had never been made. A null
    /// <c>DestPage</c> is not judged here and is not refused today; see
    /// <see cref="PdfOutlineEntry.DestPage"/>.</para>
    /// <para><b>Under a PDF/A-2 claim a title over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for a title over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="entry"/>'s <see cref="PdfOutlineEntry.DestPage"/> was not returned by this
    /// document's <see cref="AddPage()"/> (<c>ParamName</c> <c>entry</c>).
    /// </exception>
    /// <exception cref="NullReferenceException">
    /// Raised from <see cref="Save"/> and the other save overloads, not from this call, when
    /// <paramref name="entry"/> is <see langword="null"/> or its <see cref="PdfOutlineEntry.Title"/> is.
    /// </exception>
    public void AddOutlineEntry(PdfOutlineEntry entry)
    {
        // _pages changes only in AddPage, so a page that is not this document's now never will be.
        // A null entry or page is stored as before and fails in Save.
        if (entry?.DestPage is { } page && !ReferenceEquals(page.Owner, this))
        {
            throw new ArgumentException(
                $"The destination page of the outline entry '{NameRules.Quote(entry.Title ?? "")}' was not returned by this document's AddPage. " +
                "A destination names its page by an indirect reference to a page object (ISO 32000-2, 12.3.2.2), and this document's " +
                "file holds no object for that page. Create the entry with a DestPage that this document's AddPage returned, and add that one.",
                nameof(entry));
        }

        _outlineEntries.Add(entry!);
    }

    /// <summary>
    /// Registers a structure element for the structure tree (PDF §14.7).
    /// Only has an effect when <see cref="Tagged"/> is true; ignored otherwise.
    /// </summary>
    /// <remarks>
    /// <b>An element has one parent.</b> For a tagged document <c>Save</c>, <c>SaveAsync</c> and
    /// <c>PrepareForSigning</c> throw <see cref="InvalidOperationException"/> before anything is written for an element that
    /// this method put in the tree twice, or that it put there and that was also added to another element of the tree. Do not register
    /// one element twice.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c>, not from this call, when the document is tagged
    /// and the element is in the structure tree more than once.
    /// </exception>
    public void RegisterStructElem(PdfStructElem elem)
    {
        if (Tagged)
            _structureTree.AddStructElem(elem);
    }

    /// <summary>
    /// Configures a custom ICC profile as the PDF/A OutputIntent for this document.
    /// The OutputIntent is only emitted when <see cref="Conformance"/> is not
    /// <see cref="PdfConformance.None"/>.
    ///
    /// <para>
    /// Using <c>k</c>/<c>K</c> (DeviceCMYK) operators in a PDF/A document requires a
    /// CMYK output intent (<paramref name="componentCount"/> = 4). Using DeviceRGB
    /// operators requires an RGB output intent (<paramref name="componentCount"/> = 3).
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para><b>The profile is written as given and is not read.</b> <b>Do not pass</b> a CMYK output profile that
    /// lacks a tag ICC.1:2010, 8.5.2 requires: AToB0 to AToB2, BToA0 to BToA2 and gamut. Without the BToA tags a
    /// printer has nothing to convert with (ISO 32000-1, 14.11.5), and nothing reports it.</para>
    /// <strong>The identifier is written as a PDF text string.</strong> The identifier and
    /// <paramref name="info"/> (ISO 32000-2, Table 401) made only of U+0009, U+000A, U+000D,
    /// U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD are written one byte per character,
    /// unless the value begins with U+00FE U+00FF or U+00EF U+00BB U+00BF; any other value, one with
    /// a control code PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C, U+000E to
    /// U+0017) included, is written as UTF-16BE with a byte order mark and keeps its characters.
    /// <b>Do not pass</b> a lone UTF-16 surrogate: it is not a character and is written as U+FFFD
    /// today, and version 3.0 will refuse it. Nothing is refused on this
    /// account, though Table 401 gives the name of a condition in an industry-standard registry as
    /// the typical value.
    /// <para><b>Under a PDF/A-2 claim an identifier or <paramref name="info"/> over 32,767 bytes as written is
    /// refused by the save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for either string over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <param name="iccProfile">The raw ICC profile bytes. Must be non-null and non-empty.</param>
    /// <param name="componentCount">Number of colour components: 1 (Gray), 3 (RGB), or 4 (CMYK).</param>
    /// <param name="outputConditionIdentifier">The OutputConditionIdentifier string (e.g. "sRGB IEC61966-2.1"). Must be non-null.</param>
    /// <param name="info">Optional /Info string. Defaults to <paramref name="outputConditionIdentifier"/> when null.</param>
    /// <exception cref="ArgumentException"><paramref name="iccProfile"/> is null or empty, or <paramref name="outputConditionIdentifier"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="componentCount"/> is not 1, 3, or 4.</exception>
    public void SetPdfAOutputIntent(byte[] iccProfile, int componentCount, string outputConditionIdentifier, string? info = null)
    {
        if (iccProfile is null || iccProfile.Length == 0)
            throw new ArgumentException("iccProfile must be non-null and non-empty.", nameof(iccProfile));
        if (componentCount != 1 && componentCount != 3 && componentCount != 4)
            throw new ArgumentOutOfRangeException(nameof(componentCount), "componentCount must be 1, 3, or 4.");
        ArgumentNullException.ThrowIfNull(outputConditionIdentifier);
        _outputIntentProfile = (byte[])iccProfile.Clone();
        _outputIntentComponents = componentCount;
        _outputIntentIdentifier = outputConditionIdentifier;
        _outputIntentInfo = info;
        _outputIntentSetter = nameof(SetPdfAOutputIntent);
    }

    /// <summary>
    /// Sets the PDF/A OutputIntent to the built-in CMYK ICC profile (4 components), a placeholder
    /// that holds no colour tables.
    /// </summary>
    /// <remarks>
    /// <para><b>The built-in profile cannot convert a colour.</b> It holds a name, a copyright text and a white
    /// point, and none of the seven tables that ICC.1:2010, 8.5.2 requires of a CMYK output profile: AToB0 to
    /// AToB2, BToA0 to BToA2 and gamut. A printer has nothing to convert with, because the output transformation
    /// uses BToA (ISO 32000-1, 14.11.5). Where a page has transparency, a reader takes the output intent as the
    /// default blending space (ISO 19005-2, 6.2.10), and that needs both AToB and BToA (ISO 32000-1, 11.3.4).
    /// veraPDF accepts the profile all the same: its rules ask for the device class, colour space, version
    /// and component count, not for the tables. A file that claims PDF/A with this profile does not comply
    /// (ISO 19005-2, 6.2.3).</para>
    /// <para><b>Do not use this method for a file that will be printed or archived.</b> Pass the profile of your
    /// printing condition, which your print provider can name, to <see cref="SetPdfAOutputIntent"/>.
    /// <paramref name="outputConditionIdentifier"/> does not choose a profile. <b>Do not pass</b> the name of a
    /// printing condition, such as <c>FOGRA39</c>, here: the file would name a condition that its profile does not
    /// describe.</para>
    /// <strong>The identifier is written as a PDF text string.</strong> The identifier (ISO
    /// 32000-2, Table 401), when made only of U+0009, U+000A, U+000D, U+0020 to U+007E, and U+00A1
    /// to U+00FF except U+00AD is written one byte per character, unless it begins with U+00FE
    /// U+00FF or U+00EF U+00BB U+00BF; any other value, one with a control code PDFDocEncoding
    /// leaves undefined (U+0000 to U+0008, U+000B, U+000C, U+000E to U+0017) included, is written as
    /// UTF-16BE with a byte order mark and keeps its characters. <b>Do not pass</b> a lone UTF-16
    /// surrogate: it is written as U+FFFD today, and version 3.0 will refuse it. Nothing is refused on this account.
    /// <para><b>Under a PDF/A-2 claim an identifier over 32,767 bytes as written is refused by the save</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the identifier over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <param name="outputConditionIdentifier">The OutputConditionIdentifier string written to the OutputIntent dictionary.</param>
    public void UseCmykOutputIntent(string outputConditionIdentifier = "Generic CMYK")
    {
        SetPdfAOutputIntent(CmykIccProfile.Bytes, 4, outputConditionIdentifier);
        _outputIntentSetter = nameof(UseCmykOutputIntent);
    }

    /// <summary>
    /// Registers an ICCBased colour space on <paramref name="page"/> for deferred
    /// materialisation during <see cref="Save"/>. The colour space will be written as
    /// an indirect ICC stream object and registered in the page's /ColorSpace resource
    /// dictionary under <paramref name="resourceName"/>.
    ///
    /// <para>
    /// After registering, use <see cref="Canvas.PdfCanvas.SetFillColorSpace"/> /
    /// <see cref="Canvas.PdfCanvas.SetStrokeColorSpace"/> with <paramref name="resourceName"/>
    /// to select it, then <see cref="Canvas.PdfCanvas.SetFillColor"/> /
    /// <see cref="Canvas.PdfCanvas.SetStrokeColor"/> to paint.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <b>A name that holds the null character, or that is written as the same bytes as another name on
    /// the page, is refused at this call</b> with <see cref="ArgumentException"/> (<c>ParamName</c>
    /// <c>resourceName</c>), and nothing is added. ISO 32000-2, 7.3.5 excludes the null character from a
    /// name, and 7.3.7 allows a key once, while a character above U+00FF is written as one Latin-1 byte, so two names that differ
    /// only there would be one key. <b>Under a PDF/A claim a name longer than 127 bytes is refused by
    /// the save</b> (ISO 19005-2, 6.1.13), before anything is written; see <see cref="Save(System.IO.Stream)"/>.
    /// No member removes or replaces a registered name, so a refused one needs a new document, or
    /// <see cref="Conformance"/> set to <see cref="PdfConformance.None"/>.
    /// <para><b>Do not pass</b> a character above U+00FF, or one from U+0080 to U+00FF. The first is written as
    /// the closest Latin-1 byte or <c>?</c>, the second as one Latin-1 byte (<c>#XX</c>), which is not UTF-8. Both are accepted today, and
    /// version 3.0 will refuse them.</para>
    /// <para><b>Do not pass</b> a CMYK profile without AToB information, such as <see cref="IccProfiles.GenericCmyk"/>:
    /// the profile is not read, and a reader cannot compute a colour with it (ISO 32000-1, 8.6.5.5).</para>
    /// </remarks>
    /// <param name="page">The page on which the colour space will be used.</param>
    /// <param name="iccProfile">The raw ICC profile bytes.</param>
    /// <param name="componentCount">Number of colour components: 1 (Gray), 3 (RGB), or 4 (CMYK).</param>
    /// <param name="resourceName">The resource name used in content stream operators (e.g. "CS0").</param>
    /// <returns><paramref name="resourceName"/> for convenience in fluent call chains.</returns>
    /// <exception cref="ArgumentException"><paramref name="iccProfile"/> is null or empty, or <paramref name="resourceName"/> is null,
    /// holds the null character, or is written as the same bytes as a different name already registered on <paramref name="page"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="componentCount"/> is not 1, 3, or 4.</exception>
    /// <exception cref="ArgumentException">Raised from the save, not from this call, under a
    /// PDF/A-2 claim, for a name longer than 127 bytes (<c>ParamName</c>
    /// <c>resourceName</c>).</exception>
    public string RegisterIccBasedColorSpace(PdfPage page, byte[] iccProfile, int componentCount, string resourceName)
    {
        if (iccProfile is null || iccProfile.Length == 0)
            throw new ArgumentException("iccProfile must be non-null and non-empty.", nameof(iccProfile));
        if (componentCount != 1 && componentCount != 3 && componentCount != 4)
            throw new ArgumentOutOfRangeException(nameof(componentCount), "componentCount must be 1, 3, or 4.");
        ArgumentNullException.ThrowIfNull(resourceName);
        ArgumentNullException.ThrowIfNull(page);
        NameRules.RefuseNull(resourceName, nameof(resourceName));
        if (!_pageColorSpaceForms.TryGetValue(page, out var forms))
        {
            forms = new(StringComparer.Ordinal);
            _pageColorSpaceForms[page] = forms;
        }

        NameRules.ClaimForm(forms, resourceName, nameof(resourceName), "page's colour space dictionary");
        if (!_pageColorSpaces.TryGetValue(page, out var list))
        {
            list = [];
            _pageColorSpaces[page] = list;
        }
        list.Add((iccProfile, componentCount, resourceName));
        return resourceName;
    }

    // A period separates the parts of a fully qualified field name, so ISO 32000-2, 12.7.4.2 forbids it
    // inside a partial name (T). Checked before the name is reserved, so a refused call leaves it free.
    private static void ThrowIfPartialNameHasPeriod(string name)
    {
        if (name.Contains('.', StringComparison.Ordinal))
            throw new ArgumentException(
                $"The field name '{name}' holds a period (U+002E). A period separates the parts of a fully qualified field name, so a partial name shall not contain one (ISO 32000-2, 12.7.4.2).",
                nameof(name));
    }

    // Split from the reservation so a method can check the rest of its arguments in between: a call
    // that throws leaves no name reserved, and a taken name is still reported ahead of a bad element.
    private void ThrowIfFieldNameTaken(string name)
    {
        if (_fieldNames.Contains(name))
            throw new ArgumentException($"A field with the name '{name}' has already been added to this document.", nameof(name));
    }

    /// <summary>
    /// Sets the font of the text of the form: the value of a text field, the shown option of a
    /// choice field and the caption of a push button. The program is written whole, once, as a
    /// TrueType font with WinAnsiEncoding, under the name <c>Helv</c> in the form's default
    /// resources.
    /// </summary>
    /// <remarks>
    /// <b>Under a PDF/A or PDF/UA-1 claim a field that shows text needs this font.</b> Without it
    /// <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> and <see cref="PrepareForSigning"/> throw
    /// <see cref="InvalidOperationException"/>, because Helvetica is not embedded (ISO 19005-2,
    /// 6.2.11.4.1; ISO 14289-1, 7.21.4.1). A field with nothing to show, a check box and a radio
    /// button need no font. A space is shown.
    /// <para><b>A font that is not a TrueType font with a Windows Unicode <c>cmap</c> subtable is
    /// refused at this call</b> with <see cref="ArgumentException"/>: CFF outlines cannot be written
    /// as a simple TrueType font, and a reader finds the glyphs through platform 3, encoding 1
    /// (ISO 32000-2, 9.6.5.4).</para>
    /// <para><b>A font that may not be embedded is refused at the save under a claim.</b> That is an
    /// OS/2 <c>fsType</c> of Restricted License, or bitmaps only. Without a claim it is embedded.
    /// <b>Do not pass</b> a font whose license does not let you embed it, whatever its <c>fsType</c>
    /// says.</para>
    /// <para><b>A shown character the font has no glyph for is refused at the save</b>, with or
    /// without a claim, with <see cref="ArgumentException"/> (<c>ParamName</c> <c>value</c>). A
    /// field's text is still limited to WinAnsiEncoding, and with this font a character outside it
    /// is refused before anything is written. Under PDF/A a font whose PostScript name is longer
    /// than 127 bytes, holds a character above U+00FF or is not valid UTF-8 is refused at the save
    /// too.</para>
    /// <para>Under a claim, a field that no page shows counts too: one off its page or with no area.
    /// A field on a page of another document is not refused for a missing form font. With a form font
    /// the font is written, and its <c>fsType</c>, its name and its glyphs are checked as for any field.</para>
    /// <para>Of the outlines, this call checks that each <c>loca</c> range runs forwards inside <c>glyf</c> and that
    /// each composite glyph names glyphs that exist, without a cycle. It does not read the contents of a glyph, so a
    /// glyph cut short inside a sound range is accepted.</para>
    /// <para>A second call replaces the first; a call that is refused leaves the first font in place.
    /// The font is written only when the document has a text field, a choice field or a push button.
    /// With a form font the button marks are drawn as paths, with or without a claim. A font size
    /// written as zero is chosen with this font's widths. A variable font is written whole, with its
    /// variation tables, which <see cref="UseTrueTypeFont"/> leaves out; the outlines and widths the
    /// file refers to are those of its default instance.
    /// <c>Standard14Substitutes.GetFontProgram</c> of the <c>VellumPdf.Fonts.Standard14</c> package
    /// returns a font that can be passed here.</para>
    /// <para><b>Do not pass</b> a font whose <c>fsType</c> is 0x0004, Preview and Print embedding.
    /// OpenType 1.9.1 says a document that embeds such a font must be opened read-only, and a form is
    /// meant to be filled in. The font is accepted and the save does not report it.</para>
    /// <para>The whole program adds its compressed size to the file, about 200 KB for Liberation
    /// Sans, so that a viewer can draw what is typed into a field.</para>
    /// </remarks>
    /// <param name="fontData">The font file. It is copied, so the array can be reused.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fontData"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The font has no TrueType outlines or no Windows Unicode
    /// <c>cmap</c> subtable in format 4, its <c>head.unitsPerEm</c> is 0, or its PostScript name holds the
    /// null character.</exception>
    /// <exception cref="InvalidDataException">The font is malformed: among other things, a <c>loca</c> range
    /// that runs backwards or past <c>glyf</c>, a <c>loca</c> table that is too short, or a composite glyph
    /// that names a missing glyph or itself. For these outline faults the message says to pass an undamaged
    /// font.</exception>
    /// <exception cref="NotSupportedException">The font's <c>cmap</c> has no subtable this library reads, as for
    /// <see cref="UseTrueTypeFont"/>.</exception>
    /// <exception cref="InvalidOperationException">The document has already been written, or a required table is missing.</exception>
    /// <exception cref="ObjectDisposedException">The document is disposed.</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a PDF/A or PDF/UA-1 claim when the font's <c>fsType</c>
    /// says Restricted License or bitmaps only and the document has a field that takes text. Pass another font, or set
    /// <see cref="Conformance"/> to <see cref="PdfConformance.None"/>.</exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call: when the font has no glyph for a shown character
    /// (<c>ParamName</c> <c>value</c>), so pass a font that has it; and under PDF/A when its PostScript name cannot be
    /// written (<c>ParamName</c> <c>fontData</c>), so pass another font or set <see cref="Conformance"/> to
    /// <see cref="PdfConformance.None"/>.</exception>
    public void SetFormFont(byte[] fontData)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(fontData);
        if (_written)
            throw new InvalidOperationException(
                "This document has already been written; create a new PdfDocument to write again.");

        _formFont = new FormFont(fontData);
    }

    /// <summary>
    /// Adds an absolute-positioned text-input AcroForm field to <paramref name="page"/>.
    /// The field is serialised during <see cref="Save"/>.
    /// </summary>
    /// <remarks>
    /// <b>A name with a period is refused.</b> <see cref="AddTextField"/>, <see cref="AddCheckBox"/>, <see cref="AddChoiceField"/>,
    /// <see cref="AddRadioButtonGroup"/> and <see cref="AddPushButton"/> throw
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>name</c>) at the call, because the period
    /// separates the parts of a fully qualified field name and ISO 32000-2, 12.7.4.2 says a partial
    /// name shall not contain one; a reader would take <c>a.b</c> for the child <c>b</c> of a field
    /// <c>a</c> that does not exist.
    /// <para><b>No character of a name, value, option or caption is rewritten into another in the field
    /// dictionary.</b> <paramref name="name"/> and <paramref name="value"/> are written to
    /// <c>/T</c> and <c>/V</c> as PDF text strings (ISO 32000-2, 7.9.2), and the other field kinds
    /// write their names, options, selected option and caption the same way, to <c>/T</c>,
    /// <c>/Opt</c>, <c>/V</c> and <c>/MK /CA</c>. A string made only of U+0009, U+000A, U+000D,
    /// U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD is written one byte per character, unless
    /// it begins with U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other string, including one with a
    /// character above U+00FF or one of the control codes PDFDocEncoding leaves undefined (U+0000 to
    /// U+0008, U+000B, U+000C and U+000E to U+0017), is written as UTF-16BE with a byte order mark and
    /// reaches the file as passed.</para>
    /// <para>The appearance of a value, selected option or caption draws U+0000 to U+001F, U+007F
    /// and U+0080 to U+009F as a space each, so a carriage return and line feed are two spaces. The
    /// field keeps the characters. Any other character WinAnsiEncoding covers is drawn as its
    /// byte.</para>
    /// <para><b>A <paramref name="value"/> with a line break makes the field multi-line.</b> A
    /// field whose Multiline flag (bit 13) is clear holds a single line (ISO 32000-2, Table 231),
    /// so U+000A, U+000B, U+000C, U+000D or U+0085 in the value sets the flag, and the field is
    /// then multi-line for editing. <paramref name="options"/> is not changed. The appearance
    /// draws the value on one line.</para>
    /// <para><b>Under a PDF/A or PDF/UA-1 claim, a field that shows text is refused at the save without
    /// <see cref="SetFormFont"/>.</b> <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> and
    /// <see cref="PrepareForSigning"/> throw <see cref="InvalidOperationException"/>, because Helvetica is not
    /// embedded (ISO 19005-2, 6.2.11.4.1; ISO 14289-1, 7.21.4.1). An appearance with no character to show is
    /// written without a font operator, so an empty field needs no font. The same holds for a choice field with
    /// no options or whose shown option is empty, and a push button with an empty caption. A space is a character.
    /// A field on a page of another document is not refused for a missing font, as no page of this file shows it.</para>
    /// <para><b>Do not</b> count on that for a blank field that another program fills in, unless
    /// <see cref="SetFormFont"/> was called. Its <c>/DA</c> otherwise names Helvetica, and text drawn
    /// in that font leaves the file outside the same rule.</para>
    /// <para><b>Do not</b> pass a value with a line break without
    /// <see cref="FormFieldOptions.Multiline"/>. It is accepted today; version 3.0 may refuse
    /// it.</para>
    /// <para><b>Do not</b> pass a lone UTF-16 surrogate or U+001B. A lone surrogate is not a
    /// character and is written as U+FFFD. U+001B is written as it stands, and a reader takes
    /// U+001B inside a UTF-16BE string for the start of a language escape sequence (7.9.2.2.2).
    /// Version 3.0 will refuse both.</para>
    /// <para><b><paramref name="rect"/> may give any two opposite corners,</b> here and in
    /// <see cref="AddCheckBox"/>, <see cref="AddChoiceField"/>, <see cref="AddRadioButtonGroup"/> and
    /// <see cref="AddPushButton"/>. <c>/Rect</c> is written as given, and the appearance takes the
    /// absolute width and height. A rectangle with no area shows nothing.</para>
    /// <para><b>A NaN or infinite coordinate, or a width or height that is not finite, is refused</b>
    /// on any of the five. The call accepts it; the save throws <see cref="ArgumentException"/>. Then
    /// build a new document with the rectangle corrected.</para>
    /// <para><b>Under a PDF/A-2 claim a coordinate, width or height of magnitude above 3.403 ×
    /// 10^38 is refused</b> on any of the five: the save throws
    /// <see cref="InvalidOperationException"/> before writing, because ISO 19005-2, 6.1.13 allows
    /// no larger real and the file would not comply.</para>
    /// <para><b>A null value is refused.</b> The call throws <see cref="ArgumentNullException"/>
    /// (<c>ParamName</c> <c>value</c>); pass an empty string for a field with no text.</para>
    /// <para><b>Do not pass</b> a page of another document, or one built with the <see cref="PdfPage"/> constructor: the field is
    /// then on no page of this document, and nothing reports that unless the document is tagged and a structure element
    /// references the field. A later major refuses such a page.</para>
    /// <para><b>Under a PDF/A-2 claim a name or value over 32,767 bytes as written is refused by the save</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the name or value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="rect"/>, <paramref name="name"/> or <paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, holds a period, or already names a field of this document.</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the <paramref name="value"/> holds a character outside
    /// WinAnsiEncoding (<c>ParamName</c> <c>value</c>), because the appearance is drawn in that
    /// encoding, with or without <see cref="SetFormFont"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when a coordinate of <paramref name="rect"/> is NaN or infinite, or its width or height is not finite.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a coordinate, width or height of <paramref name="rect"/>, or a
    /// font size, beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a <see cref="PdfConformance.PdfUA1"/> claim when the field's widget is on a page and
    /// no <c>Form</c> element references it (<see cref="PdfStructElem.AddFormFieldReference(string)"/>) or it has no description
    /// (<see cref="FormFieldOptions.Description"/>, or that element's <see cref="PdfStructElem.AltText"/>): ISO 14289-1, 7.18.1 and 7.18.4.</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a PDF/A or PDF/UA-1 claim when the field shows text and
    /// <see cref="SetFormFont"/> was not called, or the form font may not be embedded. Call <see cref="SetFormFont"/>
    /// with a font that may, or set <see cref="Conformance"/> to <see cref="PdfConformance.None"/>.</exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the form font has no glyph for a character the field shows
    /// (<c>ParamName</c> <c>value</c>): call <see cref="SetFormFont"/> with a font that has it. Under PDF/A also when the
    /// form font's PostScript name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public void AddTextField(
        PdfPage page,
        string name,
        PdfRectangle rect,
        string value = "",
        FormFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfPartialNameHasPeriod(name);
        ArgumentNullException.ThrowIfNull(rect);
        ThrowIfFieldNameTaken(name);
        ArgumentNullException.ThrowIfNull(value);
        _fieldNames.Add(name);
        _formFields.Add(new PdfFormField.TextField(page, name, rect, value, options ?? new()));
    }

    /// <summary>
    /// Adds an absolute-positioned checkbox AcroForm field to <paramref name="page"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="name"/> is written to <c>/T</c> as a text string; the encoding rule and what
    /// not to pass, the refusal of a period, and the rule for the rectangle are those of
    /// <see cref="AddTextField"/>.
    /// <para><b>Do not pass</b> a page of another document, or one built with the <see cref="PdfPage"/> constructor: the field is
    /// then on no page of this document, and nothing reports that unless the document is tagged and a structure element
    /// references the field. A later major refuses such a page.</para>
    /// <para>The mark of the <c>Yes</c> state is the ZapfDingbats check mark. Under a PDF/A or
    /// PDF/UA-1 claim, or with a form font (<see cref="SetFormFont"/>), it is drawn as a path instead,
    /// because ZapfDingbats is not embedded, and the form's default resources then have no
    /// <c>ZaDb</c> entry.</para>
    /// <para><b>Under a PDF/A-2 claim a name over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the name over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="rect"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, holds a period, or already names a field of this document.</exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when a coordinate of <paramref name="rect"/> is NaN or infinite, or its width or height is not finite.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a coordinate, width or height of <paramref name="rect"/>, or a
    /// font size, beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a <see cref="PdfConformance.PdfUA1"/> claim when the box's widget is on a page and
    /// no <c>Form</c> element references it (<see cref="PdfStructElem.AddFormFieldReference(string)"/>) or it has no description
    /// (<see cref="FormFieldOptions.Description"/>, or that element's <see cref="PdfStructElem.AltText"/>): ISO 14289-1, 7.18.1 and 7.18.4.</exception>
    public void AddCheckBox(
        PdfPage page,
        string name,
        PdfRectangle rect,
        bool checkedState = false,
        FormFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfPartialNameHasPeriod(name);
        ArgumentNullException.ThrowIfNull(rect);
        ThrowIfFieldNameTaken(name);
        _fieldNames.Add(name);
        _formFields.Add(new PdfFormField.CheckBoxField(page, name, rect, checkedState, options ?? new()));
    }

    /// <summary>
    /// Adds an absolute-positioned dropdown or listbox AcroForm field to <paramref name="page"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="name"/>, each of <paramref name="options"/> and <paramref name="selected"/>
    /// are written to <c>/T</c>, <c>/Opt</c> and <c>/V</c> as text strings; the encoding rule and what
    /// not to pass, the refusal of a period, and the rule for the rectangle are those of
    /// <see cref="AddTextField"/>, and so is what a PDF/A or PDF/UA-1 claim means for an option that
    /// is shown.
    /// <para><b>A <paramref name="selected"/> value that is not one of <paramref name="options"/> is refused.</b>
    /// The call throws <see cref="ArgumentException"/> (<c>ParamName</c> <c>selected</c>), because
    /// <c>/V</c> is the text string naming the selected item as the <c>/Opt</c> array gives it
    /// (ISO 32000-2, 12.7.5.4) and the library never sets the Edit flag that would allow another value.
    /// The comparison is ordinal. When <paramref name="selected"/> is <see langword="null"/> the first
    /// option is written as <c>/V</c> and drawn; with no options <c>/V</c> is not written, which is the
    /// default of no item selected, and a non-null <paramref name="selected"/> is refused because no
    /// option can match it.</para>
    /// <para><b>A null element of <paramref name="options"/> is refused.</b> The call throws
    /// <see cref="ArgumentNullException"/> (<c>ParamName</c> <c>options</c>), because each item of
    /// <c>/Opt</c> is a text string (ISO 32000-2, 12.7.5.4).</para>
    /// <para><b>Do not</b> change <paramref name="options"/> after the call. The document keeps the
    /// list and reads it again at the save without repeating these checks, so a null added later
    /// makes the save throw <see cref="NullReferenceException"/>. After that refusal, correct the list and save
    /// again, or build a new document if the save reports that this one has already been written.</para>
    /// <para><b>Do not pass</b> a page of another document, or one built with the <see cref="PdfPage"/> constructor: the field is
    /// then on no page of this document, and nothing reports that unless the document is tagged and a structure element
    /// references the field. A later major refuses such a page.</para>
    /// <para><b>Under a PDF/A or PDF/UA-1 claim, one that shows text is refused at the save without
    /// <see cref="SetFormFont"/>,</b> as <see cref="AddTextField"/> says.</para>
    /// <para><b>Under a PDF/A-2 claim a name, option or selected value over 32,767 bytes as written is refused by the
    /// save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the name, an option or the selected value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="rect"/>, <paramref name="options"/> or <paramref name="name"/>, or an element of <paramref name="options"/>, is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, holds a period, or already names a field of this document, or <paramref name="selected"/> is not one of <paramref name="options"/> (<c>ParamName</c> <c>selected</c>).</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the drawn selected option holds a character outside
    /// WinAnsiEncoding (<c>ParamName</c> <c>value</c>), because the appearance is drawn in that
    /// encoding, with or without <see cref="SetFormFont"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when a coordinate of <paramref name="rect"/> is NaN or infinite, or its width or height is not finite.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a coordinate, width or height of <paramref name="rect"/>, or a
    /// font size, beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a <see cref="PdfConformance.PdfUA1"/> claim when the field's widget is on a page and
    /// no <c>Form</c> element references it (<see cref="PdfStructElem.AddFormFieldReference(string)"/>) or it has no description
    /// (<see cref="FormFieldOptions.Description"/>, or that element's <see cref="PdfStructElem.AltText"/>): ISO 14289-1, 7.18.1 and 7.18.4.</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a PDF/A or PDF/UA-1 claim when the field shows text and
    /// <see cref="SetFormFont"/> was not called, or the form font may not be embedded. Call <see cref="SetFormFont"/>
    /// with a font that may, or set <see cref="Conformance"/> to <see cref="PdfConformance.None"/>.</exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the form font has no glyph for a character the field shows
    /// (<c>ParamName</c> <c>value</c>): call <see cref="SetFormFont"/> with a font that has it. Under PDF/A also when the
    /// form font's PostScript name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public void AddChoiceField(
        PdfPage page,
        string name,
        PdfRectangle rect,
        IReadOnlyList<string> options,
        string? selected = null,
        bool combo = true,
        FormFieldOptions? fieldOptions = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfPartialNameHasPeriod(name);
        ArgumentNullException.ThrowIfNull(rect);
        ArgumentNullException.ThrowIfNull(options);
        if (selected is not null && !options.Contains(selected, StringComparer.Ordinal))
            throw new ArgumentException(
                $"The selected value '{selected}' is not one of the options. V names the selected item as the Opt array gives it (ISO 32000-2, 12.7.5.4).",
                nameof(selected));
        ThrowIfFieldNameTaken(name);
        var index = 0;
        foreach (var option in options)
        {
            if (option is null)
                throw new ArgumentNullException(nameof(options), $"The option at index {index} is null.");
            index++;
        }
        _fieldNames.Add(name);
        _formFields.Add(new PdfFormField.ChoiceField(page, name, rect, options, selected, combo, fieldOptions ?? new()));
    }

    /// <summary>
    /// Adds a radio button group AcroForm field. Each element of <paramref name="options"/>
    /// specifies the page, rectangle, and export value for one radio button widget.
    /// The optional <paramref name="selectedExportValue"/> sets the initially selected button;
    /// pass <see langword="null"/> to leave all buttons unselected (/V /Off).
    /// </summary>
    /// <remarks>
    /// <paramref name="name"/> is written to <c>/T</c> as a text string; the encoding rule and what
    /// not to pass, the refusal of a period, and the rule for the rectangle are those of
    /// <see cref="AddTextField"/>.
    /// <para><b>An export value is written as the name of its button's on state, except where a value
    /// in the group cannot be that name.</b> That is a value holding U+0000 or a character above
    /// U+00FF, or, under PDF/A-2b, 2u or 2a, a value longer than 127 bytes, one byte per character
    /// (ISO 19005-2, 6.1.13). The whole group then lists its export values in the field's <c>/Opt</c> array as text strings, in
    /// button order, and names each on state by the button's position counting from 0
    /// (ISO 32000-2, Table 230).</para>
    /// <para><b>In such a group <c>/V</c> and <c>/AS</c> hold the position, not the export value.</b>
    /// A program that reads <c>/V</c> without <c>/Opt</c> sees that number, and it can equal another
    /// button's export value: with <c>"1"</c> and <c>"\u6F22"</c> and the second selected,
    /// <c>/V</c> is <c>/1</c>. <c>/Opt</c> holds the export values (ISO 32000-2, 12.7.5.2.3).</para>
    /// <para><b>Do not</b> pass a lone UTF-16 surrogate or U+001B. Both are accepted today. A lone surrogate
    /// is written in <c>/Opt</c> as U+FFFD, and U+001B in a UTF-16BE string starts a language escape
    /// sequence (ISO 32000-2, 7.9.2.2.2).</para>
    /// <para><b>A <paramref name="selectedExportValue"/> that is not the export value of a button in
    /// the group is refused,</b> <c>Off</c> included. The call throws <see cref="ArgumentException"/>
    /// (<c>ParamName</c> <c>selectedExportValue</c>), because the parent's <c>/V</c> names the
    /// appearance state of the button that is on and shall also be that button's <c>/AS</c>
    /// (ISO 32000-2, 12.7.5.2.4); a value no button has leaves every button off under a <c>/V</c> that
    /// names none. The comparison is ordinal.</para>
    /// <para><b>Null, not <c>Off</c>, means no button is selected.</b> With <see langword="null"/> the
    /// NoToggleToOff flag (bit 15) is clear. A group with
    /// no button on is valid only when the flag is clear, because a set flag means exactly one button
    /// shall be selected at all times (ISO 32000-2, Table 229), so a reader may let the user switch the
    /// selected button off again. A group with a selected button sets the flag.</para>
    /// <para><b>A button with a null member is refused.</b> The call throws
    /// <see cref="ArgumentNullException"/> (<c>ParamName</c> <c>options</c>) for a null
    /// <see cref="RadioOption.Page"/>, <see cref="RadioOption.Rect"/> or
    /// <see cref="RadioOption.ExportValue"/>, a <see langword="default"/> <see cref="RadioOption"/>
    /// included. <c>Off</c> and a repeated export value are reported first, and two null export values
    /// count as repeated (<see cref="ArgumentException"/>).</para>
    /// <para><b>Do not</b> pass an empty export value. The call accepts it, and if it is still in the
    /// list at the save, the save throws <see cref="ArgumentException"/>. A group with <c>/Opt</c> refuses it too, so a value is not accepted or refused
    /// according to the other values in its group.</para>
    /// <para><b>Do not</b> change <paramref name="options"/> after the call. The document keeps the
    /// list and reads it again at the save without repeating these checks: a button added later with
    /// a null member or an empty export value makes the save throw (then correct the list and save again, or build a
    /// new document if the save reports that this one has already been written), one added later with the export value <c>Off</c> is written, and a repeat of the selected
    /// value turns both buttons on in a group without <c>/Opt</c>. With the selected button removed,
    /// a group with <c>/Opt</c> is written with no button on, and a group without it keeps a
    /// <c>/V</c> that names no button.</para>
    /// <para><b>Do not pass</b> a button whose <see cref="RadioOption.Page"/> is a page of another document, or one built with the
    /// <see cref="PdfPage"/> constructor: that button is then on no page of this document, and nothing reports that unless the
    /// document is tagged and a structure element references the button. A later major refuses such a page.</para>
    /// <para>The dot of a selected button is a ZapfDingbats character. Under a PDF/A or PDF/UA-1
    /// claim, or with a form font (<see cref="SetFormFont"/>), it is drawn as a path instead, as the
    /// mark of <see cref="AddCheckBox"/> is, and the group has no <c>/DA</c>.</para>
    /// <para><b>Under a PDF/A-2 claim a name or export value over 32,767 bytes as written is refused by the save</b>
    /// (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the name or an export value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="options"/>, or a member of one of its buttons, is <see langword="null"/>; <c>Off</c> and a repeated export value are reported first.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, holds a period, or already names a field of this document, <paramref name="options"/> is empty, an export value is <c>Off</c> or repeats within the group, or <paramref name="selectedExportValue"/> is not one of the export values (<c>ParamName</c> <c>selectedExportValue</c>).</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when an export value is empty.
    /// </exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when a coordinate of a button's rectangle is NaN or infinite, or its width or height is not finite.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a coordinate, width or height of a button's rectangle, or a font
    /// size, beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a <see cref="PdfConformance.PdfUA1"/> claim when a button is on a page and
    /// no <c>Form</c> element references it (<see cref="PdfStructElem.AddFormFieldReference(string, string)"/>) or it has no description
    /// (<see cref="FormFieldOptions.Description"/>, or that element's <see cref="PdfStructElem.AltText"/>): ISO 14289-1, 7.18.1 and 7.18.4.</exception>
    public void AddRadioButtonGroup(
        string name,
        IReadOnlyList<RadioOption> options,
        string? selectedExportValue = null,
        FormFieldOptions? fieldOptions = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfPartialNameHasPeriod(name);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Count == 0)
            throw new ArgumentException("A radio button group must have at least one option.", nameof(options));
        if (selectedExportValue is not null && !options.Any(o => string.Equals(o.ExportValue, selectedExportValue, StringComparison.Ordinal)))
            throw new ArgumentException(
                $"The selected export value '{selectedExportValue}' is not the export value of any button in the group. V names the appearance state of the button that is on (ISO 32000-2, 12.7.5.2.4).",
                nameof(selectedExportValue));
        ThrowIfFieldNameTaken(name);
        var exportValues = new HashSet<string>(StringComparer.Ordinal);
        foreach (var opt in options)
        {
            if (string.Equals(opt.ExportValue, "Off", StringComparison.Ordinal))
                throw new ArgumentException(
                    "Radio button export value 'Off' is reserved by PDF and cannot be used as an export value.",
                    nameof(options));
            if (!exportValues.Add(opt.ExportValue))
                throw new ArgumentException(
                    $"Duplicate radio button export value '{opt.ExportValue}' within the group.",
                    nameof(options));
        }
        // A second pass, so that two null export values still report as repeated.
        var index = 0;
        foreach (var opt in options)
        {
            if (opt.Rect is null)
                throw new ArgumentNullException(nameof(options), $"The button at index {index} has a null Rect.");
            if (opt.ExportValue is null)
                throw new ArgumentNullException(nameof(options), $"The button at index {index} has a null ExportValue.");
            if (opt.Page is null)
                throw new ArgumentNullException(nameof(options), $"The button at index {index} has a null Page.");
            index++;
        }
        // Built before the name is reserved: its constructor reads the list and can throw.
        var field = new PdfFormField.RadioGroupField(name, options, selectedExportValue, fieldOptions ?? new());
        _fieldNames.Add(name);
        _formFields.Add(field);
    }

    /// <summary>
    /// Adds a push button AcroForm field to <paramref name="page"/>.
    /// The button displays <paramref name="caption"/> centred in the widget rectangle.
    /// </summary>
    /// <remarks>
    /// <paramref name="name"/> and <paramref name="caption"/> are written to <c>/T</c> and
    /// <c>/MK /CA</c> as text strings; the encoding rule and what not to pass, the refusal of a period, and the rule for the
    /// rectangle are those of <see cref="AddTextField"/>, and so is what a PDF/A or PDF/UA-1 claim
    /// means for a caption.
    /// <para>Under PDF/A-2b, 2u and 2a, <c>/AP /N</c> is a subdictionary whose one state, <c>Off</c>, is the appearance,
    /// and <c>/AS</c> names it (ISO 19005-2, 6.3.3). Otherwise <c>/N</c> is the appearance stream itself.</para>
    /// <para><b>Do not pass</b> a page of another document, or one built with the <see cref="PdfPage"/> constructor: the field is
    /// then on no page of this document, and nothing reports that unless the document is tagged and a structure element
    /// references the field. A later major refuses such a page.</para>
    /// <para><b>Under a PDF/A or PDF/UA-1 claim, one that shows text is refused at the save without
    /// <see cref="SetFormFont"/>,</b> as <see cref="AddTextField"/> says.</para>
    /// <para><b>Under a PDF/A-2 claim a name or caption over 32,767 bytes as written is refused by the save</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call, under a PDF/A-2 claim,
    /// for the name or caption over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="rect"/>, <paramref name="caption"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, holds a period, or already names a field of this document.</exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the <paramref name="caption"/> holds a character outside
    /// WinAnsiEncoding (<c>ParamName</c> <c>value</c>), because the appearance is drawn in that
    /// encoding, with or without <see cref="SetFormFont"/>.
    /// </exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when a coordinate of <paramref name="rect"/> is NaN or infinite, or its width or height is not finite.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a coordinate, width or height of <paramref name="rect"/>, or a
    /// font size, beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a <see cref="PdfConformance.PdfUA1"/> claim when the button's widget is on a page and
    /// no <c>Form</c> element references it (<see cref="PdfStructElem.AddFormFieldReference(string)"/>) or it has no description
    /// (<see cref="FormFieldOptions.Description"/>, or that element's <see cref="PdfStructElem.AltText"/>): ISO 14289-1, 7.18.1 and 7.18.4.</exception>
    /// <exception cref="InvalidOperationException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, under a PDF/A or PDF/UA-1 claim when the button shows text and
    /// <see cref="SetFormFont"/> was not called, or the form font may not be embedded. Call <see cref="SetFormFont"/>
    /// with a font that may, or set <see cref="Conformance"/> to <see cref="PdfConformance.None"/>.</exception>
    /// <exception cref="ArgumentException">Raised from <see cref="Save(System.IO.Stream)"/>, <see cref="SaveAsync"/> or
    /// <see cref="PrepareForSigning"/>, not from this call, when the form font has no glyph for a character the button shows
    /// (<c>ParamName</c> <c>value</c>): call <see cref="SetFormFont"/> with a font that has it. Under PDF/A also when the
    /// form font's PostScript name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public void AddPushButton(
        PdfPage page,
        string name,
        PdfRectangle rect,
        string caption,
        FormFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfPartialNameHasPeriod(name);
        ArgumentNullException.ThrowIfNull(rect);
        ArgumentNullException.ThrowIfNull(caption);
        ThrowIfFieldNameTaken(name);
        _fieldNames.Add(name);
        _formFields.Add(new PdfFormField.PushButtonField(page, name, rect, caption, options ?? new()));
    }

    /// <summary>
    /// Configures AES-256 encryption (Standard security handler V=5, R=6) for this document.
    /// Must be called before <see cref="Save"/>. When called, <see cref="Save"/> will:
    /// <list type="bullet">
    ///   <item>Generate the /Encrypt dictionary and write it as an unencrypted indirect object.</item>
    ///   <item>Encrypt all string and stream content in the document body.</item>
    ///   <item>Add /Encrypt to the trailer (unencrypted).</item>
    /// </list>
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="settings"/> has an empty <see cref="PdfEncryptionSettings.OwnerPassword"/>
    /// beside a non-empty <see cref="PdfEncryptionSettings.UserPassword"/>.
    /// </exception>
    public void Encrypt(PdfEncryptionSettings settings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(settings);
        StandardSecurityHandler.ThrowIfOwnerPasswordWouldBeIgnored(settings);
        _encryptionSettings = settings;
    }

    /// <summary>
    /// The checks every save makes before it touches the document or the destination, and the ones a
    /// caller that lays pages out first must make before it starts: that the document is not
    /// disposed, not already written, that there is somewhere to write and that it can be written to.
    /// Called by the layout engine ahead of layout, because layout appends pages to this
    /// document and a refusal that came after it would leave the pages behind.
    /// </summary>
    /// <param name="destination">Where the PDF will be written.</param>
    /// <param name="pagesKnown">
    /// Whether the document's pages are already there, which is true for a document that holds its
    /// pages and for a layout engine with nothing to lay out. Then a document with no pages is
    /// reported ("The document has no pages.") before the destination is looked at, as <see cref="Save"/> does. A layout engine about to add pages passes <see langword="false"/>.
    /// </param>
    /// <param name="asynchronous">
    /// Whether the save is one of the <c>SaveAsync</c> overloads, which throw the stream's own
    /// exception types for a destination that cannot be written to.
    /// </param>
    internal void EnsureCanSave(Stream destination, bool pagesKnown = true, bool asynchronous = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(destination);

        if (_written)
            throw new InvalidOperationException(
                "This document has already been written; create a new PdfDocument to write again.");

        if (pagesKnown && _pages.Count == 0)
            throw new InvalidOperationException("The document has no pages.");

        // Checked here and not left to PdfWriter's constructor: that runs after _written is set, so
        // an unusable stream would burn the document. A synchronous linearized save has no such
        // constructor: it serialises in memory and gives the destination one real Write at the end,
        // so the stream itself decides what an unwritable destination does, as it always did.
        if (!destination.CanWrite && (asynchronous || !Linearize))
        {
            // An asynchronous save fails inside the copy into the stream, so the type is the stream's
            // own: NotSupportedException for one that cannot be written to, and ObjectDisposedException
            // for one that does not report CanRead, which is how a closed one answers. The synchronous
            // saves throw ArgumentException from the writer's constructor.
            if (asynchronous)
            {
                if (!destination.CanRead)
                    throw new ObjectDisposedException(destination.GetType().FullName);
                throw new NotSupportedException("Stream does not support writing.");
            }

            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }
    }

    /// <summary>
    /// Refuses option combinations a save cannot honour. Like <see cref="EnsureCanSave"/> it is run
    /// ahead of layout by the layout engine, so a document with a bad combination fails before any
    /// page is appended and can be corrected and saved again.
    /// </summary>
    internal void ValidateSaveOptions()
    {
        if (UseObjectStreams && _encryptionSettings is not null)
            throw new NotSupportedException(
                "UseObjectStreams cannot be combined with Encrypt(). " +
                "Object-stream encryption is not supported. Remove one of these options.");

        // PDF/A prohibits encryption (ISO 19005-2 §6.1.3, File trailer). Fail fast rather than emit
        // a document that claims conformance but can never validate. PDF/UA-1 is a
        // separate conformance family (ISO 14289-1) with no such prohibition, so it gets
        // its own check below instead. Written as "not (None or PdfUA1)" rather than an
        // allow-list of the PDF/A members: the allow-list reads the same today, but it is
        // fail-open against a future PdfConformance case (e.g. PdfA3b) that would fall
        // through both this guard and the PDF/UA-1 one below undetected.
        if (Conformance is not (PdfConformance.None or PdfConformance.PdfUA1)
            && _encryptionSettings is not null)
            throw new InvalidOperationException(
                "PDF/A prohibits encryption (ISO 19005-2 §6.1.3). " +
                "Remove Encrypt() or clear Conformance before calling Save().");

        // PDF/UA-1 does not prohibit encryption, but it requires that content remain
        // extractable for assistive technology (ISO 14289-1 §7.16). The written /P bit 10
        // is always 1 regardless of PdfPermissions.Extract (ISO 32000-2 Table 22: the
        // restriction it expressed is deprecated in PDF 2.0 and writers shall always set the
        // bit), so this guard checks the caller's declared intent, not the emitted bit.
        // Omitting Extract from PdfEncryptionSettings.Permissions says "do not allow
        // accessibility extraction" even though the bit written no longer records that, so
        // reject rather than silently let the mismatch through: Permissions defaults to All
        // (which already includes Extract), so this only fires when the caller made an
        // explicit, narrower permission choice that contradicts what PDF/UA-1 requires.
        if (Conformance == PdfConformance.PdfUA1
            && _encryptionSettings is { } uaEncryptionSettings
            && (uaEncryptionSettings.Permissions & PdfPermissions.Extract) == 0)
            throw new InvalidOperationException(
                "PDF/UA-1 requires content extraction for assistive technology (ISO 14289-1 §7.16). " +
                "Add PdfPermissions.Extract to PdfEncryptionSettings.Permissions before calling Save().");

        if (Linearize && UseObjectStreams)
            throw new NotSupportedException(
                "Linearize cannot be combined with UseObjectStreams. " +
                "This version of linearization uses the classic cross-reference table only. Remove one of these options.");

        if (Linearize && _encryptionSettings is not null)
            throw new NotSupportedException(
                "Linearize cannot be combined with Encrypt(). " +
                "Linearization computes byte offsets over the cleartext layout. Remove one of these options.");
    }

    /// <summary>Writes a complete PDF file to <paramref name="destination"/>.</summary>
    /// <remarks>
    /// <b>With <see cref="Linearize"/> set, <paramref name="destination"/> is not checked up front.</b>
    /// The document is serialised in memory and then given to the stream in one <c>Write</c> call, so a
    /// destination that cannot be written to throws what its own <c>Write</c> throws:
    /// <see cref="ObjectDisposedException"/> for a closed <see cref="MemoryStream"/>,
    /// <see cref="NotSupportedException"/> for a read-only one, <see cref="IOException"/> for one that
    /// throws it. A stream that reports <c>CanWrite</c> false but accepts the write receives the PDF.
    /// A failure at that write comes after serialisation, so the document counts as written and a
    /// second save throws <see cref="InvalidOperationException"/>, as for any failure once writing
    /// has begun.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">
    /// The document has been disposed, or <see cref="Linearize"/> is set and
    /// <paramref name="destination"/> is a closed stream whose <c>Write</c> throws it.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="destination"/> is <see langword="null"/>. It is also raised by this call, not
    /// from the call that stored the null, for a <see langword="null"/> value in a
    /// <see cref="PdfDictionary"/> that is written (<c>ParamName</c> <c>value</c>) and for a
    /// <see langword="null"/> child of a <see cref="PdfStructElem"/> reachable from the structure tree
    /// of a tagged document (<c>ParamName</c> <c>child</c>); see <see cref="PdfDictionary.Set(PdfName, PdfObject)"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="destination"/> cannot be written to, which includes a stream that was already
    /// closed, unless <see cref="Linearize"/> is set; see the remarks. It is also thrown, naming the
    /// handle, when a page was registered with an <see cref="EmbeddedFontHandle"/> from another
    /// document and this document defines no font under its resource name; see
    /// <see cref="RegisterEmbeddedFontUsage"/>. Under a PDF/A
    /// <see cref="Conformance"/> it is also thrown, before anything is written, for an embedded font whose name, with the
    /// subset tag that is written, is longer than 127 bytes, holds a character above U+00FF or is written as bytes that
    /// are not valid UTF-8 (ISO 19005-2, 6.1.8 and 6.1.13; <c>ParamName</c> <c>handle</c>), for an image or colour-space
    /// resource name or a marked-content tag longer than 127 bytes (<c>ParamName</c> <c>resourceName</c> or <c>tag</c>),
    /// and for a <see cref="PdfStructElem.TableHeaderScope"/> longer than 127 bytes in a tagged document (<c>ParamName</c>
    /// <c>value</c>), for a <c>Lang</c> or <c>ActualText</c> string over 32,767 bytes (<c>ParamName</c> <c>lang</c> or
    /// <c>actualText</c>) or an artifact <c>BBox</c> number beyond 3.403 × 10^38 (<c>bbox</c>) that a <see cref="PdfCanvas"/>
    /// wrote in a property list (ISO 19005-2, 6.1.13). The document stays usable: clear <see cref="Conformance"/>
    /// and save again. It is also thrown when a form field's drawn value,
    /// selected option or caption holds a character outside WinAnsiEncoding (<c>ParamName</c>
    /// <c>value</c>); see <see cref="AddTextField"/>.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// <see cref="UseObjectStreams"/> is combined with <see cref="Encrypt"/>, or <see cref="Linearize"/>
    /// is set and the <c>Write</c> of <paramref name="destination"/> throws it, as a read-only
    /// <see cref="MemoryStream"/> does.
    /// </exception>
    /// <exception cref="IOException">
    /// <see cref="Linearize"/> is set and <paramref name="destination"/> throws it from <c>Write</c>;
    /// see the remarks.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A PDF/A <see cref="Conformance"/> is set together with <see cref="Encrypt"/>, or
    /// <see cref="Conformance"/> is <see cref="PdfConformance.PdfUA1"/> together with
    /// <see cref="Encrypt"/> settings that omit <see cref="PdfPermissions.Extract"/>, or a
    /// registered form field's <see cref="FormFieldOptions.FontSize"/> is not finite. That
    /// property's boundary documentation names the value and the field. It is also thrown when the
    /// document has no pages ("The document has no pages."), and when an array, dictionary, stream or
    /// structure element in the document holds itself, directly or through others, so it cannot be
    /// written. It is also thrown, before anything is written, when a link on one of the document's
    /// pages sets <see cref="PdfLinkAnnotation.DestName"/> and no <see cref="AddNamedDestination"/>
    /// call added that name, and when a range added by <see cref="AddPageLabelRange"/> starts at or
    /// after the page count. The message names the destination and the 1-based page, or the index
    /// and the page count. The document stays usable: add the destination or the page and save
    /// again.
    /// <para><b>A marked-content identifier on a page the document does not hold is refused the same way.</b> For a tagged
    /// document, a structure element with an <see cref="PdfStructElem.Mcid"/> of 0 or more whose
    /// <see cref="PdfStructElem.Page"/> is set to a page that is not one of the document's pages makes this call throw before anything is written,
    /// because the element's <c>/Pg</c> names the page its identifier is on (ISO 32000-2, 14.7.5.2; ISO 32000-1, 14.7.4.2)
    /// and that page is not in the file, so the file would not comply. Set the property to one of the document's pages, or
    /// <see cref="PdfStructElem.Mcid"/> to -1 if the element has no marked content, and save again.</para>
    /// <para><b>A structure kid the document cannot resolve is refused the same way.</b> For a tagged document, a structure
    /// element that holds a kid added with <see cref="PdfStructElem.AddMarkedContent"/>,
    /// <see cref="PdfStructElem.AddLinkReference"/> or <see cref="PdfStructElem.AddFormFieldReference(string)"/> makes this call
    /// throw, before anything is written, for a page that is not one of the document's pages, a link not registered once on its
    /// page, a form field reference that does not name one widget on a page of the document, an annotation or an MCID claimed by
    /// two elements, such an element reached as its own ancestor, an <see cref="PdfStructElem.Mcid"/> set after kids
    /// were added, and the <c>Form</c> and PDF/UA-1 link rules those members list. The message names a structure element type,
    /// except the one for a cycle that no element with such a kid is on; do not rely on it to name the kid. Registering the link, adding the field or setting <see cref="PdfStructElem.Mcid"/> back
    /// to -1 fixes those three refusals on the same document. For the rest the structure is built again, because no member
    /// removes a kid.</para>
    /// <para><b>A structure element under two parents, or twice under one, is refused the same way,</b> with or without
    /// such a kid: an element has one parent (ISO 32000-2, 14.7.2, Table 355; ISO 32000-1, 14.7.2, Table 323, <c>/P</c>).
    /// The message names the element's type, and its <see cref="PdfStructElem.AltText"/> where set. A tree that also holds a
    /// null child or a cycle, with no such kid on or below the shared element, gets that refusal instead, also before anything
    /// is written.</para>
    /// <para>Under a PDF/A-2 <see cref="Conformance"/> it is also thrown, before anything is
    /// written, for a value over a limit of ISO 19005-2, 6.1.13, since the file would not comply: a
    /// page side outside 3 to 14,400 units; a number beyond 3.403 × 10^38 written by a
    /// <see cref="PdfCanvas"/> in an operator, a gradient or an opacity (an artifact's <c>BBox</c>
    /// throws <see cref="ArgumentException"/> instead, as above) or held by a page, link, outline
    /// entry, form field or <see cref="PdfStructElem.BoundingBox"/>; <c>q</c>
    /// nested more than 28 deep; or a resource name over 127 bytes, written by a canvas or given to
    /// <see cref="PdfCanvas.SetFont"/>.</para>
    /// <para>Drawing the page again on a new canvas replaces the numbers, the <c>q</c> operators and
    /// the names in its content. It does not remove a font name given to <c>SetFont</c>, and a
    /// gradient or opacity value can stay on the page. For those, and for a page, link, outline entry
    /// or form field, build a new document, or clear <see cref="Conformance"/>. A
    /// <see cref="PdfStructElem.BoundingBox"/> can be set again on the same document.</para>
    /// <para><b>A string over 32,767 bytes as written is refused under a PDF/A-2 <see cref="Conformance"/></b> (ISO
    /// 19005-2, 6.1.13): a document information entry, <see cref="Language"/>, an output intent string, an outline
    /// title, a link's URI as percent-encoded, a form field's name, value, choice, caption or export value, and, in a
    /// tagged document, a structure element's <c>AltText</c> or <c>Language</c>. The bytes are those of the string
    /// before escapes: two a UTF-16 code unit and two more in UTF-16BE, one a character otherwise. An outline title,
    /// a document information entry or an <c>AltText</c> whose UTF-16BE form is over the limit is written one byte a
    /// character when it holds only the characters <see cref="SetPdfAOutputIntent"/> names for that form. Nothing is
    /// written and the document can be saved again with a shorter value; an outline entry, a link or a form field
    /// cannot be removed, so for those build a new document. A string a <see cref="PdfCanvas"/> shows is not refused:
    /// it is written as several <c>Tj</c> operators. Content bytes set on a page (<see cref="PdfPage.ContentBytes"/>)
    /// are not read or divided.</para>
    /// <para><b>More than 8,388,607 indirect objects are refused under the same claim</b> (ISO 19005-2, 6.1.13). The
    /// count is known only once the document is built, so nothing is written but <b>this document cannot be saved
    /// again</b>: build a new one. Objects the signing package adds to a prepared file afterwards are not
    /// counted.</para>
    /// <para><b>A form field that is not tagged and described is refused under <see cref="PdfConformance.PdfUA1"/>.</b> Each widget on
    /// a page has to be referenced by a <c>Form</c> element and have a description, as <see cref="AddTextField"/> says (ISO 14289-1,
    /// 7.18.1 and 7.18.4). A widget whose rectangle misses the page box or only touches it is exempt. Nothing is written. On the
    /// same document you can register the element, set its <see cref="PdfStructElem.AltText"/>, or set <see cref="Conformance"/>
    /// to <see cref="PdfConformance.None"/>, and save again. <see cref="FormFieldOptions.Description"/> is set when the field is
    /// added, so using it needs a new document.</para>
    /// <para><b>A link that no <c>Link</c> element references is refused under <see cref="PdfConformance.PdfUA1"/></b> (ISO
    /// 14289-1, 7.18.5). Every link registered on one of the document's pages has to be referenced with
    /// <see cref="PdfStructElem.AddLinkReference"/> by an element that <see cref="RegisterStructElem"/> put in the tree,
    /// directly or below another. A link with <see cref="PdfAnnotationFlags.Hidden"/> set, and one whose rectangle misses the
    /// page box, is exempt (7.18.1); the library counts a rectangle that only touches the box as outside it, which is its
    /// reading and not the clause's text. Nothing is written. A link that has <c>Contents</c> and is registered
    /// once can be referenced and the document saved again; for the others a new document is needed.</para>
    /// </exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A-2 claim, a link has annotation flags that ISO 19005-2,
    /// 6.3.2 does not allow; see <see cref="PdfLinkAnnotation.Flags"/>. Nothing is written.</exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A or PDF/UA-1 claim, a form field shows text and
    /// there is no <see cref="SetFormFont"/>, or the form font may not be embedded; see <see cref="SetFormFont"/> for a
    /// field on a page of another document.</exception>
    /// <exception cref="ArgumentException">The form font has no glyph for a shown character (<c>ParamName</c>
    /// <c>value</c>), or under PDF/A its name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public void Save(Stream destination)
    {
        EnsureCanSave(destination);

        if (_pages.Count == 0)
            throw new InvalidOperationException("The document has no pages.");

        ValidateSaveOptions();
        RefuseUndefinedForeignFonts();
        RefuseUnresolvedNavigation();
        RefuseUnresolvableStructure();
        RefuseUntaggedLinks();
        RefuseUnwritableNames();
        RefuseLimits();
        RefuseUntaggedOrUnnamedWidgets();
        RefuseUnusableFormFont();
        RefuseLinkFlags();

        // All preconditions passed — mark written only now, so a recoverable precondition
        // failure (no pages, incompatible options) leaves the document usable for a retry.
        _written = true;

        // Linearized path buffers everything internally; the shared writer/xref/header are
        // not used for the linearized branch but are still needed to build the object graph.
        // Its header goes to a throwaway stream; the real one is written inside WriteLinearized.
        var writer = Linearize
            ? new PdfWriter(new MemoryStream())
            : new PdfWriter(destination);
        var xref = new CrossReferenceBuilder();
        var registry = new PdfObjectRegistry();

        // ── Pre-allocate references for page-tree and catalog (forward refs) ──

        // Reserves object numbers in a single pass so each page dict can reference
        // the page-tree before it is written.

        // Content streams: one per page
        var pageContentRefs = new PdfIndirectReference[_pages.Count];
        for (var i = 0; i < _pages.Count; i++)
            pageContentRefs[i] = registry.Reserve();

        // Page dict refs
        var pageDictRefs = new PdfIndirectReference[_pages.Count];
        for (var i = 0; i < _pages.Count; i++)
            pageDictRefs[i] = registry.Reserve();

        // Page tree ref (reserved now so page dicts can reference it)
        var pageTreeRef = registry.Reserve();

        // Info dict ref
        var infoRef = registry.Reserve();

        // Catalog ref
        var catalogRef = registry.Reserve();

        // ── Fill content stream values ─────────────────────────────────────
        for (var i = 0; i < _pages.Count; i++)
        {
            registry.SetValue(pageContentRefs[i], new PdfStream(_pages[i].ContentToSave(PdfALimits.Applies(Conformance))));
        }

        // ── Register image XObjects (deduplicated by image identity) ───────
        // The same image instance used on multiple pages is written once and shared.
        var imageRefs = new Dictionary<PdfImageXObject, PdfIndirectReference>(ReferenceEqualityComparer.Instance);
        foreach (var page in _pages)
        {
            if (!_pageImages.TryGetValue(page, out var images)) continue;
            foreach (var (img, name) in images)
            {
                if (!imageRefs.TryGetValue(img, out var imgObjRef))
                {
                    // Allocate SMask first (if any) so its ref is known when building the image stream.
                    PdfIndirectReference? sMaskRef = null;
                    if (img.SMask is not null)
                    {
                        var sMaskObjRef = registry.Reserve();
                        var sMaskStream = img.SMask;
                        sMaskStream.Dictionary
                            .Set(PdfName.Type, new PdfName("XObject"))
                            .Set(PdfName.Subtype, new PdfName("Image"))
                            .Set(new PdfName("Width"), new PdfInteger(img.Width))
                            .Set(new PdfName("Height"), new PdfInteger(img.Height))
                            .Set(new PdfName("ColorSpace"), new PdfName("DeviceGray"))
                            .Set(new PdfName("BitsPerComponent"), new PdfInteger(img.SMaskBitsPerComponent));
                        registry.SetValue(sMaskObjRef, sMaskStream);
                        sMaskRef = sMaskObjRef;
                    }

                    // Allocate JBIG2Globals side-stream (if any) so its ref is known.
                    PdfIndirectReference? jbig2GlobalsRef = null;
                    if (img.Jbig2Globals is not null)
                    {
                        var globalsObjRef = registry.Reserve();
                        registry.SetValue(globalsObjRef, new PdfStream(img.Jbig2Globals));
                        jbig2GlobalsRef = globalsObjRef;
                    }

                    imgObjRef = registry.Reserve();
                    registry.SetValue(imgObjRef, img.BuildStreamWithSMaskAndJbig2Globals(sMaskRef, jbig2GlobalsRef));
                    imageRefs[img] = imgObjRef;
                }
                page.RegisterXObject(name, imgObjRef);
            }
        }

        // ── Materialise ICC colour spaces ──────────────────────────────────
        MaterializeIccColorSpaces(registry);

        // ── Register Standard-14 fonts as shared indirect objects ─────────
        RegisterStandard14Fonts(registry);

        // ── Embed TrueType fonts (Type0/CIDFontType2) ─────────────────────
        // Build the full font object graph for each embedded font, then register
        // the Type0 reference on every page that used the font.
        //
        // Object graph per font (ref chain):
        //   Type0 dict → DescendantFonts array → CIDFontType2 dict → FontDescriptor → FontFile2
        //   Type0 dict → ToUnicode stream
        MergeForeignFontUsage();
        var subsetTags = NewSubsetTagSet();
        foreach (var handle in _embeddedFonts)
        {
            var emb = handle.Embedder;

            // Reserve all indirect references first (forward-reference pattern)
            var fontFileRef = registry.Reserve();   // FontFile2 stream
            var descriptorRef = registry.Reserve(); // FontDescriptor dict
            var cidFontRef = registry.Reserve();    // CIDFontType2 dict
            var toUnicodeRef = registry.Reserve();  // ToUnicode CMap stream
            var type0Ref = registry.Reserve();      // Type0 font dict

            // Set values (subset is built here — all glyphs have been registered by Draw)
            if (subsetTags is not null) emb.ChooseSubsetTag(subsetTags, handle.FontHash);
            registry.SetValue(fontFileRef, emb.BuildFontFileStream());
            if (subsetTags is not null && emb.ReservesSubsetTag) subsetTags.Add(emb.SubsetTagInUse);
            registry.SetValue(descriptorRef, emb.BuildFontDescriptor(fontFileRef));
            registry.SetValue(cidFontRef, emb.BuildCidFontDictionary(descriptorRef));

            // /DescendantFonts is written as an inline array inside the Type0 dict (PDF/A-compliant).
            registry.SetValue(toUnicodeRef, emb.BuildToUnicodeCMap(Conformance));
            registry.SetValue(type0Ref, emb.BuildFontDictionary(cidFontRef, toUnicodeRef));

            // Register on each page that used this font
            foreach (var page in _pages)
            {
                if (!_pageEmbeddedFonts.TryGetValue(page, out var usedNames)) continue;
                if (!usedNames.Contains(handle.ResourceName)) continue;
                page.RegisterFontRef(handle.ResourceName, type0Ref);
            }
        }

        // ── Build page→ref lookup (used by annotations and outlines) ─────
        var pageRefMap = new Dictionary<PdfPage, PdfIndirectReference>(_pages.Count);
        for (var i = 0; i < _pages.Count; i++)
            pageRefMap[_pages[i]] = pageDictRefs[i];

        // What the structure tree may reference: the link and widget objects below keep their numbers, and the
        // tree adds /StructParent to them afterwards. Nothing is kept for a document that is not tagged.
        var annotationPlan = Tagged ? new StructureAnnotationPlan() : null;

        // ── Write link annotations as indirect objects ─────────────────────
        // For each page that has annotations, build each annotation dict as an
        // indirect object and call AddAnnotation so the page dict gets /Annots.
        foreach (var page in _pages)
        {
            if (!_pageAnnotations.TryGetValue(page, out var annots)) continue;
            foreach (var annot in annots)
            {
                PdfIndirectReference? destRef = annot.DestPage is not null
                    ? pageRefMap.GetValueOrDefault(annot.DestPage)
                    : null;
                var annotDict = annot.BuildDictionary(destRef);
                var annotRef = registry.Reserve();
                registry.SetValue(annotRef, annotDict);
                page.AddAnnotation(annotRef);
                if (annotationPlan is not null)
                    annotationPlan.Links[(page, annot)] = (annotRef, annotDict);
            }
        }

        // ── Build structure tree (tagged PDF) ─────────────────────────────
        // MUST happen before the page-dict build so that page.StructParentsKey is set
        // before BuildDictionary is called (otherwise /StructParents is never written).
        // Not gated on the tree being non-empty: a Tagged document with nothing tagged still
        // needs its /StructTreeRoot, or it advertises a structure tree it does not have (#120).
        PdfIndirectReference? structTreeRootRef = null;
        if (Tagged)
        {
            FillWidgetPages(annotationPlan!);
            structTreeRootRef = _structureTree.Build(registry, pageRefMap, annotationPlan, out var pageStructParents);
            annotationPlan!.WriteLinkKeys();
            // Stamp /StructParents on each page that has tagged content.
            foreach (var (page, key) in pageStructParents)
                page.StructParentsKey = key;
        }

        // ── Build AcroForm (interactive form fields) ──────────────────────
        // MUST happen before page dicts are built so that page.AddAnnotation()
        // calls populate _annots before BuildDictionary consumes them.
        var helveticaForForms = UseFont(Standard14.Helvetica);
        var acroFormDict = AcroFormBuilder.Build(_formFields, registry, pageRefMap, helveticaForForms, Conformance, annotationPlan, _formFont);
        annotationPlan?.ResolveWidgetReferences();

        // ── Fill page dict values ──────────────────────────────────────────
        for (var i = 0; i < _pages.Count; i++)
        {
            var dict = _pages[i].BuildDictionary(
                pageTreeRef, pageContentRefs[i], structureTabOrder: Conformance == PdfConformance.PdfUA1);
            registry.SetValue(pageDictRefs[i], dict);
        }

        // ── Fill page tree value ───────────────────────────────────────────
        var kids = new PdfArray(pageDictRefs.Cast<PdfObject>());
        var pageTree = new PdfDictionary()
            .Set(PdfName.Type, PdfName.Pages)
            .Set(PdfName.Kids, kids)
            .Set(PdfName.Count, _pages.Count);
        registry.SetValue(pageTreeRef, pageTree);

        // ── Fill info dict value ───────────────────────────────────────────
        registry.SetValue(infoRef, Info.BuildDictionary(PdfALimits.Applies(Conformance)));

        // ── Build XMP metadata stream ──────────────────────────────────────
        var ts = Timestamp ?? DateTimeOffset.UtcNow;
        var xmpBytes = XmpMetadataWriter.BuildPacket(Info, Conformance, ts, Language);
        var metadataStream = new UncompressedPdfStream(xmpBytes);
        metadataStream.Dictionary
            .Set(PdfName.Type, new PdfName("Metadata"))
            .Set(PdfName.Subtype, new PdfName("XML"));
        var metadataRef = registry.Reserve();
        registry.SetValue(metadataRef, metadataStream);

        // ── Build sRGB ICC OutputIntent (PDF/A-2 §6.2.3) ─────────────────
        // §6.2.4.3 is what makes an output intent mandatory, and only when the file uses
        // uncalibrated device colour. Emitting an /OutputIntents array with a GTS_PDFA1 entry
        // referencing an sRGB ICC stream unconditionally satisfies that without having to detect
        // device colour use, which is why this does not test for it.
        PdfIndirectReference? outputIntentsRef = null;
        if (Conformance != PdfConformance.None)
            outputIntentsRef = BuildOutputIntents(registry);

        // ── Build document /ID (MD5 over title + producer + page count + timestamp) ─
        var documentId = _documentId ?? ComputeDocumentId(ts);

        // ── Build /Encrypt dictionary (AES-256, V5/R6) and arm the encryptor ──
        // The /Encrypt object itself MUST be written BEFORE calling WriteAll,
        // and MUST be written with writer.Encryptor == null (not encrypted).
        // All other objects (written by WriteAll below) will be encrypted.
        PdfIndirectReference? encryptRef = null;
        if (_encryptionSettings is { } encSettings)
        {
            var handler = new StandardSecurityHandler(encSettings);
            encryptRef = registry.Reserve();
            var encDict = BuildEncryptDictionary(handler, encSettings);
            registry.SetValue(encryptRef, encDict);
            // Arm the writer — all strings/streams from WriteAll onward are encrypted.
            writer.Encryptor = handler;
        }

        // ── Build outline tree (bookmarks) ────────────────────────────────
        PdfIndirectReference? outlinesRef = null;
        if (_outlineEntries.Count > 0)
            outlinesRef = BuildOutlineTree(registry, pageRefMap);

        // ── Navigation trees (named destinations, page labels) ────────────────
        // After the last reservation above, so a document that uses neither keeps its object
        // numbers. RefuseUnresolvedNavigation has run, so these cannot throw.
        var destsRoot = _destinations?.Build(registry, pageRefMap);
        var pageLabelsRoot = _pageLabels?.Build(registry, _pages.Count);

        // ── Fill catalog value ─────────────────────────────────────────────
        var catalog = BuildCatalog(new CatalogParts(
            pageTreeRef, metadataRef, outlinesRef, structTreeRootRef, acroFormDict,
            AcroFormFollowsMetadata: false, outputIntentsRef, destsRoot, pageLabelsRoot));

        registry.SetValue(catalogRef, catalog);

        // Object streams add the object stream and the cross-reference stream, linearization its parameter
        // dictionary and hint stream.
        RefuseObjectCount(registry.ObjectCount + (UseObjectStreams || Linearize ? 2 : 0));
        WriteHeader(writer);

        if (UseObjectStreams)
        {
            // ── Compressed path: ObjStm + XRef stream ─────────────────────────
            // The registry holds objects 1..ObjectCount. We allocate two extra numbers
            // (not in the registry) for the ObjStm and the XRef stream object.
            var objStmObjNum = registry.ObjectCount + 1;
            var xrefObjNum = registry.ObjectCount + 2;

            var xrefStream = registry.WriteAllCompressed(writer, objStmObjNum, xrefObjNum);
            xrefStream.WriteXRefStream(writer, xrefObjNum, catalogRef, infoRef, documentId: documentId);
            writer.Flush();
        }
        else if (Linearize)
        {
            // ── Linearized path ────────────────────────────────────────────────
            // Two-pass write: pass 1 buffers the whole file so all offsets are known;
            // pass 2 patches placeholder byte ranges and copies to destination.
            var linBytes = WriteLinearized(registry, catalogRef, pageTreeRef, pageDictRefs,
                pageContentRefs, infoRef, metadataRef, documentId, Conformance,
                outlinesRef, outlinesRef is not null);
            destination.Write(linBytes);
            destination.Flush();
        }
        else
        {
            // ── Classic path (unchanged) ───────────────────────────────────────
            // The /Encrypt object is written here too; because it is a plain PdfDictionary
            // (no strings/streams), and strings inside it are PdfHexString values that were
            // created without going through the encryptor path (they are raw bytes), this is
            // safe. However, to be absolutely correct we momentarily disable the encryptor
            // when WriteAll processes the /Encrypt object's slot.
            // Implementation note: WriteAll writes objects in slot order. The /Encrypt ref
            // was reserved LAST (after the catalog), so its slot is at the end. We use a
            // per-object encryptor-disable approach: the /Encrypt dict's WriteTo is a
            // PdfDictionary, which never calls the encryptor directly — its children
            // (PdfHexString values) do. We disable the encryptor for those writes by
            // temporarily patching writer.Encryptor inside WriteAllWithEncryptExempt.
            WriteAllWithEncryptExempt(writer, xref, registry, encryptRef, metadataRef, _encryptionSettings);

            // ── Cross-reference table + trailer ───────────────────────────────
            // Trailer /ID must NOT be encrypted. Ensure encryptor is null during trailer write.
            writer.Encryptor = null;
            xref.WriteXrefAndTrailer(writer, catalogRef, infoRef, documentId: documentId, encryptRef: encryptRef);
            writer.Flush();
        }
    }

    /// <summary>
    /// Asynchronously writes a complete PDF file to <paramref name="destination"/>.
    ///
    /// <para>
    /// Document serialisation is CPU-bound (object-graph construction, not I/O), so it runs on
    /// a thread-pool thread via <see cref="Task.Run(Action)"/> against an in-memory buffer; the
    /// buffer is then copied to <paramref name="destination"/> with an asynchronous write.
    /// <paramref name="cancellationToken"/> is honoured before serialisation starts and during
    /// the final copy, but does not abort serialisation already in progress.
    /// </para>
    /// </summary>
    /// <exception cref="ObjectDisposedException">
    /// The document has been disposed, or <paramref name="destination"/> was already closed, which is
    /// checked before anything is serialised.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="destination"/> is <see langword="null"/>. A <see langword="null"/> value in a
    /// written <see cref="PdfDictionary"/> and a <see langword="null"/> child of a
    /// <see cref="PdfStructElem"/> are raised from the serialisation, with <c>ParamName</c>
    /// <c>value</c> or <c>child</c>; see <see cref="Save(System.IO.Stream)"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A page was registered with an <see cref="EmbeddedFontHandle"/> from another document and this
    /// document defines no font under its resource name (<c>ParamName</c> <c>handle</c>); see
    /// <see cref="RegisterEmbeddedFontUsage"/>. Under a PDF/A
    /// <see cref="Conformance"/> it is also thrown, before anything is written, for an embedded font whose name, with the
    /// subset tag that is written, is longer than 127 bytes, holds a character above U+00FF or is written as bytes that
    /// are not valid UTF-8 (ISO 19005-2, 6.1.8 and 6.1.13; <c>ParamName</c> <c>handle</c>), for an image or colour-space
    /// resource name or a marked-content tag longer than 127 bytes (<c>ParamName</c> <c>resourceName</c> or <c>tag</c>),
    /// and for a <see cref="PdfStructElem.TableHeaderScope"/> longer than 127 bytes in a tagged document (<c>ParamName</c>
    /// <c>value</c>), for a <c>Lang</c> or <c>ActualText</c> string over 32,767 bytes (<c>ParamName</c> <c>lang</c> or
    /// <c>actualText</c>) or an artifact <c>BBox</c> number beyond 3.403 × 10^38 (<c>bbox</c>) that a <see cref="PdfCanvas"/>
    /// wrote in a property list (ISO 19005-2, 6.1.13). The document stays usable: clear <see cref="Conformance"/>
    /// and save again. It is also raised from the serialisation, with
    /// <c>ParamName</c> <c>value</c>, when a form field's drawn value, selected option or caption
    /// holds a character outside WinAnsiEncoding; see <see cref="AddTextField"/>.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// <paramref name="destination"/> cannot be written to, which is checked before anything is
    /// serialised, so the document is not marked as written. It is also thrown when
    /// <see cref="UseObjectStreams"/> is combined with <see cref="Encrypt"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A PDF/A <see cref="Conformance"/> is set together with <see cref="Encrypt"/>, or
    /// <see cref="Conformance"/> is <see cref="PdfConformance.PdfUA1"/> together with
    /// <see cref="Encrypt"/> settings that omit <see cref="PdfPermissions.Extract"/>, or a
    /// registered form field's <see cref="FormFieldOptions.FontSize"/> is not finite. That
    /// property's boundary documentation names the value and the field. It is also thrown when the
    /// document has no pages ("The document has no pages."), and when an array, dictionary, stream or
    /// structure element in the document holds itself. It is also thrown, before anything is
    /// written, for a link on one of the document's pages whose
    /// <see cref="PdfLinkAnnotation.DestName"/> no <see cref="AddNamedDestination"/> call added and
    /// for a <see cref="AddPageLabelRange"/> range that starts at or after the page count, as
    /// <see cref="Save(System.IO.Stream)"/> describes; the document stays usable. The same holds for a
    /// structure kid the document cannot resolve, with the limit on what can be fixed that
    /// <see cref="Save(System.IO.Stream)"/> gives, and for a structure element with an
    /// <see cref="PdfStructElem.Mcid"/> of 0 or more on a page the document does not hold, and for a
    /// form field that is not tagged and described and for a link that no <c>Link</c> element
    /// references under <see cref="PdfConformance.PdfUA1"/>. The limits of ISO 19005-2, 6.1.13 on
    /// <see cref="Save(System.IO.Stream)"/> apply too. Serialisation runs on a thread-pool thread, so
    /// the exception is rethrown here when the wrapping task is awaited.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> is cancelled before the serialisation starts or before the
    /// copy into <paramref name="destination"/>: the task ends with <see cref="TaskCanceledException"/>
    /// before anything is written. A token that is already cancelled when the call starts is reported
    /// ahead of every check except a <see langword="null"/> <paramref name="destination"/>. The token
    /// is not looked at while the serialisation runs, and during the copy
    /// <paramref name="destination"/> receives it and decides.
    /// </exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A-2 claim, a link has annotation flags that ISO 19005-2,
    /// 6.3.2 does not allow; see <see cref="PdfLinkAnnotation.Flags"/>. Nothing is written.</exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A or PDF/UA-1 claim, a form field shows text and
    /// there is no <see cref="SetFormFont"/>, or the form font may not be embedded; see <see cref="SetFormFont"/> for a
    /// field on a page of another document.</exception>
    /// <exception cref="ArgumentException">The form font has no glyph for a shown character (<c>ParamName</c>
    /// <c>value</c>), or under PDF/A its name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public async Task SaveAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        // The whole of the destination check, not only the null: Save runs against an in-memory
        // buffer here, so an unwritable destination would be found only after the document had been
        // written and marked.
        // A null destination is refused first; a token that is already cancelled comes next, with
        // TaskCanceledException, ahead of the other checks.
        ArgumentNullException.ThrowIfNull(destination);
        if (cancellationToken.IsCancellationRequested)
            throw new TaskCanceledException(null, null, cancellationToken);

        EnsureCanSave(destination, asynchronous: true);
        using var buffer = new MemoryStream();
        await Task.Run(() => Save(buffer), cancellationToken).ConfigureAwait(false);
        buffer.Position = 0;
        await buffer.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// What <see cref="PrepareForSigning"/> refuses that does not depend on the pages: a disposed
    /// document, a null <paramref name="options"/>, encryption, a document already written, and an
    /// option value no page count could make valid (a negative
    /// <see cref="SignaturePlaceholderOptions.SignaturePage"/>, an
    /// <see cref="SignaturePlaceholderOptions.EstimatedSignatureSizeBytes"/> that is negative or
    /// larger than <see cref="PdfSignatureHelper.MaxContentsPlaceholderBytes"/>, which would not fit
    /// in a string, or larger than 32767 while <see cref="Conformance"/> is a PDF/A-2 claim). Called by the layout engine ahead of layout, because layout appends pages and a
    /// refusal that came after it left them behind. A page index past the last page cannot
    /// be judged until the pages exist and is refused later. A caller that already holds the pages
    /// (<paramref name="pagesKnown"/>) gets the document's own order of refusals: a document with
    /// no pages throws before any option is looked at.
    /// </summary>
    /// <param name="options">The signing options.</param>
    /// <param name="pagesKnown">
    /// Whether the document's pages are already there, which is true for a caller that holds a
    /// finished document and for a layout engine with nothing to lay out. It makes a document with
    /// no pages throw "no pages" before any option is looked at and lets the message for a negative
    /// page index name the page count.
    /// </param>
    internal void EnsureCanPrepareForSigning(SignaturePlaceholderOptions options, bool pagesKnown = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(options);

        if (_encryptionSettings is not null)
            throw new NotSupportedException(
                "PDF encryption and digital signatures cannot be combined. " +
                "Remove the Encrypt() call or use Sign() without Encrypt().");

        if (_written)
            throw new InvalidOperationException(
                "This document has already been written; create a new PdfDocument to write again.");

        if (pagesKnown && _pages.Count == 0)
            throw new InvalidOperationException("The document has no pages.");

        if (options.SignaturePage < 0)
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.SignaturePage,
                pagesKnown
                    ? $"SignaturePage {options.SignaturePage} is out of range; the document has {_pages.Count} page(s) (0-based index)."
                    : $"SignaturePage {options.SignaturePage} is out of range; a page index is 0-based and cannot be negative.");

        // The placeholder is 2 hex digits per byte between angle brackets. A negative size cannot be
        // built, and one past the bound would exceed the longest string and throw
        // OutOfMemoryException from the writer.
        if (options.EstimatedSignatureSizeBytes is < 0 or > PdfSignatureHelper.MaxContentsPlaceholderBytes)
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.EstimatedSignatureSizeBytes,
                $"EstimatedSignatureSizeBytes {options.EstimatedSignatureSizeBytes} is out of range; it must be " +
                $"between 0 and {PdfSignatureHelper.MaxContentsPlaceholderBytes} so that the /Contents placeholder fits in a string.");

        // ISO 19005-2, 6.1.13 allows no string over 32767 bytes and exempts no signature /Contents,
        // so under a PDF/A-2 claim a larger reserve would write a file that fails its own claim.
        if (Conformance is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a
            && options.EstimatedSignatureSizeBytes > PdfSignatureHelper.MaxPdfA2ContentsBytes)
            throw new ArgumentOutOfRangeException(
                nameof(options),
                options.EstimatedSignatureSizeBytes,
                $"EstimatedSignatureSizeBytes {options.EstimatedSignatureSizeBytes} is above " +
                $"{PdfSignatureHelper.MaxPdfA2ContentsBytes}, the longest string ISO 19005-2, 6.1.13 allows, " +
                $"so a {Conformance} document cannot reserve that much for the /Contents of a signature.");
    }

    /// <summary>
    /// Writes this document to an in-memory buffer with AcroForm signature-field placeholders
    /// and returns the raw bytes. The returned array contains a structurally valid PDF whose
    /// <c>/ByteRange</c> and <c>/Contents</c> values are fixed-width placeholders ready for
    /// in-place patching by <c>VellumPdf.Signing</c>.
    ///
    /// <para>Encryption and signing are mutually exclusive; throws
    /// <see cref="NotSupportedException"/> when <see cref="Encrypt"/> has been called.</para>
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document has been disposed.</exception>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="options"/> is <see langword="null"/>. A <see langword="null"/> dictionary value
    /// or structure-element child is raised by this call as it is by
    /// <see cref="Save(System.IO.Stream)"/>.
    /// </exception>
    /// <exception cref="NotSupportedException"><see cref="Encrypt"/> has been called; encryption and signing cannot be combined.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="SignaturePlaceholderOptions.SignaturePage"/> is negative or past the last page,
    /// or <see cref="SignaturePlaceholderOptions.EstimatedSignatureSizeBytes"/> is negative, above
    /// 536,870,894, the most whose placeholder fits in a string, or above 32767 while
    /// <see cref="Conformance"/> is <see cref="PdfConformance.PdfA2b"/>, <see cref="PdfConformance.PdfA2u"/>
    /// or <see cref="PdfConformance.PdfA2a"/> (ISO 19005-2, 6.1.13). <c>ParamName</c> is
    /// <c>options</c> for all of them. Everything but a page index past the last page is refused
    /// before anything is written, and before a layout engine that calls this has laid out any page.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// A page was registered with an <see cref="EmbeddedFontHandle"/> from another document and this
    /// document defines no font under its resource name (<c>ParamName</c> <c>handle</c>); see
    /// <see cref="RegisterEmbeddedFontUsage"/>. Under a PDF/A
    /// <see cref="Conformance"/> it is also thrown, before anything is written, for an embedded font whose name, with the
    /// subset tag that is written, is longer than 127 bytes, holds a character above U+00FF or is written as bytes that
    /// are not valid UTF-8 (ISO 19005-2, 6.1.8 and 6.1.13; <c>ParamName</c> <c>handle</c>), for an image or colour-space
    /// resource name or a marked-content tag longer than 127 bytes (<c>ParamName</c> <c>resourceName</c> or <c>tag</c>),
    /// and for a <see cref="PdfStructElem.TableHeaderScope"/> longer than 127 bytes in a tagged document (<c>ParamName</c>
    /// <c>value</c>), for a <c>Lang</c> or <c>ActualText</c> string over 32,767 bytes (<c>ParamName</c> <c>lang</c> or
    /// <c>actualText</c>) or an artifact <c>BBox</c> number beyond 3.403 × 10^38 (<c>bbox</c>) that a <see cref="PdfCanvas"/>
    /// wrote in a property list (ISO 19005-2, 6.1.13). The document stays usable: clear <see cref="Conformance"/>
    /// and save again. It is also thrown when a form field's drawn value,
    /// selected option or caption holds a character outside WinAnsiEncoding (<c>ParamName</c>
    /// <c>value</c>); see <see cref="AddTextField"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The document has no pages, or has already been written, or an array, dictionary, stream or
    /// structure element in it holds itself, or a registered form field's
    /// <see cref="FormFieldOptions.FontSize"/> is not finite. That property's boundary documentation
    /// names the value and the field. It is also thrown, before anything is written, for a link
    /// on one of the document's pages whose <see cref="PdfLinkAnnotation.DestName"/> no
    /// <see cref="AddNamedDestination"/> call added and for a <see cref="AddPageLabelRange"/> range
    /// that starts at or after the page count, as <see cref="Save(System.IO.Stream)"/> describes,
    /// and for a structure kid the document cannot resolve, as <see cref="Save(System.IO.Stream)"/>
    /// describes, including which of them can be fixed on the same document, and for a structure element with an
    /// <see cref="PdfStructElem.Mcid"/> of 0 or more on a page the document does not hold, as it describes. The same holds
    /// for a form field that is not tagged and described under <see cref="PdfConformance.PdfUA1"/>. The same holds
    /// for a link that no <c>Link</c> element references under <see cref="PdfConformance.PdfUA1"/>. The signature widget
    /// needs neither a tag nor a description.
    /// <para>Under a PDF/A-2 <see cref="Conformance"/> it is also thrown, before anything is
    /// written, for a value over a limit of ISO 19005-2, 6.1.13, since the file would not comply: a
    /// page side outside 3 to 14,400 units; a number beyond 3.403 × 10^38 written by a
    /// <see cref="PdfCanvas"/> in an operator, a gradient or an opacity (an artifact's <c>BBox</c>
    /// throws <see cref="ArgumentException"/> instead, as above) or held by a page, link, outline
    /// entry, form field or <see cref="PdfStructElem.BoundingBox"/>; <c>q</c>
    /// nested more than 28 deep; or a resource name over 127 bytes, written by a canvas or given to
    /// <see cref="PdfCanvas.SetFont"/>.</para>
    /// <para>Drawing the page again on a new canvas replaces the numbers, the <c>q</c> operators and
    /// the names in its content. It does not remove a font name given to <c>SetFont</c>, and a
    /// gradient or opacity value can stay on the page. For those, and for a page, link, outline entry
    /// or form field, build a new document, or clear <see cref="Conformance"/>. A
    /// <see cref="PdfStructElem.BoundingBox"/> can be set again on the same document.</para>
    /// <para><b>The limits on a string and on the number of indirect objects</b> that
    /// <see cref="Save(System.IO.Stream)"/> gives apply here too, and a signature's name, reason, location and
    /// contact are held to the string limit (<see cref="SignaturePlaceholderOptions"/>). A refusal for the object
    /// count spends this document. Objects the signing package adds after this call are not counted.</para>
    /// </exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A-2 claim, a link has annotation flags that ISO 19005-2,
    /// 6.3.2 does not allow; see <see cref="PdfLinkAnnotation.Flags"/>. Nothing is written.</exception>
    /// <exception cref="InvalidOperationException">Under a PDF/A or PDF/UA-1 claim, a form field shows text and
    /// there is no <see cref="SetFormFont"/>, or the form font may not be embedded; see <see cref="SetFormFont"/> for a
    /// field on a page of another document.</exception>
    /// <exception cref="ArgumentException">The form font has no glyph for a shown character (<c>ParamName</c>
    /// <c>value</c>), or under PDF/A its name cannot be written (<c>ParamName</c> <c>fontData</c>).</exception>
    public byte[] PrepareForSigning(SignaturePlaceholderOptions options)
    {
        EnsureCanPrepareForSigning(options);

        var ms = new MemoryStream();
        WriteWithSignaturePlaceholders(ms, options);
        return ms.ToArray();
    }

    /// <summary>
    /// Writes the PDF with signature field placeholders to <paramref name="destination"/>.
    /// The output contains valid PDF structure but with placeholder /ByteRange and /Contents.
    /// </summary>
    private void WriteWithSignaturePlaceholders(Stream destination, SignaturePlaceholderOptions options)
    {
        if (_written)
            throw new InvalidOperationException(
                "This document has already been written; create a new PdfDocument to write again.");

        if (_pages.Count == 0)
            throw new InvalidOperationException("The document has no pages.");

        RefuseUndefinedForeignFonts();
        RefuseUnresolvedNavigation();
        RefuseUnresolvableStructure();
        RefuseUntaggedLinks();
        RefuseUnwritableNames();
        RefuseLimits();
        RefuseSignatureStrings(options);
        // A page index past the last page is refused below, as it was before this check existed.
        if (options.SignaturePage < _pages.Count)
        {
            RefuseUntaggedOrUnnamedWidgets();
            RefuseUnusableFormFont();
            RefuseLinkFlags();
        }

        // All preconditions passed — mark written only now, so a recoverable precondition
        // failure leaves the document usable for a retry.
        _written = true;

        var writer = new PdfWriter(destination);
        var xref = new CrossReferenceBuilder();
        var registry = new PdfObjectRegistry();

        // ── Pre-allocate references ────────────────────────────────────────────
        var pageContentRefs = new PdfIndirectReference[_pages.Count];
        for (var i = 0; i < _pages.Count; i++)
            pageContentRefs[i] = registry.Reserve();

        var pageDictRefs = new PdfIndirectReference[_pages.Count];
        for (var i = 0; i < _pages.Count; i++)
            pageDictRefs[i] = registry.Reserve();

        var pageTreeRef = registry.Reserve();
        var infoRef = registry.Reserve();
        var catalogRef = registry.Reserve();

        // ── Signature-specific refs ────────────────────────────────────────────
        // sigDictRef = the /Sig value object (contains /ByteRange, /Contents)
        // sigFieldRef = the widget annotation / signature field
        var sigDictRef = registry.Reserve();
        var sigFieldRef = registry.Reserve();

        // ── Content streams ────────────────────────────────────────────────────
        for (var i = 0; i < _pages.Count; i++)
        {
            registry.SetValue(pageContentRefs[i], new PdfStream(_pages[i].ContentToSave(PdfALimits.Applies(Conformance))));
        }

        // ── Image XObjects ─────────────────────────────────────────────────────
        var imageRefs = new Dictionary<PdfImageXObject, PdfIndirectReference>(ReferenceEqualityComparer.Instance);
        foreach (var page in _pages)
        {
            if (!_pageImages.TryGetValue(page, out var images)) continue;
            foreach (var (img, name) in images)
            {
                if (!imageRefs.TryGetValue(img, out var imgObjRef))
                {
                    PdfIndirectReference? sMaskRef = null;
                    if (img.SMask is not null)
                    {
                        var sMaskObjRef = registry.Reserve();
                        var sMaskStream = img.SMask;
                        sMaskStream.Dictionary
                            .Set(PdfName.Type, new PdfName("XObject"))
                            .Set(PdfName.Subtype, new PdfName("Image"))
                            .Set(new PdfName("Width"), new PdfInteger(img.Width))
                            .Set(new PdfName("Height"), new PdfInteger(img.Height))
                            .Set(new PdfName("ColorSpace"), new PdfName("DeviceGray"))
                            .Set(new PdfName("BitsPerComponent"), new PdfInteger(img.SMaskBitsPerComponent));
                        registry.SetValue(sMaskObjRef, sMaskStream);
                        sMaskRef = sMaskObjRef;
                    }

                    // Allocate JBIG2Globals side-stream (if any) so its ref is known.
                    PdfIndirectReference? jbig2GlobalsRef = null;
                    if (img.Jbig2Globals is not null)
                    {
                        var globalsObjRef = registry.Reserve();
                        registry.SetValue(globalsObjRef, new PdfStream(img.Jbig2Globals));
                        jbig2GlobalsRef = globalsObjRef;
                    }

                    imgObjRef = registry.Reserve();
                    registry.SetValue(imgObjRef, img.BuildStreamWithSMaskAndJbig2Globals(sMaskRef, jbig2GlobalsRef));
                    imageRefs[img] = imgObjRef;
                }
                page.RegisterXObject(name, imgObjRef);
            }
        }

        // ── Materialise ICC colour spaces ──────────────────────────────────────
        MaterializeIccColorSpaces(registry);

        // ── Register Standard-14 fonts as shared indirect objects ─────────────
        RegisterStandard14Fonts(registry);

        // ── Embedded TrueType fonts ────────────────────────────────────────────
        MergeForeignFontUsage();
        var subsetTags = NewSubsetTagSet();
        foreach (var handle in _embeddedFonts)
        {
            var emb = handle.Embedder;
            var fontFileRef = registry.Reserve();
            var descriptorRef = registry.Reserve();
            var cidFontRef = registry.Reserve();
            var toUnicodeRef = registry.Reserve();
            var type0Ref = registry.Reserve();
            if (subsetTags is not null) emb.ChooseSubsetTag(subsetTags, handle.FontHash);
            registry.SetValue(fontFileRef, emb.BuildFontFileStream());
            if (subsetTags is not null && emb.ReservesSubsetTag) subsetTags.Add(emb.SubsetTagInUse);
            registry.SetValue(descriptorRef, emb.BuildFontDescriptor(fontFileRef));
            registry.SetValue(cidFontRef, emb.BuildCidFontDictionary(descriptorRef));
            registry.SetValue(toUnicodeRef, emb.BuildToUnicodeCMap(Conformance));
            registry.SetValue(type0Ref, emb.BuildFontDictionary(cidFontRef, toUnicodeRef));
            foreach (var page in _pages)
            {
                if (!_pageEmbeddedFonts.TryGetValue(page, out var usedNames)) continue;
                if (!usedNames.Contains(handle.ResourceName)) continue;
                page.RegisterFontRef(handle.ResourceName, type0Ref);
            }
        }

        // ── Page→ref lookup ────────────────────────────────────────────────────
        var pageRefMap = new Dictionary<PdfPage, PdfIndirectReference>(_pages.Count);
        for (var i = 0; i < _pages.Count; i++)
            pageRefMap[_pages[i]] = pageDictRefs[i];

        var annotationPlan = Tagged ? new StructureAnnotationPlan() : null;

        // ── Link annotations ───────────────────────────────────────────────────
        foreach (var page in _pages)
        {
            if (!_pageAnnotations.TryGetValue(page, out var annots)) continue;
            foreach (var annot in annots)
            {
                PdfIndirectReference? destRef = annot.DestPage is not null
                    ? pageRefMap.GetValueOrDefault(annot.DestPage)
                    : null;
                var annotDict = annot.BuildDictionary(destRef);
                var annotRef = registry.Reserve();
                registry.SetValue(annotRef, annotDict);
                page.AddAnnotation(annotRef);
                if (annotationPlan is not null)
                    annotationPlan.Links[(page, annot)] = (annotRef, annotDict);
            }
        }

        // ── Structure tree ─────────────────────────────────────────────────────
        // Emitted whenever Tagged, empty tree included — see the note on the same build in
        // Save (#120). Signed output needs this as much as unsigned: the placeholder path is
        // how a tagged, signed PDF/A-2a or PDF/UA-1 document gets written.
        PdfIndirectReference? structTreeRootRef = null;
        if (Tagged)
        {
            FillWidgetPages(annotationPlan!);
            structTreeRootRef = _structureTree.Build(registry, pageRefMap, annotationPlan, out var pageStructParents);
            annotationPlan!.WriteLinkKeys();
            foreach (var (page, key) in pageStructParents)
                page.StructParentsKey = key;
        }

        // ── Validate and resolve the target signature-widget page ─────────────
        var sigPageIndex = options.SignaturePage;
        if (sigPageIndex < 0 || sigPageIndex >= _pages.Count)
            throw new ArgumentOutOfRangeException(
                nameof(options),
                sigPageIndex,
                $"SignaturePage {sigPageIndex} is out of range; the document has {_pages.Count} page(s) (0-based index).");

        // ── Add signature widget annotation to the chosen page ────────────────
        // The invisible widget (no height and no width, see SignatureWidgetRect) is added to the selected page's /Annots.
        _pages[sigPageIndex].AddAnnotation(sigFieldRef);

        // ── AcroForm fields (must precede page dicts) ──────────────────────────
        // AcroFormBuilder.Build wires each caller-registered form field's widget
        // annotation onto its page via page.AddAnnotation. This MUST run before the
        // page dictionaries are built (below) so those widgets appear in the page
        // /Annots — otherwise a field on a page other than page 1 would be orphaned.
        // Mirrors the ordering in the regular Save path.
        var helveticaForForms = UseFont(Standard14.Helvetica);
        var existingFormAcroDict = AcroFormBuilder.Build(_formFields, registry, pageRefMap, helveticaForForms, Conformance, annotationPlan, _formFont);
        annotationPlan?.ResolveWidgetReferences();

        // ── Page dicts ────────────────────────────────────────────────────────
        for (var i = 0; i < _pages.Count; i++)
        {
            var dict = _pages[i].BuildDictionary(
                pageTreeRef, pageContentRefs[i], structureTabOrder: Conformance == PdfConformance.PdfUA1);
            registry.SetValue(pageDictRefs[i], dict);
        }

        // ── Page tree ─────────────────────────────────────────────────────────
        var kids = new PdfArray(pageDictRefs.Cast<PdfObject>());
        var pageTree = new PdfDictionary()
            .Set(PdfName.Type, PdfName.Pages)
            .Set(PdfName.Kids, kids)
            .Set(PdfName.Count, _pages.Count);
        registry.SetValue(pageTreeRef, pageTree);

        // ── Info dict ─────────────────────────────────────────────────────────
        registry.SetValue(infoRef, Info.BuildDictionary(PdfALimits.Applies(Conformance)));

        // ── XMP metadata ──────────────────────────────────────────────────────
        var ts = Timestamp ?? DateTimeOffset.UtcNow;
        var xmpBytes = XmpMetadataWriter.BuildPacket(Info, Conformance, ts, Language);
        var metadataStream = new UncompressedPdfStream(xmpBytes);
        metadataStream.Dictionary
            .Set(PdfName.Type, new PdfName("Metadata"))
            .Set(PdfName.Subtype, new PdfName("XML"));
        var metadataRef = registry.Reserve();
        registry.SetValue(metadataRef, metadataStream);

        // ── Document ID ───────────────────────────────────────────────────────
        var documentId = _documentId ?? ComputeDocumentId(ts);

        // ── Outline tree ──────────────────────────────────────────────────────
        PdfIndirectReference? outlinesRef = null;
        if (_outlineEntries.Count > 0)
            outlinesRef = BuildOutlineTree(registry, pageRefMap);

        // ── Signature dictionary (/V) ──────────────────────────────────────────
        // /ByteRange and /Contents must be placeholders with fixed byte width so
        // they can be patched in-place without shifting any offsets.
        var signingTime = options.SigningTime ?? DateTimeOffset.UtcNow;
        var pdfDate = PdfSignatureHelper.FormatPdfDate(signingTime);

        var sigDict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Sig"))
            .Set(PdfName.Filter, new PdfName("Adobe.PPKLite"))
            .Set(new PdfName("SubFilter"), new PdfName(options.SubFilter))
            .Set(new PdfName("M"), new PdfLiteralString(System.Text.Encoding.Latin1.GetBytes(pdfDate)))
            .Set(new PdfName("ByteRange"), new PdfRawBytesObject(PdfSignatureHelper.GetByteRangePlaceholderString()))
            .Set(PdfName.Contents, new PdfRawBytesObject(PdfSignatureHelper.GetContentsPlaceholder(options.EstimatedSignatureSizeBytes)));

        // Optional fields — only include if non-null/non-empty
        if (!string.IsNullOrEmpty(options.SignerName))
            sigDict.Set(new PdfName("Name"), PdfLiteralString.FromTextString(options.SignerName));
        if (!string.IsNullOrEmpty(options.Reason))
            sigDict.Set(new PdfName("Reason"), PdfLiteralString.FromTextString(options.Reason));
        if (!string.IsNullOrEmpty(options.Location))
            sigDict.Set(new PdfName("Location"), PdfLiteralString.FromTextString(options.Location));
        if (!string.IsNullOrEmpty(options.ContactInfo))
            sigDict.Set(new PdfName("ContactInfo"), PdfLiteralString.FromTextString(options.ContactInfo));

        registry.SetValue(sigDictRef, sigDict);

        // ── Signature field / widget annotation ────────────────────────────────
        // This is both the AcroForm field (/FT /Sig) and the invisible widget annotation
        // (/Subtype /Widget, with the /Rect of SignatureWidgetRect). Per ISO 32000-2, a signature field may
        // merge the field and its widget annotation into one dictionary.
        // /P points to the page chosen via options.SignaturePage (validated above).
        var sigPageRef = (PdfObject)pageDictRefs[sigPageIndex];

        var sigFieldDict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Annot"))
            .Set(PdfName.Subtype, new PdfName("Widget"))
            .Set(new PdfName("FT"), new PdfName("Sig"))
            .Set(new PdfName("T"), new PdfLiteralString(System.Text.Encoding.Latin1.GetBytes("Signature1")))
            .Set(new PdfName("Rect"), SignatureWidgetRect(Conformance, _pages[sigPageIndex].MediaBox))
            .Set(new PdfName("F"), new PdfInteger(132))
            .Set(new PdfName("P"), sigPageRef)
            .Set(new PdfName("V"), sigDictRef);

        registry.SetValue(sigFieldRef, sigFieldDict);

        // ── Catalog ────────────────────────────────────────────────────────────
        // Build the merged /AcroForm: combine any caller-registered form fields
        // (text, checkbox, choice, radio, push-button) with the signature field.
        // The form fields and their page widgets were already built above (before
        // the page dicts); here we only assemble the catalog /AcroForm /Fields.
        PdfArray mergedFields;
        PdfDictionary acroFormDict;
        if (existingFormAcroDict is not null)
        {
            // Merge: prepend the existing field refs, then append the signature field.
            var existingFields = (PdfArray)(existingFormAcroDict.Get(new PdfName("Fields"))!);
            var allRefs = new List<PdfObject>(existingFields.Count + 1);
            for (var fi = 0; fi < existingFields.Count; fi++)
                allRefs.Add(existingFields[fi]);
            allRefs.Add(sigFieldRef);
            mergedFields = new PdfArray(allRefs);

            acroFormDict = existingFormAcroDict;
            acroFormDict.Set(new PdfName("Fields"), mergedFields);
            acroFormDict.Set(new PdfName("SigFlags"), new PdfInteger(3));
        }
        else
        {
            // No other form fields — signature only.
            acroFormDict = new PdfDictionary()
                .Set(new PdfName("Fields"), new PdfArray([sigFieldRef]))
                .Set(new PdfName("SigFlags"), new PdfInteger(3));
        }

        // The output-intent objects are numbered here, after the outline tree and the signature
        // objects, so a signed PDF/A or PDF/UA-1 document numbers them differently from a saved
        // one. Both numberings are pinned by the catalog golden tests (#606).
        PdfIndirectReference? outputIntentsRef = null;
        if (Conformance != PdfConformance.None)
            outputIntentsRef = BuildOutputIntents(registry);

        // Same trees, same order as Save, after the output-intent objects.
        var destsRoot = _destinations?.Build(registry, pageRefMap);
        var pageLabelsRoot = _pageLabels?.Build(registry, _pages.Count);

        var catalog = BuildCatalog(new CatalogParts(
            pageTreeRef, metadataRef, outlinesRef, structTreeRootRef, acroFormDict,
            AcroFormFollowsMetadata: true, outputIntentsRef, destsRoot, pageLabelsRoot));

        registry.SetValue(catalogRef, catalog);

        RefuseObjectCount(registry.ObjectCount);
        WriteHeader(writer);

        // ── Write all objects ──────────────────────────────────────────────────
        registry.WriteAll(writer, xref);

        // ── Cross-reference table + trailer ───────────────────────────────────
        xref.WriteXrefAndTrailer(writer, catalogRef, infoRef, documentId: documentId);
        writer.Flush();
    }

    /// <summary>
    /// Everything <see cref="BuildCatalog"/> cannot derive from the document's own properties: the
    /// references and dictionaries the calling path has already built. The builder reserves
    /// nothing, so each path's object numbers are those it assigned before calling it.
    /// </summary>
    /// <param name="Pages">The page tree root.</param>
    /// <param name="Metadata">The XMP metadata stream.</param>
    /// <param name="Outlines">The outline tree root, or <see langword="null"/> without bookmarks.</param>
    /// <param name="StructTreeRoot">The structure tree root, or <see langword="null"/> untagged.</param>
    /// <param name="AcroForm">The form dictionary, or <see langword="null"/> for none.</param>
    /// <param name="AcroFormFollowsMetadata">
    /// Whether <c>/AcroForm</c> is written straight after <c>/Metadata</c> (the signing path) or
    /// after the last of <c>/Outlines</c> with <c>/PageMode</c>, <c>/MarkInfo</c> and
    /// <c>/StructTreeRoot</c> that is present, falling back to <c>/Metadata</c> when none is
    /// (<c>Save</c>). Both paths write <c>/OutputIntents</c> after it when it is present. It
    /// exists only so that neither path's bytes change (#606); both orders are valid and a later
    /// major may drop it.
    /// </param>
    /// <param name="OutputIntents">The output-intent dictionary, or <see langword="null"/>.</param>
    /// <param name="Dests">
    /// The root of the <c>/Dests</c> name tree, not registered, or <see langword="null"/> without
    /// destinations. It is written direct, as <c>/Names &lt;&lt; /Dests root &gt;&gt;</c>.
    /// </param>
    /// <param name="PageLabels">
    /// The root of the <c>/PageLabels</c> number tree, not registered, or <see langword="null"/>
    /// without label ranges. It is written direct.
    /// </param>
    private readonly record struct CatalogParts(
        PdfIndirectReference Pages,
        PdfIndirectReference Metadata,
        PdfIndirectReference? Outlines,
        PdfIndirectReference? StructTreeRoot,
        PdfDictionary? AcroForm,
        bool AcroFormFollowsMetadata,
        PdfIndirectReference? OutputIntents,
        PdfDictionary? Dests,
        PdfDictionary? PageLabels);

    /// <summary>
    /// Builds the document catalog for both <see cref="Save(Stream)"/> and the signing path. It
    /// reserves no object, calls nothing that does, and throws nothing. Both callers run it after
    /// the document is marked written.
    /// </summary>
    private PdfDictionary BuildCatalog(CatalogParts parts)
    {
        var catalog = new PdfDictionary()
            .Set(PdfName.Type, PdfName.Catalog)
            .Set(PdfName.Pages, parts.Pages)
            .Set(new PdfName("Metadata"), parts.Metadata);

        if (parts.AcroFormFollowsMetadata && parts.AcroForm is not null)
            catalog.Set(new PdfName("AcroForm"), parts.AcroForm);

        // Bookmarks: the outline tree, and the viewer opens its pane.
        if (parts.Outlines is not null)
        {
            catalog
                .Set(new PdfName("Outlines"), parts.Outlines)
                .Set(new PdfName("PageMode"), new PdfName("UseOutlines"));
        }

        // /MarkInfo, required when Tagged, or when PDF/A or PDF/UA-1 conformance is requested
        if (Tagged || Conformance != PdfConformance.None)
        {
            var markInfo = new PdfDictionary()
                .Set(new PdfName("Marked"), PdfBoolean.True);
            catalog.Set(new PdfName("MarkInfo"), markInfo);
        }

        // The structure tree, present when the document is tagged (#120).
        if (parts.StructTreeRoot is not null)
            catalog.Set(new PdfName("StructTreeRoot"), parts.StructTreeRoot);

        if (!parts.AcroFormFollowsMetadata && parts.AcroForm is not null)
            catalog.Set(new PdfName("AcroForm"), parts.AcroForm);

        // PDF/A output intent (an sRGB or CMYK ICC profile, PDF/A-2 §6.2.3): present under any
        // conformance claim, see BuildOutputIntents.
        if (parts.OutputIntents is not null)
            catalog.Set(new PdfName("OutputIntents"), new PdfArray([parts.OutputIntents]));

        ApplyLanguage(catalog, Language);

        // ISO 14289-1 7.1: ViewerPreferences shall contain DisplayDocTitle with a value of true.
        if (Conformance == PdfConformance.PdfUA1)
        {
            var viewerPrefs = new PdfDictionary()
                .Set(new PdfName("DisplayDocTitle"), PdfBoolean.True);
            catalog.Set(new PdfName("ViewerPreferences"), viewerPrefs);
        }

        // Named destinations and page labels (#262), only when the document has some, so a
        // document without them keeps its catalog. Both roots stay direct in the catalog: ISO
        // 32000-2 Table 29 and ISO 32000-1 Table 28 do not ask for an indirect reference, and the
        // example in 12.4.2 writes PageLabels inline.
        if (parts.Dests is not null)
            catalog.Set(new PdfName("Names"), new PdfDictionary().Set(new PdfName("Dests"), parts.Dests));
        if (parts.PageLabels is not null)
            catalog.Set(new PdfName("PageLabels"), parts.PageLabels);

        // Entries added through the test seam go last and only when set, so a default document's
        // catalog is unchanged.
        if (CatalogExtraEntries is { } extra)
        {
            foreach (var entry in extra.Entries)
                catalog.Set(entry.Key, entry.Value);
        }

        return catalog;
    }

    /// <summary>
    /// Test seam for #606: entries the catalog builder appends after every other key on both the
    /// <see cref="Save(Stream)"/> and the signing path. <see langword="null"/> by default, which
    /// leaves the catalog of each configuration the golden tests pin as they pin it.
    /// </summary>
    internal PdfDictionary? CatalogExtraEntries { get; set; }

    /// <summary>
    /// Builds and registers the /OutputIntents array entry referencing an ICC profile stream.
    /// Required by PDF/A-2 (ISO 19005-2 §6.2.3) when the file uses device colour, per §6.2.4.3.
    ///
    /// <para>
    /// Uses the profile configured via <see cref="SetPdfAOutputIntent"/> or
    /// <see cref="UseCmykOutputIntent"/>. Defaults to the built-in sRGB profile when
    /// no custom profile has been configured.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <strong>PDF/A output requirements (all must be satisfied by the caller):</strong>
    /// <list type="bullet">
    ///   <item>Use <see cref="UseTrueTypeFont"/> for all fonts — Standard-14 unembedded fonts fail
    ///         the PDF/A font-embedding rule (ISO 19005-2 §6.2.11.4.1).</item>
    ///   <item>Do not use <see cref="Encrypt"/> — PDF/A prohibits encryption (ISO 19005-2 §6.1.3).</item>
    ///   <item>Set <see cref="Tagged"/> = true (or use <see cref="PdfConformance.PdfA2a"/>) for
    ///         conformance level A.</item>
    /// </list>
    /// </remarks>
    private PdfIndirectReference BuildOutputIntents(PdfObjectRegistry registry)
    {
        var iccBytes = _outputIntentProfile ?? SrgbIccProfile.Bytes;
        var nValue = _outputIntentProfile is null ? 3 : _outputIntentComponents;
        var identifier = _outputIntentIdentifier;
        var infoText = _outputIntentInfo ?? identifier;

        var iccStream = new PdfStream(iccBytes);
        iccStream.Dictionary
            .Set(new PdfName("N"), new PdfInteger(nValue));

        var iccRef = registry.Reserve();
        registry.SetValue(iccRef, iccStream);

        var intentDict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("OutputIntent"))
            .Set(new PdfName("S"), new PdfName("GTS_PDFA1"))
            .Set(new PdfName("OutputConditionIdentifier"), PdfLiteralString.FromTextString(identifier))
            .Set(new PdfName("Info"), PdfLiteralString.FromTextString(infoText))
            .Set(new PdfName("DestOutputProfile"), iccRef);

        var intentRef = registry.Reserve();
        registry.SetValue(intentRef, intentDict);
        return intentRef;
    }

    /// <summary>
    /// Materialises per-page ICC colour spaces into the object registry and registers
    /// them in the page's /ColorSpace resource dictionary. Deduplicated by array identity
    /// so the same profile bytes object is written only once.
    /// Call immediately after the image-XObject foreach loop in both Save paths.
    /// </summary>
    private void MaterializeIccColorSpaces(PdfObjectRegistry registry)
    {
        var csRefs = new Dictionary<byte[], PdfIndirectReference>(ReferenceEqualityComparer.Instance);
        foreach (var page in _pages)
        {
            if (!_pageColorSpaces.TryGetValue(page, out var spaces)) continue;
            foreach (var (icc, components, name) in spaces)
            {
                if (!csRefs.TryGetValue(icc, out var iccRef))
                {
                    var stream = new PdfStream(icc);
                    stream.Dictionary
                        .Set(PdfName.N, new PdfInteger(components))
                        .Set(new PdfName("Alternate"), new PdfName(
                            components == 1 ? "DeviceGray" : components == 4 ? "DeviceCMYK" : "DeviceRGB"));
                    iccRef = registry.Reserve();
                    registry.SetValue(iccRef, stream);
                    csRefs[icc] = iccRef;
                }
                page.RegisterColorSpace(name, new PdfArray([new PdfName("ICCBased"), iccRef]));
            }
        }
    }

    /// <summary>
    /// Materialises every page's Standard-14 font usage as one shared indirect object per
    /// unique <see cref="PdfFontResource"/> instance (deduplicated document-wide, matching
    /// the one-instance-per-face cache in <see cref="UseFont"/>) and wires it into each
    /// page's /Font resources via <see cref="PdfPage.RegisterFontRef"/>.
    ///
    /// A direct (non-indirect) font dictionary is legal under ISO 32000-2, but poppler-family
    /// readers (pdftoppm, pdffonts, Evince) resolve page fonts strictly by indirect reference
    /// and rebuild the xref table when they find a direct dictionary there instead.
    /// Must run before the page dictionaries are serialised so the references land in each
    /// page's /Font resources.
    /// </summary>
    private void RegisterStandard14Fonts(PdfObjectRegistry registry)
    {
        var fontRefs = new Dictionary<PdfFontResource, PdfIndirectReference>(ReferenceEqualityComparer.Instance);
        foreach (var page in _pages)
        {
            foreach (var (name, font) in page.PendingStandard14Fonts)
            {
                if (!fontRefs.TryGetValue(font, out var fontRef))
                {
                    fontRef = registry.Reserve();
                    registry.SetValue(fontRef, font.BuildDictionary());
                    fontRefs[font] = fontRef;
                }
                page.RegisterFontRef(name, fontRef);
            }
        }
    }

    /// <summary>
    /// Builds the /Encrypt dictionary for a V5/R6 AES-256 Standard security handler.
    /// The string values (/O, /U, /OE, /UE, /Perms) are written as hex strings
    /// (PdfHexString). They are raw computed bytes — NOT encrypted themselves.
    /// </summary>
    private static PdfDictionary BuildEncryptDictionary(
        Encryption.StandardSecurityHandler handler,
        PdfEncryptionSettings settings)
    {
        // /CF sub-dictionary: one crypt filter "StdCF" using AESv3 (256-bit AES).
        var stdCfDict = new PdfDictionary()
            .Set(new PdfName("CFM"), new PdfName("AESV3"))
            .Set(new PdfName("AuthEvent"), new PdfName("DocOpen"));

        var cfDict = new PdfDictionary()
            .Set(new PdfName("StdCF"), stdCfDict);

        return new PdfDictionary()
            .Set(new PdfName("Filter"), new PdfName("Standard"))
            .Set(new PdfName("V"), new PdfInteger(5))
            .Set(new PdfName("R"), new PdfInteger(6))
            .Set(new PdfName("Length"), new PdfInteger(256))
            .Set(new PdfName("CF"), cfDict)
            .Set(new PdfName("StmF"), new PdfName("StdCF"))
            .Set(new PdfName("StrF"), new PdfName("StdCF"))
            .Set(new PdfName("O"), new PdfHexString(handler.O))
            .Set(new PdfName("U"), new PdfHexString(handler.U))
            .Set(new PdfName("OE"), new PdfHexString(handler.OE))
            .Set(new PdfName("UE"), new PdfHexString(handler.UE))
            .Set(new PdfName("P"), new PdfInteger(handler.PValue))
            .Set(new PdfName("Perms"), new PdfHexString(handler.Perms))
            .Set(new PdfName("EncryptMetadata"), settings.EncryptMetadata ? PdfBoolean.True : PdfBoolean.False);
    }

    /// <summary>
    /// Writes all registered indirect objects, temporarily disabling the encryptor
    /// for the /Encrypt object's slot (its data is already computed encrypted values —
    /// they must NOT be double-encrypted) and, when requested, for the metadata stream.
    ///
    /// The /Encrypt dict contains PdfHexString values that would normally go through
    /// the encryptor if it is active. We disable the encryptor just for that one object.
    ///
    /// ISO 32000-2 §7.6.2: when /EncryptMetadata is false, the metadata stream itself
    /// shall not be encrypted (some indexers and preview tools read /Metadata without
    /// decrypting). The same per-object disable used for /Encrypt exempts /Metadata too.
    /// </summary>
    private static void WriteAllWithEncryptExempt(
        PdfWriter writer,
        CrossReferenceBuilder xref,
        PdfObjectRegistry registry,
        PdfIndirectReference? encryptRef,
        PdfIndirectReference metadataRef,
        PdfEncryptionSettings? encryptionSettings)
    {
        if (encryptRef is null)
        {
            // No encryption — delegate to the normal path.
            registry.WriteAll(writer, xref);
            return;
        }

        var exemptMetadata = encryptionSettings is { EncryptMetadata: false };

        registry.WriteAll(writer, xref, objectNumber =>
        {
            // Disable the encryptor while writing the /Encrypt dict itself, or — when
            // /EncryptMetadata is false — while writing the metadata stream's body.
            if (objectNumber == encryptRef.ObjectNumber
                || (exemptMetadata && objectNumber == metadataRef.ObjectNumber))
            {
                var saved = writer.Encryptor;
                writer.Encryptor = null;
                return () => writer.Encryptor = saved;
            }
            return null;
        });
    }

    /// <summary>
    /// Writes the linearized ("fast web view") layout: the linearization dictionary, the
    /// first-page cross-reference section, the primary hint stream, the first page's objects,
    /// the remaining objects grouped per page, and the main cross-reference section.
    ///
    /// The hint stream's contents depend only on object byte lengths and their layout order
    /// (all internal offsets are stored relative to a coordinate system where the hint stream
    /// has zero length, per ISO 32000-2 §F), so it is computed up front from measured lengths.
    /// The file is then written once with fixed-width placeholders for the absolute offsets in
    /// the linearization dictionary and the first-page xref, which pass 2 patches in place.
    /// </summary>
    private static byte[] WriteLinearized(
        PdfObjectRegistry registry,
        PdfIndirectReference catalogRef,
        PdfIndirectReference pageTreeRef,
        PdfIndirectReference[] pageDictRefs,
        PdfIndirectReference[] pageContentRefs,
        PdfIndirectReference infoRef,
        PdfIndirectReference metadataRef,
        byte[] documentId,
        PdfConformance conformance,
        PdfIndirectReference? outlinesRef = null,
        bool outlinesInFirstPage = false)
    {
        var layout = LinearizedLayoutPlanner.Plan(
            registry, catalogRef, pageTreeRef,
            pageDictRefs, pageContentRefs, infoRef, metadataRef,
            outlinesRef, outlinesInFirstPage);

        var newCatalogRef = new PdfIndirectReference(layout.CatalogObjNum);
        var newInfoRef = layout.OldToNew.TryGetValue(infoRef.ObjectNumber, out var infoNewNum)
            ? new PdfIndirectReference(infoNewNum)
            : (PdfIndirectReference?)null;

        var npages = pageDictRefs.Length;
        // First-page xref covers the contiguous block: lin dict, part 4, hint stream, part 6.
        var fpFirst = layout.LinDictObjNum;
        var fpLast = layout.LinDictObjNum + 1 + layout.Part4Objects.Count + layout.Part6Objects.Count;

        // ── Measure framed byte lengths of every real object ─────────────────────
        var objLen = new Dictionary<int, int>();
        foreach (var (num, val) in layout.Part4Objects) objLen[num] = MeasureObject(num, val);
        foreach (var (num, val) in layout.Part6Objects) objLen[num] = MeasureObject(num, val);
        foreach (var (num, val) in layout.RestObjects) objLen[num] = MeasureObject(num, val);

        // Fixed-width structural lengths (identical in the measure and real writes).
        var headerLen = MeasureLength(w => WriteLinearizedHeader(w, conformance));
        var linDictLen = MeasureLength(w =>
            new LinearizedCrossReferenceBuilder().WriteLinearizationDict(w, layout.LinDictObjNum, layout.FirstPageObjNum, npages));
        var xrefLen = MeasureLength(w =>
            new LinearizedCrossReferenceBuilder().WriteFirstPageXrefPlaceholder(
                w, fpFirst, fpLast, layout.TotalSize, newCatalogRef, newInfoRef, documentId));

        // Hint-relative offset of the first page's first object (part 6). In the hint coordinate
        // system the hint stream has zero length, so this is header + lin dict + xref + part 4.
        var part4Length = layout.Part4Objects.Sum(o => objLen[o.NewObjNum]);
        var firstPageOffset = headerLen + linDictLen + xrefLen + part4Length;

        // ── Build the hint stream from measured lengths ──────────────────────────
        var pageHints = new List<HintStreamBuilder.PageHint>(npages);
        for (var p = 0; p < npages; p++)
        {
            var nums = layout.PageObjectNums[p];
            pageHints.Add(new HintStreamBuilder.PageHint(
                nums.Count, nums.Sum(n => objLen[n]), layout.PageSharedRefs[p]));
        }
        var sharedHints = layout.SharedTableObjNums
            .Select(n => new HintStreamBuilder.SharedHint(objLen[n]))
            .ToList();

        // The first shared object beyond the first page (part 8). Its number and hint-relative
        // offset are only meaningful when there are shared objects not on the first page
        // (nshared_total > nshared_first_page); otherwise qpdf treats them as unused, so 0/0.
        var firstSharedObj = 0;
        var firstSharedOffset = 0;
        if (layout.SharedTableObjNums.Count > layout.NsharedFirstPage)
        {
            firstSharedObj = layout.SharedTableObjNums[layout.NsharedFirstPage];
            // Part 8 is written after every page's own objects (part 6 + all part 7), so its
            // hint-relative offset is the first-page offset plus every page's object bytes.
            var allPageBytes = 0;
            for (var p = 0; p < npages; p++)
                allPageBytes += layout.PageObjectNums[p].Sum(n => objLen[n]);
            firstSharedOffset = firstPageOffset + allPageBytes;
        }

        // Outline hint table: compute H-relative offset and group byte length when outlines exist.
        HintStreamBuilder.OutlineHint? outlineHint = null;
        if (layout.OutlineObjNums.Count > 0)
        {
            var rootNewNum = layout.OutlineObjNums[0];
            // H-relative offset of the root: count bytes in part6Objects before the root.
            var bytesBeforeRoot = 0;
            foreach (var (num, _) in layout.Part6Objects)
            {
                if (num == rootNewNum) break;
                bytesBeforeRoot += objLen[num];
            }
            outlineHint = new HintStreamBuilder.OutlineHint(
                FirstObjNum: rootNewNum,
                FirstObjOffset: firstPageOffset + bytesBeforeRoot,
                ObjectCount: layout.OutlineObjNums.Count,
                GroupLength: layout.OutlineObjNums.Sum(n => objLen[n]));
        }

        var (hintBody, sharedOffset, outlineOffset) = HintStreamBuilder.Build(
            pageHints, firstPageOffset, sharedHints, layout.NsharedFirstPage,
            firstSharedObj, firstSharedOffset, outlineHint);
        var hintBytes = BuildHintStreamObject(layout.HintStreamObjNum, hintBody, sharedOffset,
            outlineHint is not null ? outlineOffset : -1);

        // ── Pass 1: write the file with placeholders, recording real offsets ─────
        var linXref = new LinearizedCrossReferenceBuilder();
        var ms = new MemoryStream(65536);
        var w = new PdfWriter(ms);

        WriteLinearizedHeader(w, conformance);
        linXref.RecordOffset(layout.LinDictObjNum, w.Position);
        var linPh = linXref.WriteLinearizationDict(w, layout.LinDictObjNum, layout.FirstPageObjNum, npages);
        var firstPageXrefOffset = linXref.WriteFirstPageXrefPlaceholder(
            w, fpFirst, fpLast, layout.TotalSize, newCatalogRef, newInfoRef, documentId);

        // Part 4 (document level) is written before the hint stream.
        foreach (var (num, val) in layout.Part4Objects)
        {
            linXref.RecordOffset(num, w.Position);
            WriteIndirectObject(w, num, val);
        }

        var hintOffset = w.Position;
        linXref.RecordOffset(layout.HintStreamObjNum, hintOffset);
        w.WriteRaw(hintBytes);

        // Part 6 (the first page's own objects) follows the hint stream.
        foreach (var (num, val) in layout.Part6Objects)
        {
            linXref.RecordOffset(num, w.Position);
            WriteIndirectObject(w, num, val);
        }
        var firstPageEnd = w.Position; // /E — end of the first page (part 6)

        foreach (var (num, val) in layout.RestObjects)
        {
            linXref.RecordOffset(num, w.Position);
            WriteIndirectObject(w, num, val);
        }

        var (mainXrefOffset, tOffset) = linXref.WriteMainXrefAndTrailer(
            w, layout.RestObjects.Count, layout.TotalSize, newCatalogRef, newInfoRef, documentId);
        LinearizedCrossReferenceBuilder.WriteFinalStartxref(w, firstPageXrefOffset);
        w.Flush();
        var totalLength = w.Position;

        // ── Pass 2: patch the fixed-width offset fields ──────────────────────────
        var buf = ms.GetBuffer();
        linXref.PatchFirstPageXref(buf, mainXrefOffset);
        LinearizedCrossReferenceBuilder.PatchLinDict(
            buf, linPh, totalLength, hintOffset, hintBytes.Length, firstPageEnd, tOffset);

        return ms.ToArray();
    }

    // The tags of the subsets written so far, or null when the file is written as PDF 2.0, which is
    // the case with no conformance claim (see the header written in Save). ISO 32000-1, 9.6.4, which
    // governs a file written as PDF 1.7, says different subsets in one file shall have different
    // tags; ISO 32000-2, 9.9.2, asks it only of different subsets of the same font, which one handle
    // per font program already gives. Fonts are visited in registration order, so the first keeps
    // its glyph-set tag and a later one that clashes gets a new tag.
    private HashSet<string>? NewSubsetTagSet() =>
        Conformance == PdfConformance.None ? null : new HashSet<string>(StringComparer.Ordinal);

    private static void WriteLinearizedHeader(PdfWriter w, PdfConformance conformance)
    {
        w.WriteAscii("%PDF-"u8);
        w.WriteAscii(conformance == PdfConformance.None ? "2.0"u8 : "1.7"u8);
        w.WriteAscii("\n%"u8);
        w.WriteRaw([0xE2, 0xE3, 0xCF, 0xD3]);
        w.WriteAscii("\n"u8);
    }

    private static void WriteIndirectObject(PdfWriter writer, int objNum, PdfObject value)
    {
        new PdfIndirectObject(objNum, value).WriteTo(writer);
        writer.WriteByte((byte)'\n');
    }

    /// <summary>Returns the number of bytes <paramref name="write"/> emits to a throwaway writer.</summary>
    private static int MeasureLength(Action<PdfWriter> write)
    {
        var w = new PdfWriter(Stream.Null);
        write(w);
        return (int)w.Position;
    }

    /// <summary>Returns the framed byte length of a single indirect object (including the trailing newline).</summary>
    private static int MeasureObject(int objNum, PdfObject value)
        => MeasureLength(w => WriteIndirectObject(w, objNum, value));

    /// <summary>
    /// Builds the hint-stream indirect object: a FlateDecode-compressed stream carrying the
    /// hint-table body, with <c>/S</c> pointing at the shared-object table within the decoded
    /// body and the optional <c>/O</c> key pointing at the outline hint table (§F.3.4).
    /// Pass <paramref name="outlineOffset"/> as <c>-1</c> when no outlines are present.
    /// </summary>
    private static byte[] BuildHintStreamObject(int objNum, byte[] hintBody, int sharedOffset, int outlineOffset = -1)
    {
        var compMs = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(compMs, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            z.Write(hintBody);
        var compressed = compMs.ToArray();

        var ms = new MemoryStream();
        var w = new PdfWriter(ms);
        WriteIntAscii(w, objNum);
        w.WriteAscii(" 0 obj\n<< /Filter /FlateDecode /S "u8);
        WriteIntAscii(w, sharedOffset);
        if (outlineOffset >= 0)
        {
            w.WriteAscii(" /O "u8);
            WriteIntAscii(w, outlineOffset);
        }
        w.WriteAscii(" /Length "u8);
        WriteIntAscii(w, compressed.Length);
        w.WriteAscii(" >>\nstream\n"u8);
        w.WriteRaw(compressed);
        w.WriteAscii("\nendstream\nendobj\n"u8);
        return ms.ToArray();
    }

    private static void WriteIntAscii(PdfWriter w, int n)
    {
        Span<byte> b = stackalloc byte[12];
        System.Buffers.Text.Utf8Formatter.TryFormat(n, b, out var len);
        w.WriteAscii(b[..len]);
    }

    /// <summary>
    /// Computes a 16-byte document identifier via MD5 over the document's
    /// identifying attributes (title, producer, page count, timestamp).
    /// Using MD5 for fingerprinting is explicitly recommended by ISO 32000-2 §14.4;
    /// this is NOT a security hash.
    /// </summary>
    private byte[] ComputeDocumentId(DateTimeOffset ts)
    {
        var sb = new StringBuilder();
        sb.Append(Info.Title ?? string.Empty);
        sb.Append('|');
        sb.Append(Info.Producer ?? "VellumPdf");
        sb.Append('|');
        sb.Append(_pages.Count);
        sb.Append('|');
        sb.Append(ts.ToUnixTimeMilliseconds());
        var input = Encoding.UTF8.GetBytes(sb.ToString());
        return Md5.HashData(input);
    }

    /// <summary>
    /// Writes <c>/Lang</c> into <paramref name="catalog"/> when <paramref name="language"/>
    /// is non-null and non-whitespace. Called from both the regular Save path and the
    /// signing placeholder path so neither drifts out of sync.
    /// The string takes the form <see cref="PdfLiteralString.FromAsciiOrUnicode"/> gives.
    /// </summary>
    private static void ApplyLanguage(PdfDictionary catalog, string? language)
    {
        var trimmed = language?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return;
        catalog.Set(new PdfName("Lang"), PdfLiteralString.FromAsciiOrUnicode(trimmed));
    }

    /// <summary>
    /// Builds the full /Outlines indirect object tree from the flat list of
    /// <see cref="_outlineEntries"/>, allocating all refs in <paramref name="registry"/>.
    /// Returns the /Outlines root ref.
    /// </summary>
    private PdfIndirectReference BuildOutlineTree(
        PdfObjectRegistry registry,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap)
    {
        // We model outline items at each level as a doubly-linked list.
        // Algorithm: walk entries in order; maintain a stack of the last open item
        // at each level so /Parent, /Prev, /Next can be wired.

        // Reserve refs for every item up front so we can set back-links.
        var itemRefs = new PdfIndirectReference[_outlineEntries.Count];
        for (var i = 0; i < _outlineEntries.Count; i++)
            itemRefs[i] = registry.Reserve();

        var outlinesRef = registry.Reserve();

        // We'll track, for each level, the ref of the last item at that level so
        // /Prev / /Next links work correctly without a second pass.
        // Stack: index = level, value = index into _outlineEntries of the last open entry at that level.
        var lastAtLevel = new Dictionary<int, int>(); // level → entry index of last item at that level
        var firstAtLevel = new Dictionary<int, int>(); // level → entry index of first item at that level

        // Children: each item that has children gets /First, /Last, /Count set.
        // We accumulate a list of direct children refs per parent entry index.
        var childrenOf = new Dictionary<int, List<int>>(); // parent entry index → list of child entry indices

        // Assign parents: each entry's parent is the last entry at (level-1),
        // or the root outlines dict if level == 0.
        var parentItemIndex = new int[_outlineEntries.Count]; // -1 means root
        for (var i = 0; i < _outlineEntries.Count; i++)
        {
            var level = _outlineEntries[i].Level;
            if (level == 0)
            {
                parentItemIndex[i] = -1; // root
            }
            else
            {
                // Find last entry at level-1
                var parentLevel = level - 1;
                parentItemIndex[i] = lastAtLevel.TryGetValue(parentLevel, out var pi) ? pi : -1;
            }

            // Register as child of parent
            var pid = parentItemIndex[i];
            if (!childrenOf.TryGetValue(pid, out var list))
            {
                list = [];
                childrenOf[pid] = list;
            }
            list.Add(i);

            lastAtLevel[level] = i;
            if (!firstAtLevel.ContainsKey(level))
                firstAtLevel[level] = i;
        }

        // Wire /Prev and /Next among siblings (entries that share the same parent).
        // Group siblings by parentItemIndex.
        var siblingsByParent = new Dictionary<int, List<int>>(); // parent → ordered sibling list
        for (var i = 0; i < _outlineEntries.Count; i++)
        {
            var pid = parentItemIndex[i];
            if (!siblingsByParent.TryGetValue(pid, out var siblings))
            {
                siblings = [];
                siblingsByParent[pid] = siblings;
            }
            siblings.Add(i);
        }

        // Now build each item dict.
        for (var i = 0; i < _outlineEntries.Count; i++)
        {
            var entry = _outlineEntries[i];
            var title = PdfLiteralString.FromUnicodeWithin(entry.Title, PdfALimits.Applies(Conformance));

            // /Dest [pageRef /XYZ left top null]
            pageRefMap.TryGetValue(entry.DestPage, out var destPageRef);
            var dest = new PdfArray([
                destPageRef ?? (PdfObject)PdfNull.Instance,
                new PdfName("XYZ"),
                new PdfReal(entry.DestLeft),
                new PdfReal(entry.DestTop),
                PdfNull.Instance,
            ]);

            // /Parent ref — either the outlines root or a parent item
            var pid = parentItemIndex[i];
            PdfObject parentRef = pid == -1 ? (PdfObject)outlinesRef : itemRefs[pid];

            var itemDict = new PdfDictionary()
                .Set(new PdfName("Title"), title)
                .Set(new PdfName("Parent"), parentRef)
                .Set(new PdfName("Dest"), dest);

            // /Prev and /Next from sibling list
            var siblings = siblingsByParent[pid];
            var sibIdx = siblings.IndexOf(i);
            if (sibIdx > 0)
                itemDict.Set(new PdfName("Prev"), itemRefs[siblings[sibIdx - 1]]);
            if (sibIdx < siblings.Count - 1)
                itemDict.Set(new PdfName("Next"), itemRefs[siblings[sibIdx + 1]]);

            // /First, /Last, /Count for items that have children.
            // ISO 32000-2 §12.3.3: /Count = +N when the item is open (expanded),
            // and -N when closed (collapsed). N is the count of visible open descendants
            // (direct children + recursively open sub-items of those children).
            if (childrenOf.TryGetValue(i, out var myChildren) && myChildren.Count > 0)
            {
                var visibleCount = CountVisibleDescendants(i, childrenOf, _outlineEntries);
                var countValue = entry.IsExpanded ? visibleCount : -visibleCount;
                itemDict
                    .Set(new PdfName("First"), itemRefs[myChildren[0]])
                    .Set(new PdfName("Last"), itemRefs[myChildren[^1]])
                    .Set(new PdfName("Count"), new PdfInteger(countValue));
            }

            registry.SetValue(itemRefs[i], itemDict);
        }

        // Build the /Outlines root dict.
        var rootChildren = siblingsByParent.TryGetValue(-1, out var rootSiblings) ? rootSiblings : [];
        // Root /Count = number of visible (open) items at the first level plus all
        // recursively visible descendants of those that are open (ISO 32000-2 §12.3.3).
        var rootCountAll = CountVisibleDescendants(-1, childrenOf, _outlineEntries);

        var outlinesDict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("Outlines"));

        if (rootChildren.Count > 0)
        {
            outlinesDict
                .Set(new PdfName("First"), itemRefs[rootChildren[0]])
                .Set(new PdfName("Last"), itemRefs[rootChildren[^1]])
                .Set(new PdfName("Count"), new PdfInteger(rootCountAll));
        }

        registry.SetValue(outlinesRef, outlinesDict);
        return outlinesRef;
    }

    /// <summary>
    /// Counts the visible descendants of <paramref name="itemIndex"/> per ISO 32000-2 §12.3.3.
    /// For a given parent, the visible count is the number of its direct children plus, for each
    /// child that is open (<see cref="PdfOutlineEntry.IsExpanded"/> = true), its own visible
    /// descendants recursively.
    /// </summary>
    /// <param name="itemIndex">The parent's index into <paramref name="entries"/>, or -1 for the root outline dict.</param>
    /// <param name="childrenOf">Map of parent index → list of child entry indices.</param>
    /// <param name="entries">The flat ordered list of outline entries.</param>
    private static int CountVisibleDescendants(
        int itemIndex,
        Dictionary<int, List<int>> childrenOf,
        IReadOnlyList<PdfOutlineEntry> entries)
    {
        if (!childrenOf.TryGetValue(itemIndex, out var children) || children.Count == 0)
            return 0;
        var total = children.Count;
        foreach (var child in children)
        {
            // Only recurse into children that are open — closed children hide their subtrees.
            if (entries[child].IsExpanded)
                total += CountVisibleDescendants(child, childrenOf, entries);
        }
        return total;
    }

    /// <summary>Releases the document; subsequent <see cref="Save"/> or <see cref="Encrypt"/> calls throw.</summary>
    public void Dispose() => _disposed = true;
}
