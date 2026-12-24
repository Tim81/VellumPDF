// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.IO;

namespace VellumPdf.Document;

/// <summary>
/// Represents a single structure element (/StructElem) in the PDF logical
/// structure tree (ISO 32000-2 §14.7).
/// </summary>
public sealed class PdfStructElem
{
    /// <summary>Structure type, e.g. "P", "H1", "H2", "Table", "TR", "TD", "L", "Figure".</summary>
    /// <remarks>
    /// <b><see cref="AddLinkReference"/> and <see cref="AddFormFieldReference(string)"/> check it.</b> The first throws
    /// <see cref="InvalidOperationException"/> at the call unless the type is <c>Link</c>, the second unless it is <c>Form</c>.
    /// Under a PDF/A or PDF/UA-1 claim <c>Save</c> refuses a <c>Form</c> element that holds marked content added with
    /// <see cref="AddMarkedContent"/> and no field reference. <b>Do not pass</b> a <c>Form</c> element built only with
    /// <see cref="Mcid"/> or <see cref="AddChild"/> to such a document, because a later major refuses it (ISO 32000-1, Table 340).
    /// </remarks>
    public string StructType { get; }

    /// <summary>The page that owns this element's marked content.</summary>
    /// <remarks>
    /// The page the element's <c>/Pg</c> names when set; without it, for an element whose <see cref="Mcid"/> is -1, the page of
    /// its first marked-content kid, then of its first leaf descendant. An element with an <c>Mcid</c> of 0 or more takes no page
    /// from a descendant. A marked-content kid on another page is written as a marked-content reference that names its own
    /// page (ISO 32000-1, 14.7.4.2, Table 324), so the content of an element can sit on pages other than this one. For a kid added
    /// with <see cref="AddMarkedContent"/> or <see cref="AddLinkReference"/>, a page that belongs to no document is refused at
    /// the call, and <c>Save</c> of a tagged document refuses a page of another document.
    /// <para><b>An element with an <see cref="Mcid"/> of 0 or more and no page, or a page that is not one of the document's
    /// pages, is refused.</b> <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> of a tagged document throw
    /// <see cref="InvalidOperationException"/> before anything is written. An <see cref="Mcid"/> numbers marked content on a page,
    /// and the file names that page in the element's <c>/Pg</c> entry (ISO 32000-2, 14.7.5.2; ISO 32000-1, 14.7.4.2); a page the
    /// document does not hold is not in its file, so the element could not name it and the file would not comply. The page of a
    /// parent element is not taken over: ISO 32000-2, Table 355 requires <c>/Pg</c> on the element whose <c>/K</c> is an
    /// integer. Set this property to one of the document's pages, or <see cref="Mcid"/> to -1 if the element has no marked
    /// content, and save again.</para>
    /// <para><b>Do not pass</b> a page of another document, or one built with the <see cref="PdfPage"/> constructor, with an
    /// <see cref="Mcid"/> of -1: the save accepts it, the element's <c>/Pg</c> does not name it, and a later major refuses it.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> of a
    /// tagged document, not from this setter, for an element with an <see cref="Mcid"/> of 0 or more whose page is null or not
    /// one of the document's pages.</exception>
    public PdfPage? Page { get; set; }

    /// <summary>
    /// Marked-content identifier (MCID) on the page.
    /// -1 means this is a grouping element (e.g. Table, TR) with no direct MCID.
    /// </summary>
    /// <remarks>
    /// <b>An element whose Mcid is 0 or more takes no kid from <see cref="AddMarkedContent"/>, <see cref="AddLinkReference"/> or
    /// <see cref="AddFormFieldReference(string)"/>.</b> They throw <see cref="InvalidOperationException"/> at the call for such an
    /// element, because it writes only that integer as its <c>/K</c>. An <c>Mcid</c> set to 0 or more after such a kid was added
    /// is refused by <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> of a tagged document with
    /// <see cref="InvalidOperationException"/>, before anything is written; set it back to -1 and save again.
    /// <para><b>An Mcid of 0 or more with no page, or a page that is not one of the document's pages, is refused</b> by the same
    /// three calls of a tagged document; see <see cref="Page"/>.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> of a
    /// tagged document, not from this setter, for a value of 0 or more on an element that was given marked content, link or form
    /// field references, or whose <see cref="Page"/> is null or not one of the document's pages.</exception>
    public int Mcid { get; set; } = -1;

    /// <summary>
    /// Optional alternate text. Written as the <c>/Alt</c> entry on the struct elem dict
    /// when non-null. Used primarily for <c>Figure</c> elements (PDF/UA and PDF/A-2a).
    /// </summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> The value is a text string written as UTF-16BE (one byte a character where <c>Save</c> says so)
    /// (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of, so <c>Save</c>
    /// writes U+FFFD in its place. A well-formed value keeps its characters.
    /// <para><b>Do not pass</b> a lone surrogate. It is substituted today, and version 3.0 will
    /// refuse it.</para>
    /// <para><b>A blank value does not describe a form field.</b> Under <see cref="PdfConformance.PdfUA1"/> the save throws
    /// <see cref="InvalidOperationException"/> for a widget on a page whose field has no <c>FormFieldOptions.Description</c>
    /// and whose <c>Form</c> element has an <c>AltText</c> that is <see langword="null"/>, empty or only white space
    /// (ISO 14289-1, 7.18.1). Set it and save again.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.
    /// It is written, and so refused, only in a tagged document. A value that is over the limit only as
    /// UTF-16BE can be written one byte a character instead, as <c>Save</c> describes.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value in a tagged document over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? AltText { get; set; }

    /// <summary>
    /// Optional per-element language override (BCP 47 / RFC 5646, e.g. <c>"en-US"</c>).
    /// Written as the <c>/Lang</c> entry on this struct element dict when non-null.
    /// Overrides the document-level <c>/Lang</c> for this element and its children.
    /// </summary>
    /// <remarks>
    /// <b>A lone UTF-16 surrogate is written as U+FFFD.</b> <c>/Lang</c> is a text string written as
    /// UTF-16BE (ISO 32000-2, 7.9.2.2.1), which an unpaired surrogate cannot be part of, so
    /// <c>Save</c> writes U+FFFD in its place.
    /// <para><b>Do not pass</b> a lone surrogate. It is substituted today, and version 3.0 will
    /// refuse it.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the save</b> (ISO 19005-2,
    /// 6.1.13). <b>Do not pass</b> one.
    /// It is written, and so refused, only in a tagged document.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for a value in a tagged document over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>.</exception>
    public string? Language { get; set; }

    /// <summary>
    /// For table header (<c>TH</c>) elements — the <c>/Scope</c> value (<c>"Column"</c> or
    /// <c>"Row"</c>). Emitted as <c>/A &lt;&lt; /O /Table /Scope /&lt;value&gt; &gt;&gt;</c>;
    /// required by PDF/UA-1 (ISO 14289-1 clause 7.5) so data cells can resolve their headers.
    /// </summary>
    /// <remarks>
    /// <b>A value that holds the null character is refused</b> by the setter with
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>value</c>), and the value is not changed, because
    /// a name holds no null character (ISO 32000-2, 7.3.5). <b>Under a PDF/A conformance claim a value
    /// that is longer than 127 bytes once trimmed is refused by the save</b> (ISO 19005-2, 6.1.13) when the
    /// element is reachable from the structure tree of a tagged document; see
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/>. The value is written as a name with one Latin-1 byte
    /// per character, and a character above U+00FF as the closest byte or <c>?</c>.
    /// <para><b>Do not pass</b> a character above U+00FF. It is written as the closest Latin-1 byte or <c>?</c> today, and version 3.0
    /// will refuse it.</para>
    /// </remarks>
    public string? TableHeaderScope
    {
        get => _tableHeaderScope;
        set
        {
            Core.NameRules.RefuseNull(value, nameof(value));
            _tableHeaderScope = value;
        }
    }

    private string? _tableHeaderScope;

    /// <summary>
    /// For table cell (<c>TH</c>/<c>TD</c>) elements — the number of rows the cell spans.
    /// Merged into the same <c>/A &lt;&lt; /O /Table ... &gt;&gt;</c> attribute dictionary as
    /// <see cref="TableHeaderScope"/>, per ISO 32000-1 14.8.5.7 Table 349. A value of 1 or less is
    /// never written: Table 349 defaults an absent <c>/RowSpan</c> to 1, so an unspanned cell keeps
    /// the exact bytes it had before this attribute existed. ISO 14289-1:2014 clause 7.5 requires a
    /// table header to be tagged according to Table 349, and a validator checks each row's column
    /// count against these two values; without them, a spanning cell's single structure element
    /// claims a one-by-one slot and the row it covers reads one column short.
    /// </summary>
    public int? TableRowSpan { get; set; }

    /// <summary>
    /// For table cell (<c>TH</c>/<c>TD</c>) elements — the number of columns the cell spans. See
    /// <see cref="TableRowSpan"/>: same attribute dictionary, same Table 349 default of 1, same
    /// row-width check.
    /// </summary>
    public int? TableColSpan { get; set; }

    private PdfRectangle? _boundingBox;

    /// <summary>
    /// The element's bounding box in default user space. Written as
    /// <c>/A &lt;&lt; /O /Layout /BBox [left bottom right top] &gt;&gt;</c> (ISO 32000-1, 14.8.5.4.3,
    /// Table 344; ISO 32000-2, Table 379). Null, the default, writes none.
    /// </summary>
    /// <remarks>
    /// <b>Under a PDF/A-2 claim the save of a tagged document refuses a number of magnitude above
    /// 3.403 × 10^38</b> with <see cref="InvalidOperationException"/>, before anything is written,
    /// because ISO 19005-2, 6.1.13 allows no larger real and the file would not comply. The setter
    /// accepts it.
    /// <para/>
    /// <b>A box with a number that is not finite, with its left edge right of its right edge, or with
    /// its bottom edge above its top edge is refused</b> by the setter with
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>value</c>), and the value is not changed.
    /// Table 344 gives the four numbers as left, bottom, right and top, and a PDF number is written in
    /// decimal digits (ISO 32000-2, 7.3.3), so NaN and infinity cannot be written. A box of no width or
    /// height is accepted.
    /// <para><b>Do not set</b> it on an element whose content is on more than one page, or is not one
    /// rectangle: Table 344 gives the attribute to an element that lies on a single page and occupies
    /// a single rectangle. Nothing checks this.</para>
    /// <para><b>Do not pass</b> a number of magnitude above 3.403 × 10^38, the real range of ISO 19005-2,
    /// 6.1.13. Without a PDF/A claim it is written; do not rely on that.</para>
    /// <para>Layout sets it on the <c>Figure</c> of an image and a pie chart and on each page's
    /// <c>Table</c>, and VellumPdf.Barcodes on the <c>Figure</c> of a barcode, except under a transform
    /// from <c>PdfCanvas.Concat</c>. The library does not
    /// work out a box for an element you register yourself, so set it on your own
    /// <c>Figure</c> or <c>Table</c>: ISO 32000-1 requires it for a figure or table that appears in its
    /// entirety on one page.
    /// From a Layout rectangle, <c>DrawContext.ToPdfRect</c> gives <c>(x, y, w, h)</c>, and the box is
    /// <c>new PdfRectangle(x, y, x + w, y + h)</c>. Numbers you draw under a transform of your own are
    /// not default user space; transform them first.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The box is refused, as the remarks give.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="PdfDocument.Save(System.IO.Stream)"/>,
    /// <see cref="PdfDocument.SaveAsync(System.IO.Stream, System.Threading.CancellationToken)"/> or
    /// <see cref="PdfDocument.PrepareForSigning(SignaturePlaceholderOptions)"/>, not from this property, when a tagged
    /// document with a PDF/A-2 claim holds the element in its structure tree and a number of the box has a magnitude
    /// above 3.403 × 10^38.
    /// </exception>
    public PdfRectangle? BoundingBox
    {
        get => _boundingBox;
        set
        {
            if (value is not null)
                RefuseBadBox(value);
            _boundingBox = value;
        }
    }

    private static void RefuseBadBox(PdfRectangle box)
    {
        string? fault = null;
        if (!double.IsFinite(box.LlX) || !double.IsFinite(box.LlY) || !double.IsFinite(box.UrX) || !double.IsFinite(box.UrY))
            fault = "holds a number that is not finite. A PDF number is written in decimal digits (ISO 32000-2, " +
                "7.3.3), and NaN or infinity cannot be written that way. Give four finite numbers";
        else if (box.LlX > box.UrX)
            fault = "has its left edge right of its right edge. ISO 32000-1, Table 344 gives a BBox as left, bottom, " +
                "right, top. Give the four numbers in that order";
        else if (box.LlY > box.UrY)
            fault = "has its bottom edge above its top edge. ISO 32000-1, Table 344 gives a BBox as left, bottom, " +
                "right, top. Give the four numbers in that order";

        if (fault is not null)
            throw new ArgumentException(
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"The BoundingBox [{box.LlX} {box.LlY} {box.UrX} {box.UrY}] {fault}, or set null to write no box."),
                "value");
    }

    // The nine names of ISO 32000-1 Table 347, which ISO 32000-2 Table 382 keeps. Ordinal and
    // case-sensitive.
    private static readonly HashSet<string> ListNumberingNames = new(StringComparer.Ordinal)
    {
        "None", "Disc", "Circle", "Square", "Decimal", "UpperRoman", "LowerRoman", "UpperAlpha", "LowerAlpha",
    };

    private string? _listNumbering;

    /// <summary>
    /// For list (<c>L</c>) elements, the <c>/ListNumbering</c> value. Written as
    /// <c>/A &lt;&lt; /O /List /ListNumbering /&lt;value&gt; &gt;&gt;</c>; ISO 14289-1 clause 7.6 requires it on
    /// the <c>L</c> of an ordered list (ISO 32000-1, 14.8.5.5, Table 347).
    /// </summary>
    /// <remarks>
    /// <b>A name outside Table 347 is refused at the call.</b> The setter throws
    /// <see cref="ArgumentException"/> for any value other than <c>None</c>, <c>Disc</c>,
    /// <c>Circle</c>, <c>Square</c>, <c>Decimal</c>, <c>UpperRoman</c>, <c>LowerRoman</c>,
    /// <c>UpperAlpha</c> or <c>LowerAlpha</c>, compared exactly: case, white space and the empty
    /// string all count. <b>The setter throws <see cref="InvalidOperationException"/> on an
    /// element whose <see cref="StructType"/> is not <c>L</c></b>, because 14.8.5.5 allows the
    /// attribute on an <c>L</c> only; the type cannot change after construction. Null, the
    /// default, writes nothing and is always accepted.
    /// <para>The save writes the value as given and does not check that the list is ordered or that
    /// its labels match: that is the caller's to keep true.
    /// <b>Do not pass</b> the <c>Ordered</c>, <c>Unordered</c> or <c>Description</c> values of
    /// ISO 32000-2: they are refused, because the setter does not know the claim and takes only the
    /// names both editions list.
    /// <b>Do not</b> leave a nested unordered <c>L</c> null under an ordered one: the attribute is
    /// inherited (14.8.5.5), so set <c>None</c> or a bullet name on it.
    /// The alphabet that <c>UpperAlpha</c> and <c>LowerAlpha</c> stand for comes from the
    /// <c>/Lang</c> in effect for the element (14.8.5.5), not from this property.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The value is not null and not one of the nine names.</exception>
    /// <exception cref="InvalidOperationException">This element's <see cref="StructType"/> is not <c>L</c>.</exception>
    public string? ListNumbering
    {
        get => _listNumbering;
        set
        {
            if (value is not null)
            {
                if (!ListNumberingNames.Contains(value))
                    throw new ArgumentException(
                        $"'{Core.NameRules.Quote(value)}' is not a ListNumbering value of ISO 32000-1 Table 347 that this setter takes. " +
                        "Pass None, Disc, Circle, Square, Decimal, UpperRoman, LowerRoman, UpperAlpha or LowerAlpha, spelled exactly " +
                        "so (ISO 32000-2, Table 382 lists them too), or null to write no attribute.",
                        nameof(value));
                if (!string.Equals(StructType, "L", StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        $"ListNumbering belongs on an L element, not on '{StructType}' (ISO 32000-1, 14.8.5.5).");
            }
            _listNumbering = value;
        }
    }

    private readonly List<PdfStructElem> _children = [];

    // The ordered kid list, which holds element kids and content kids in call order. It stays null until
    // the first content kid is added, so a tree built with AddChild alone carries no second list and
    // reads its kids from _children. PreOrder indexes _children, so that list is kept as it is.
    private List<StructKid>? _kids;

    // What this element already holds, so a repeat is refused at the call without a scan of the kid list.
    private HashSet<(PdfPage Page, int Mcid)>? _mcidKids;
    private HashSet<(PdfPage Page, PdfLinkAnnotation Link)>? _linkKids;
    private HashSet<(string Name, string? Export)>? _fieldKids;

    /// <summary>Child structure elements (for grouping elements such as Table, TR, L, LI).</summary>
    /// <remarks>
    /// <b>Only element kids are listed.</b> Marked content, a link reference and a form field reference
    /// added with <see cref="AddMarkedContent"/>, <see cref="AddLinkReference"/> and
    /// <see cref="AddFormFieldReference(string)"/> are not elements, so they are not here, and the
    /// elements keep their order among them in what <c>Save</c> writes.
    /// </remarks>
    public IReadOnlyList<PdfStructElem> Children => _children;

    internal int KidCount => _kids?.Count ?? _children.Count;

    internal bool HasContentKids => _kids is not null;

    internal StructKid KidAt(int index) => _kids is null ? StructKid.OfElement(_children[index]) : _kids[index];

    private List<StructKid> ContentKids()
    {
        if (_kids is null)
        {
            _kids = new List<StructKid>(_children.Count + 1);
            foreach (var child in _children)
                _kids.Add(StructKid.OfElement(child));
        }

        return _kids;
    }

    /// <summary>Creates a structure element of the given structure type.</summary>
    public PdfStructElem(string structType) => StructType = structType;

    /// <summary>Adds a child struct element and returns it (fluent helper).</summary>
    /// <remarks>
    /// <b>An element that is its own ancestor is refused when the structure tree is built, not here.</b>
    /// A child that is this element, or that already holds this element somewhere in its own subtree,
    /// closes a cycle, and a walk over a cycle would never end.
    /// <c>Save</c> therefore throws <see cref="InvalidOperationException"/> for a tagged document whose
    /// structure tree reaches such an element. This call accepts it, because the cycle is harmless to a save that never walks it: a document that is not tagged, or that was tagged after the element was registered. An element reached by two
    /// routes without a cycle is accepted here too, and <c>Save</c> of a tagged document throws
    /// <see cref="InvalidOperationException"/> for it. When it, or an element below it, holds a kid added with
    /// <see cref="AddMarkedContent"/>, <see cref="AddLinkReference"/> or <see cref="AddFormFieldReference(string)"/>, the throw
    /// comes before anything is written; otherwise it comes after writing has begun, and the document cannot be saved again.
    /// <para>A <c>Form</c> element that holds a form field reference takes no other kid under a PDF/A or PDF/UA claim; adding a child
    /// to it is refused by <c>Save</c>, not here (see <see cref="AddFormFieldReference(string)"/>).</para>
    /// <para><b>The depth of the tree is not limited by <c>Save</c>.</b> The walks that number and
    /// write the tree do not recurse, so a tree's depth does not depend on the stack of the
    /// calling thread. Where each element has one parent, the walks take time and memory in
    /// proportion to the number of elements; <c>Linearize</c> takes longer than that on a very large
    /// tree. An element added under two parents is walked once per path, so the time can grow
    /// exponentially with the depth before <c>Save</c> refuses the tree with
    /// <see cref="InvalidOperationException"/>.</para>
    /// <para>A null <paramref name="child"/> is stored and refused where the structure
    /// tree is built: a document that is not tagged never builds it, so such a document saves. It is
    /// not refused at this call. <b>Do not pass</b> a null child or a child that closes a cycle: a
    /// later major refuses both here.</para>
    /// <para><b>Do not build</b> a tree deeper than a reader can walk. ISO 32000-2 Annex C, Table
    /// C.1 (row "Nested objects"), warns that a PDF processor may implement recursive algorithms
    /// that fail on excessively nested constructs, so a file this library saves can be one that
    /// such a reader cannot open.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <c>Save</c>, not from this call, when the document is tagged and the element is
    /// reachable from the structure tree and holds a null child. <c>ParamName</c> is <c>child</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c>, not from this call, when the document is tagged and
    /// the structure tree reaches an element that is its own ancestor, an element by more than one path, or a
    /// <c>Form</c> element that holds a form field reference and another kid under a PDF/A or PDF/UA claim.
    /// </exception>
    public PdfStructElem AddChild(PdfStructElem child)
    {
        _children.Add(child);
        _kids?.Add(StructKid.OfElement(child));
        return child;
    }

    // What every content-kid member refuses before it looks at its own arguments' meaning: an element
    // with Mcid 0 or more writes only that integer, so a kid added to it would never reach the file.
    private void RefuseWhenLeaf(string member)
    {
        if (Mcid >= 0)
            throw new InvalidOperationException(
                $"{member} was called on a {StructType} structure element whose Mcid is {Mcid}. An element with an Mcid of 0 or more " +
                "writes only that integer as its /K and ignores every other kid, so the kid would be lost. Set Mcid to -1 and add each " +
                "marked-content sequence with AddMarkedContent instead.");
    }

    // A page built with the constructor belongs to no document, so no save can resolve it. A page of another document
    // cannot be told apart here, because an element holds no document; Save refuses it.
    private static void RefuseDetachedPage(PdfPage page)
    {
        if (page.Owner is null)
            throw new ArgumentException(
                "The page was built with the PdfPage constructor, so it belongs to no document. A structure element names the page " +
                "of its content by an indirect reference to a page object (ISO 32000-2, Table 357 and Table 358), and no file holds " +
                "this page. Pass a page that PdfDocument.AddPage returned.",
                nameof(page));
    }

    /// <summary>
    /// Adds the marked-content sequence of <paramref name="page"/> whose <c>/MCID</c> is <paramref name="mcid"/> as a kid of this
    /// element, after the kids already added, and returns this element.
    /// </summary>
    /// <remarks>
    /// <b>An argument outside the rule is refused here.</b> A null <paramref name="page"/> throws
    /// <see cref="ArgumentNullException"/>. A page built with the <see cref="PdfPage"/> constructor, which belongs to no
    /// document, throws <see cref="ArgumentException"/> (<c>ParamName</c> <c>page</c>). An <paramref name="mcid"/> below 0 or
    /// above 1,000,000 throws <see cref="ArgumentOutOfRangeException"/> (<c>ParamName</c> <c>mcid</c>): the parent tree holds an
    /// array indexed by MCID per page, and the writer caps its length at that bound. The same page and MCID already added to this
    /// element throws <see cref="ArgumentException"/> (<c>ParamName</c> <c>mcid</c>). An element whose <see cref="Mcid"/> is 0
    /// or more throws <see cref="InvalidOperationException"/>, because it writes only that integer. No kid is added by a call
    /// that throws.
    /// <para>The kid is written as the integer MCID when <paramref name="page"/> is the page the element's <c>/Pg</c> names,
    /// which is <see cref="Page"/> when that is set and otherwise the page of the first marked-content kid added; on any other
    /// page it is written as a marked-content reference dictionary (ISO 32000-1, 14.7.4.2, Table 324). A page that holds an MCID
    /// kid is given a <c>/StructParents</c> key in the parent tree, and each MCID of it points back at this element (14.7.4.4).</para>
    /// <para><b>The save refuses three things for an element that holds a kid from any of these members.</b> Those members are
    /// this one, <see cref="AddLinkReference"/> and both <c>AddFormFieldReference</c> overloads. For a
    /// <see cref="PdfDocument.Tagged"/> document, <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> throw
    /// <see cref="InvalidOperationException"/>, before anything is written, when the structure tree reaches such an element by
    /// more than one path, when the element is its own ancestor, or when its <see cref="Mcid"/> was set to 0 or more. Setting
    /// <c>Mcid</c> back to -1 fixes the third on the same document. No member removes a kid, so for the other two the structure is built in a new document.</para>
    /// <para><b>The same calls refuse, the same way, what needs the document:</b> a <paramref name="page"/> that is not one of
    /// the saving document's pages, the same page and MCID claimed by two elements, and, under a PDF/A or PDF/UA-1 claim,
    /// marked content on a <c>Form</c> element. For these the structure is built in a new document. Each of these messages names a structure
    /// element type, except the one for a cycle that no element with such a kid is on; do not rely on a message to name the
    /// kid.</para>
    /// <para><b>The save does not check that the marked-content sequence exists.</b> <see cref="PdfPage.ContentBytes"/> accepts
    /// any bytes, so nothing here can tell whether the page's content stream draws a sequence with this MCID. <b>Do not pass</b>
    /// an MCID the page never draws: the file then holds a structure kid with no content, and a validator reports it. Pass the MCID that
    /// a <c>BeginMarkedContent</c> call of <see cref="Canvas.PdfCanvas"/> returned.</para>
    /// </remarks>
    /// <param name="page">The page whose content stream holds the sequence.</param>
    /// <param name="mcid">The marked-content identifier, unique within that page's content stream.</param>
    /// <returns>This element, so kids chain in reading order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> belongs to no document (<c>ParamName</c> <c>page</c>), or this
    /// element already holds that page and MCID (<c>ParamName</c> <c>mcid</c>).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mcid"/> is below 0 or above 1,000,000.</exception>
    /// <exception cref="InvalidOperationException">This element's <see cref="Mcid"/> is 0 or more. Raised from <c>Save</c>,
    /// <c>SaveAsync</c> and <c>PrepareForSigning</c> as well, not from this call, for the conditions above that need the document.</exception>
    public PdfStructElem AddMarkedContent(PdfPage page, int mcid)
    {
        ArgumentNullException.ThrowIfNull(page);
        RefuseDetachedPage(page);
        if (mcid < 0 || mcid > PdfStructureTree.MaxParentTreeIndex)
            throw new ArgumentOutOfRangeException(
                nameof(mcid), mcid,
                $"An MCID must be between 0 and {PdfStructureTree.MaxParentTreeIndex}. An MCID is a zero-based index into its page's " +
                "array in the parent tree (ISO 32000-2, 14.7.5.4), so it is not negative, and this library limits that array to " +
                $"{PdfStructureTree.MaxParentTreeIndex + 1} entries. Pass the MCID that BeginMarkedContent returned.");
        RefuseWhenLeaf(nameof(AddMarkedContent));
        if (!(_mcidKids ??= []).Add((page, mcid)))
            throw new ArgumentException(
                $"This {StructType} structure element already holds MCID {mcid} on that page. An MCID identifies one " +
                "marked-content sequence of its content stream (ISO 32000-2, 14.7.5.2), so a second kid would put the same " +
                "content in the element twice. Add each sequence once.",
                nameof(mcid));
        ContentKids().Add(StructKid.OfMarkedContent(page, mcid));
        return this;
    }

    /// <summary>
    /// Adds an object reference to <paramref name="link"/>, the link annotation registered on <paramref name="page"/>, as a kid of
    /// this <c>Link</c> element, after the kids already added, and returns this element.
    /// </summary>
    /// <remarks>
    /// <b>An argument outside the rule is refused here.</b> A null <paramref name="page"/> or <paramref name="link"/> throws
    /// <see cref="ArgumentNullException"/>. A page built with the <see cref="PdfPage"/> constructor throws
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>page</c>). The same page and link already added to this element throws
    /// <see cref="ArgumentException"/> (<c>ParamName</c> <c>link</c>). An element whose <see cref="StructType"/> is not
    /// <c>Link</c>, or whose <see cref="Mcid"/> is 0 or more, throws <see cref="InvalidOperationException"/>. The type rule is
    /// this API's own: ISO 32000-2, Table 368 gives <c>Link</c> for this and says that <c>Annot</c> shall not be used. No kid
    /// is added by a call that throws.
    /// <para>The save writes an object reference dictionary, <c>/Type /OBJR</c>, <c>/Pg</c> the page and <c>/Obj</c> the
    /// annotation (14.7.4.3, Table 325), gives the annotation a <c>/StructParent</c> key and adds the key to the parent tree,
    /// where it maps back to this element (14.7.4.4). An annotation referenced this way is part of the logical structure, which
    /// PDF/UA-1 requires of a link (ISO 14289-1, 7.18.1 and 7.18.5).</para>
    /// <para><b>The save refuses what needs the document</b>, under the conditions and with the exception that
    /// <see cref="AddMarkedContent"/> gives, its three shared refusals included. This member's own are a
    /// <paramref name="page"/> that is not one of the saving document's pages, a <paramref name="link"/> that
    /// <see cref="PdfDocument.RegisterLinkAnnotation"/> did not register on that page or registered there more than once (two
    /// annotation objects would answer to one reference), the same link and page referenced by two elements, and, under
    /// <see cref="PdfConformance.PdfUA1"/>, a link whose <see cref="PdfLinkAnnotation.Contents"/> is null, empty or only white
    /// space (ISO 14289-1, 7.18.5). Registering a missing link fixes that refusal on the same document; for the others here the
    /// structure is built again, because no member removes a kid.</para>
    /// <para><b>Do not pass</b> several annotations, one for each line of a wrapped link, to one <c>Link</c> element. The calls
    /// and the save accept them, but for a span that wraps to the next line the element shall include a single object reference,
    /// and the annotation shall use <c>/QuadPoints</c> (ISO 32000-1, 14.8.4.4.2; ISO 32000-2, 14.8.4.7.3).
    /// <see cref="PdfLinkAnnotation"/> has no member that sets <c>/QuadPoints</c>, so a wrapped link cannot meet that
    /// requirement with it. NOTE 2 of each clause also deprecates a <c>Link</c> element that encloses "multiple link
    /// annotations" (ISO 32000-1), or "multiple link annotations on a single page" (ISO 32000-2).</para>
    /// </remarks>
    /// <param name="page">The page the link is registered on.</param>
    /// <param name="link">The link, the instance passed to <see cref="PdfDocument.RegisterLinkAnnotation"/>.</param>
    /// <returns>This element, so kids chain in reading order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="link"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> belongs to no document (<c>ParamName</c> <c>page</c>), or this
    /// element already holds that link on that page (<c>ParamName</c> <c>link</c>).</exception>
    /// <exception cref="InvalidOperationException">This element is not a <c>Link</c>, or its <see cref="Mcid"/> is 0 or more.
    /// Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> as well, not from this call, for the conditions above
    /// that need the document.</exception>
    public PdfStructElem AddLinkReference(PdfPage page, PdfLinkAnnotation link)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(link);
        RefuseDetachedPage(page);
        if (StructType != "Link")
            throw new InvalidOperationException(
                $"AddLinkReference needs a Link structure element, and this one is {Core.NameRules.Quote(StructType ?? "")}. " +
                "ISO 32000-2, Table 368 associates a link annotation with a Link element, and this library accepts no other " +
                "type. Call it on a new PdfStructElem(\"Link\").");
        RefuseWhenLeaf(nameof(AddLinkReference));
        if (!(_linkKids ??= []).Add((page, link)))
            throw new ArgumentException(
                $"This {StructType} structure element already holds a reference to that link on that page. An annotation has " +
                "one entry in the parent tree (ISO 32000-2, 14.7.5.4), so one reference to it is enough. Add each link once.",
                nameof(link));
        ContentKids().Add(StructKid.OfLink(page, link));
        return this;
    }

    /// <summary>
    /// Adds an object reference to the widget of the form field named <paramref name="fieldName"/> as a kid of this
    /// <c>Form</c> element, after the kids already added, and returns this element. Use it for a field of one widget: a
    /// text field, check box, choice field or push button.
    /// </summary>
    /// <remarks>
    /// <b>An argument outside the rule is refused here.</b> A null <paramref name="fieldName"/> throws
    /// <see cref="ArgumentNullException"/>, an empty one <see cref="ArgumentException"/> (<c>ParamName</c> <c>fieldName</c>). The
    /// same field already added to this element throws <see cref="ArgumentException"/> (<c>ParamName</c> <c>fieldName</c>). An
    /// element whose <see cref="StructType"/> is not <c>Form</c>, or whose <see cref="Mcid"/> is 0 or more, throws
    /// <see cref="InvalidOperationException"/>. The type rule is the API's own, resting on ISO 32000-2, Table 368: a widget
    /// annotation that belongs to the real content is tagged with a <c>Form</c> element. No kid is added by a call that throws.
    /// <para>The save writes an object reference dictionary, <c>/Type /OBJR</c>, <c>/Pg</c> the page of the widget and
    /// <c>/Obj</c> the widget (14.7.4.3), gives the widget a <c>/StructParent</c> key and adds the key to the parent tree. The
    /// document holds the field by name: <c>AddTextField</c>, <c>AddCheckBox</c>, <c>AddChoiceField</c> and
    /// <c>AddPushButton</c> may be called before or after this one.</para>
    /// <para><b>The save refuses what needs the document</b>, under the conditions and with the exception that
    /// <see cref="AddMarkedContent"/> gives, its three shared refusals included. This member's own are a name that no field of
    /// the document has, the name of a radio group (a group has one widget per button; use
    /// <see cref="AddFormFieldReference(string, string)"/>), a field whose widget is on a page that is not one of the document's
    /// pages, the same widget referenced by two elements, and, when the document claims any PDF/A level or PDF/UA-1, any other
    /// kid beside the reference. A file with such a claim is written as PDF 1.7, and ISO 32000-1, Table 340 gives a <c>Form</c>
    /// element that omits a <c>Role</c> attribute one child, the object reference to the widget; the Kernel writes no
    /// <c>Role</c> attribute. A document with no claim is written as PDF 2.0, whose Table 368 has no such rule, so a <c>Lbl</c>
    /// beside the reference is accepted there. Adding a missing field fixes that refusal on the same document; for the others
    /// here the structure is built again, because no member removes a kid.</para>
    /// <para><b>A <c>Form</c> element that holds marked content and no field reference is refused under a claim.</b>
    /// <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> throw <see cref="InvalidOperationException"/> for it, for the
    /// reason above: a <c>Form</c> element has one child, the object reference. <b>Do not pass</b> a <c>Form</c> element built only
    /// with <see cref="Mcid"/> or <see cref="AddChild"/> to a document that claims a PDF/A level or PDF/UA-1 either:
    /// <c>Save</c> writes it today, and a later major refuses it.</para>
    /// <para><b>Under PDF/UA-1 a form field has to be referenced and described.</b> <c>Save</c>, <c>SaveAsync</c> and
    /// <c>PrepareForSigning</c> throw <see cref="InvalidOperationException"/> for a widget on a page that no <c>Form</c> element
    /// references, or that has neither <see cref="VellumPdf.Forms.FormFieldOptions.Description"/> nor this element's
    /// <see cref="AltText"/> (ISO 14289-1, 7.18.1 and 7.18.4).</para>
    /// <para><b>A signature field has no handle yet.</b> The signature widget is written only by <c>PrepareForSigning</c> and
    /// <c>Sign</c>, under a name the library reserves, so no name can be passed for it; do not pass <c>Signature1</c>.</para>
    /// </remarks>
    /// <param name="fieldName">The name given to the field when it was added to the document.</param>
    /// <returns>This element, so kids chain in reading order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fieldName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fieldName"/> is empty, or this element already holds that field
    /// (<c>ParamName</c> <c>fieldName</c>).</exception>
    /// <exception cref="InvalidOperationException">This element is not a <c>Form</c>, or its <see cref="Mcid"/> is 0 or more.
    /// Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> as well, not from this call, for the conditions above
    /// that need the document.</exception>
    public PdfStructElem AddFormFieldReference(string fieldName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        return AddFormKid(fieldName, null, nameof(fieldName));
    }

    /// <summary>
    /// Adds an object reference to the widget of one radio button, the button of the group named <paramref name="fieldName"/>
    /// whose export value is <paramref name="exportValue"/>, as a kid of this <c>Form</c> element, after the kids already added, and
    /// returns this element.
    /// </summary>
    /// <remarks>
    /// Every rule, refusal and <b>Do not</b> of <see cref="AddFormFieldReference(string)"/> holds here, and a null or empty
    /// <paramref name="exportValue"/> is refused as that member refuses the name (<c>ParamName</c> <c>exportValue</c>). A radio
    /// group writes one widget per button, each on the page of its <c>RadioOption</c>, and each is referenced from a <c>Form</c> element
    /// of its own. <b>The save refuses</b>, with <see cref="InvalidOperationException"/> naming the field, an export value the group
    /// does not have and a field that is not a radio group.
    /// </remarks>
    /// <param name="fieldName">The name of the radio group.</param>
    /// <param name="exportValue">The export value of the button, as given in its <c>RadioOption</c>.</param>
    /// <returns>This element, so kids chain in reading order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fieldName"/> or <paramref name="exportValue"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fieldName"/> or <paramref name="exportValue"/> is empty, or this element
    /// already holds that button (<c>ParamName</c> <c>fieldName</c>).</exception>
    /// <exception cref="InvalidOperationException">This element is not a <c>Form</c>, or its <see cref="Mcid"/> is 0 or more.
    /// Raised from <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> as well, not from this call, for the conditions
    /// above that need the document.</exception>
    public PdfStructElem AddFormFieldReference(string fieldName, string exportValue)
    {
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        ArgumentException.ThrowIfNullOrEmpty(exportValue);
        return AddFormKid(fieldName, exportValue, nameof(fieldName));
    }

    private PdfStructElem AddFormKid(string fieldName, string? exportValue, string parameter)
    {
        if (StructType != "Form")
            throw new InvalidOperationException(
                $"AddFormFieldReference needs a Form structure element, and this one is {Core.NameRules.Quote(StructType ?? "")}. " +
                "ISO 32000-2, Table 368 associates a widget annotation with a Form element, and this library accepts no other " +
                "type. Call it on a new PdfStructElem(\"Form\").");
        RefuseWhenLeaf(nameof(AddFormFieldReference));
        if (!(_fieldKids ??= []).Add((fieldName, exportValue)))
            throw new ArgumentException(
                $"This {StructType} structure element already holds a reference to {DescribeWidget(fieldName, exportValue)}. " +
                "A widget annotation has one entry in the parent tree (ISO 32000-2, 14.7.5.4), so one reference to it is " +
                "enough. Add each widget once.",
                parameter);
        ContentKids().Add(StructKid.OfFormField(fieldName, exportValue));
        return this;
    }

    // A form field widget as a message names it.
    internal static string DescribeWidget(string fieldName, string? exportValue) => exportValue is null
        ? $"the form field '{Core.NameRules.Quote(fieldName)}'"
        : $"the radio button with export value '{Core.NameRules.Quote(exportValue)}' of the form field '{Core.NameRules.Quote(fieldName)}'";
}

/// <summary>
/// Accumulates structure elements during the layout/draw phase and, at save time,
/// writes the /StructTreeRoot indirect object graph and a /ParentTree number tree.
///
/// <para>
/// <strong>ParentTree status:</strong> a number tree mapping each page's
/// /StructParents integer to an array of its struct element refs is built and
/// written. Each page that contains tagged content receives a /StructParents
/// integer key. The ParentTree is attached to /StructTreeRoot as /ParentTree.
/// </para>
/// </summary>
internal sealed class PdfStructureTree
{
    // Upper bound on a per-page MCID, used to cap the ParentTree array allocation against a
    // pathological hand-built value. Far above any real page's marked-content count.
    internal const int MaxParentTreeIndex = 1_000_000;

    // The top-level /Document struct elem that holds all other elems as children.
    private readonly PdfStructElem _documentRoot = new("Document");

    // ISO 32000-1 Table 333 standard structure types.
    private static readonly HashSet<string> StandardStructureTypes =
    [
        "Document", "Part", "Art", "Sect", "Div", "BlockQuote", "Caption",
        "TOC", "TOCI", "Index", "NonStruct", "Private",
        "P", "H", "H1", "H2", "H3", "H4", "H5", "H6",
        "L", "LI", "Lbl", "LBody",
        "Table", "TR", "TH", "TD", "THead", "TBody", "TFoot",
        "Span", "Quote", "Note", "Reference", "BibEntry", "Code",
        "Link", "Annot", "Ruby", "RB", "RT", "RP", "Warichu", "WT", "WP",
        "Figure", "Formula", "Form",
    ];

    public void AddStructElem(PdfStructElem elem) => _documentRoot.AddChild(elem);

    /// <summary>
    /// The longest <see cref="PdfStructElem.TableHeaderScope"/>, trimmed as the save trims it, of an element
    /// reachable from the document root; null when none is set. It visits each element once and refuses
    /// nothing, a cycle or a null child included.
    /// </summary>
    internal string? LongestTableHeaderScope()
    {
        string? longest = null;
        var seen = new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<PdfStructElem>();
        stack.Push(_documentRoot);
        while (stack.Count > 0)
        {
            var elem = stack.Pop();
            if (elem is null || !seen.Add(elem))
                continue;
            var scope = elem.TableHeaderScope?.Trim();
            if (scope is not null && (longest is null || scope.Length > longest.Length))
                longest = scope;
            foreach (var child in elem.Children)
                stack.Push(child);
        }

        return longest;
    }

    /// <summary>Set by the save that claims PDF/A, ahead of <c>Build</c>.</summary>
    internal bool LimitsApply { get; set; }

    /// <summary>
    /// The first element, in document order, with a <see cref="PdfStructElem.BoundingBox"/> beyond the largest real,
    /// and the first whose <see cref="PdfStructElem.AltText"/> or <see cref="PdfStructElem.Language"/> is written as
    /// a string over 32,767 bytes. The box is refused first, so the walk ends at it.
    /// </summary>
    internal ((PdfStructElem Element, string Name, double Value)? Box,
        (PdfStructElem Element, string Name, long Bytes, string Form)? Text) FirstOverLimits()
    {
        (PdfStructElem, string, long, string)? text = null;
        foreach (var elem in InDocumentOrder())
        {
            if (elem.BoundingBox is { } box)
            {
                foreach (var (name, value) in new[] { ("LlX", box.LlX), ("LlY", box.LlY), ("UrX", box.UrX), ("UrY", box.UrY) })
                {
                    if (PdfALimits.RealExceeds(value))
                        return ((elem, name, value), text);
                }
            }

            text ??= LongString(elem);
        }

        return (null, text);
    }

    private static (PdfStructElem, string, long, string)? LongString(PdfStructElem elem)
    {
        if (elem.AltText is { } alt && PdfLiteralString.BytesWithin(alt) is var altBytes && altBytes > PdfALimits.MaxStringBytes)
            return (elem, "AltText", altBytes, PdfLiteralString.FormOf(alt, altBytes));

        var language = elem.Language?.Trim();
        return !string.IsNullOrEmpty(language) && PdfLiteralString.UnicodeBytes(language) > PdfALimits.MaxStringBytes
            ? (elem, "Language", PdfLiteralString.UnicodeBytes(language), PdfLiteralString.InUtf16)
            : null;
    }

    // Every element once, a parent before its children and the children in their order.
    private IEnumerable<PdfStructElem> InDocumentOrder()
    {
        var seen = new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<PdfStructElem>();
        stack.Push(_documentRoot);
        while (stack.Count > 0)
        {
            var elem = stack.Pop();
            if (elem is null || !seen.Add(elem))
                continue;
            yield return elem;

            // Pushed last to first, so that the first child is read first.
            foreach (var child in elem.Children.Reverse())
                stack.Push(child);
        }
    }

    // IsEmpty was removed with #120: its only two callers were the Save-time gates that decided
    // whether to emit a structure tree at all, and both now emit one whenever the document is
    // Tagged. Detecting content that no structure element describes is the conformance engine's job
    // (A2aContentItemTaggingRule), not the writer's — the tree being empty was never the right
    // signal for it, since an empty tree is legal on a page with no content.

    /// <summary>
    /// Writes all structure objects into <paramref name="registry"/> and returns
    /// the /StructTreeRoot indirect reference.
    /// Also fills <paramref name="pageStructParents"/> so each page can record
    /// its /StructParents integer in its page dictionary.
    /// </summary>
    internal PdfIndirectReference Build(
        PdfObjectRegistry registry,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap,
        out Dictionary<PdfPage, int> pageStructParents)
        => Build(registry, pageRefMap, null, out pageStructParents);

    /// <summary>
    /// As the overload without a plan. <paramref name="annotations"/> gives the references of the link annotations and the pages
    /// of the widgets that object-reference kids name, and receives the keys the tree gives them; it is null for a tree that
    /// references no annotation. The tree reserves no object for a kid: a marked-content reference and an object reference are
    /// direct dictionaries inside <c>/K</c>, so a document that uses no content kid keeps every object number.
    /// </summary>
    internal PdfIndirectReference Build(
        PdfObjectRegistry registry,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap,
        StructureAnnotationPlan? annotations,
        out Dictionary<PdfPage, int> pageStructParents)
    {
        pageStructParents = [];
        _walkSteps = 0;

        // Collect distinct pages in insertion order and assign StructParents integers.
        var pageOrder = new List<PdfPage>();
        CollectPages(_documentRoot, pageRefMap, pageOrder, pageStructParents);

        // Reserve refs for all struct elems (breadth-first to get stable numbering).
        var allElems = new List<PdfStructElem>();
        CollectElems(_documentRoot, allElems);

        // +1 for the document root itself
        var elemRefs = new Dictionary<PdfStructElem, PdfIndirectReference>(allElems.Count + 1);
        var docRootRef = registry.Reserve();
        elemRefs[_documentRoot] = docRootRef;
        foreach (var e in allElems)
            elemRefs[e] = registry.Reserve();

        // Build a parent map so each elem's true immediate parent is known at any depth.
        var parentMap = new Dictionary<PdfStructElem, PdfStructElem>(allElems.Count);
        BuildParentMap(_documentRoot, parentMap);

        // The first-leaf page of every element, computed once here (CollectPages has already
        // refused a cycle) and dropped with this call.
        var firstLeafPages = FirstLeafPages(_documentRoot, out var firstLeafSteps);
        _walkSteps += firstLeafSteps;

        // Reserve StructTreeRoot ref
        var structTreeRootRef = registry.Reserve();

        // Build ParentTree: structParentsKey → array of struct elem refs indexed by MCID.
        // For each page, gather leaf struct elems (Mcid >= 0) and place each at its MCID index.
        // The array is sized by (max MCID + 1) so non-contiguous or sparse MCID assignments
        // (e.g. when the MCID counter is shared with non-leaf container elements) produce a
        // valid sparse array rather than an out-of-range error. Gaps are left as null objects,
        // which is valid per ISO 32000-2 §14.7.4: the ParentTree maps each MCID to its struct
        // elem, and holes simply mean "no struct elem claims that MCID on this page".
        // The bijection that veraPDF validates (StructParent integer ↔ ParentTree entry ↔
        // struct elem /K MCID) is preserved because each elem is still placed at exactly
        // index == its own MCID.
        // Only negative MCIDs are rejected (they are unconditionally invalid).
        var parentTreeArrayRefs = new PdfIndirectReference[pageOrder.Count];
        var leavesByPage = CollectLeavesByPage(_documentRoot, pageOrder.Count, pageStructParents);
        for (var pi = 0; pi < pageOrder.Count; pi++)
        {
            var elemsOnPage = leavesByPage[pi];

            // Compute (max MCID + 1) as the array size; 0 when there are no leaf elems.
            var maxMcid = -1;
            foreach (var (elem, mcid) in elemsOnPage)
            {
                if (mcid < 0)
                    throw new InvalidOperationException(
                        $"Structure element on page {pi} has negative MCID {mcid}. " +
                        "MCIDs must be non-negative integers.");
                if (mcid > maxMcid)
                    maxMcid = mcid;
            }

            // The per-page ParentTree is an array indexed by MCID, sized by (max MCID + 1).
            // Guard a pathological MCID from a hand-built struct tree (PdfStructElem.Mcid is a
            // public setter): without a bound, a huge value would allocate gigabytes and
            // int.MaxValue would overflow (max MCID + 1) to a negative length. Real marked-content
            // sequences are bounded by the content stream, so this ceiling is far above any
            // legitimate page; it is a robustness guard, not a conformance limit.
            if (maxMcid > MaxParentTreeIndex)
                throw new InvalidOperationException(
                    $"Structure element on page {pi} has MCID {maxMcid}, which exceeds the maximum " +
                    $"supported value ({MaxParentTreeIndex}). This indicates a malformed structure tree.");

            var n = maxMcid + 1; // 0 when elemsOnPage is empty
            var indexed = new PdfObject?[n];

            foreach (var (elem, mcid) in elemsOnPage)
            {
                if (indexed[mcid] is not null)
                    throw new InvalidOperationException(
                        $"Structure element on page {pi} has duplicate MCID {mcid}. " +
                        "Two structure elements claim the same MCID on the same page.");

                indexed[mcid] = elemRefs[elem];
            }

            // Build the array; null slots become PDF null objects (valid sparse holes).
            var refList = new List<PdfObject>(n);
            for (var i = 0; i < n; i++)
                refList.Add(indexed[i] ?? PdfNull.Instance);

            var arr = new PdfArray(refList);
            parentTreeArrayRefs[pi] = registry.Reserve();
            registry.SetValue(parentTreeArrayRefs[pi], arr);
        }

        // Write /Document root struct elem
        {
            var childRefs = _documentRoot.Children
                .Where(c => elemRefs.ContainsKey(c))
                .Select(c => (PdfObject)elemRefs[c])
                .ToList();

            var d = new PdfDictionary()
                .Set(PdfName.Type, new PdfName("StructElem"))
                .Set(new PdfName("S"), new PdfName("Document"))
                .Set(new PdfName("P"), structTreeRootRef)
                .Set(new PdfName("K"), new PdfArray(childRefs));
            registry.SetValue(docRootRef, d);
        }

        // The keys the annotations get, after every page key, in the order this walk meets their object
        // references (ISO 32000-1, 14.7.4.4: the key of each is the one its StructParent holds).
        var annotationEntries = new List<(int Key, PdfIndirectReference Element)>();

        // Write leaf/child struct elems
        foreach (var elem in allElems)
        {
            var ref_ = elemRefs[elem];

            // Resolve the immediate parent using the parent map built above.
            PdfObject parentRef;
            if (parentMap.TryGetValue(elem, out var immediateParent) && elemRefs.TryGetValue(immediateParent, out var parentElemRef))
                parentRef = parentElemRef;
            else
                parentRef = structTreeRootRef;

            var d = new PdfDictionary()
                .Set(PdfName.Type, new PdfName("StructElem"))
                .Set(new PdfName("S"), new PdfName(elem.StructType))
                .Set(new PdfName("P"), parentRef);

            // /Pg: the page this element's content is on. It is the element's own Page when set, else the page of
            // its first marked-content kid (ISO 32000-1, 14.7.4.2: an MCR on another page names its own), else,
            // for grouping elements (Mcid == -1), the page of the first leaf descendant so the /Pg is still present.
            var pg = elem.Page ?? FirstMarkedContentPage(elem)
                ?? (firstLeafPages.TryGetValue(elem, out var firstLeaf) ? firstLeaf : null);
            PdfPage? writtenPg = null;
            if (pg is not null && pageRefMap.TryGetValue(pg, out var pgRef))
            {
                d.Set(new PdfName("Pg"), pgRef);
                writtenPg = pg;
            }

            // /K: either the MCID integer (leaf) or an array of kids (grouping element): child element
            // references, marked content and object references in the order they were added. An element with
            // kids always gets an array, a single kid included; a bare integer stays the Mcid path's form.
            if (elem.Mcid >= 0)
            {
                d.Set(new PdfName("K"), new PdfInteger(elem.Mcid));
            }
            else if (elem.KidCount > 0)
            {
                var kidValues = new List<PdfObject>(elem.KidCount);
                for (var ki = 0; ki < elem.KidCount; ki++)
                {
                    var kid = elem.KidAt(ki);
                    switch (kid.Kind)
                    {
                        case StructKidKind.Element:
                            if (kid.Element is not null && elemRefs.TryGetValue(kid.Element, out var childRef))
                                kidValues.Add(childRef);
                            break;
                        case StructKidKind.MarkedContent:
                            // An integer is the common form, for the page the element's /Pg names; any other page needs
                            // its own marked-content reference (14.7.4.2, Table 324).
                            if (ReferenceEquals(kid.Page, writtenPg))
                                kidValues.Add(new PdfInteger(kid.Mcid));
                            else
                                kidValues.Add(new PdfDictionary()
                                    .Set(PdfName.Type, new PdfName("MCR"))
                                    .Set(new PdfName("Pg"), RequirePageRef(pageRefMap, kid.Page!, elem))
                                    .Set(new PdfName("MCID"), kid.Mcid));
                            break;
                        case StructKidKind.Link:
                            {
                                if (annotations is null || !annotations.Links.TryGetValue((kid.Page!, kid.Link!), out var linkEntry))
                                    throw new InvalidOperationException(
                                        $"The {elem.StructType} structure element references a link annotation that is not registered on its page.");
                                var key = pageOrder.Count + annotationEntries.Count;
                                annotations.AddLinkKey(kid.Page!, kid.Link!, key);
                                annotationEntries.Add((key, elemRefs[elem]));
                                kidValues.Add(ObjectReference(RequirePageRef(pageRefMap, kid.Page!, elem), linkEntry.Ref));
                                break;
                            }

                        case StructKidKind.FormField:
                            {
                                if (annotations is null || !annotations.WidgetPages.TryGetValue((kid.FieldName!, kid.ExportValue), out var widgetPage))
                                    throw new InvalidOperationException(
                                        $"The {elem.StructType} structure element references the form field '{kid.FieldName}', which names no widget.");
                                var key = pageOrder.Count + annotationEntries.Count;
                                annotationEntries.Add((key, elemRefs[elem]));
                                // The widget does not exist yet: its /Obj is filled in once AcroFormBuilder has written it.
                                var objr = ObjectReference(RequirePageRef(pageRefMap, widgetPage, elem), PdfNull.Instance);
                                annotations.AddFieldKey(kid.FieldName!, kid.ExportValue, key, objr);
                                kidValues.Add(objr);
                                break;
                            }
                    }
                }

                if (kidValues.Count > 0)
                    d.Set(new PdfName("K"), new PdfArray(kidValues));
            }

            // /Alt — alternate text for Figure (and other elements that carry it).
            // Written as a UTF-16BE string with BOM per PDF §7.9.2.
            if (elem.AltText is not null)
                d.Set(new PdfName("Alt"), PdfLiteralString.FromUnicodeWithin(elem.AltText, LimitsApply));

            // /Lang — per-element language override (BCP 47).
            var elemLang = elem.Language?.Trim();
            if (!string.IsNullOrEmpty(elemLang))
                d.Set(new PdfName("Lang"), PdfLiteralString.FromUnicode(elemLang));

            if (BuildAttributes(elem) is { } attributes)
                d.Set(new PdfName("A"), attributes);

            // /StructParents is NOT set on individual struct elems; it belongs on the page.
            registry.SetValue(ref_, d);
        }

        // Build ParentTree number tree (flat; one entry per page with tagged content).
        // Number tree format: /Nums [key0 val0 key1 val1 …]
        // Annotation entries follow the page entries, so the keys stay in ascending order (ISO 32000-1, 7.9.7).
        var numsItems = new List<PdfObject>((pageOrder.Count + annotationEntries.Count) * 2);
        for (var pi = 0; pi < pageOrder.Count; pi++)
        {
            numsItems.Add(new PdfInteger(pi));
            numsItems.Add(parentTreeArrayRefs[pi]);
        }
        foreach (var (key, element) in annotationEntries)
        {
            numsItems.Add(new PdfInteger(key));
            numsItems.Add(element);
        }
        var parentTreeDict = new PdfDictionary()
            .Set(new PdfName("Nums"), new PdfArray(numsItems));
        var parentTreeRef = registry.Reserve();
        registry.SetValue(parentTreeRef, parentTreeDict);

        // Validate that all used structure types are standard ISO 32000-1 types.
        // Standard types must NOT appear in /RoleMap — mapping a standard type to itself
        // is a circular mapping and fails ISO 14289-1 (PDF/UA-1) clause 7.1.
        // VellumPdf emits only standard types, so no /RoleMap is written at all.
        var usedTypes = new HashSet<string>();
        CollectStructTypes(_documentRoot, usedTypes);

        foreach (var type in usedTypes)
        {
            if (!StandardStructureTypes.Contains(type))
                throw new InvalidOperationException(
                    $"Structure type '{type}' is not a standard type and has no role mapping.");
        }

        // Write /StructTreeRoot. /RoleMap is intentionally omitted: all used types are
        // standard PDF structure types, and a standard type mapped to itself constitutes
        // a circular mapping that violates ISO 14289-1 clause 7.1.
        var structTreeRoot = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("StructTreeRoot"))
            .Set(new PdfName("K"), docRootRef)
            .Set(new PdfName("ParentTree"), parentTreeRef)
            .Set(new PdfName("ParentTreeNextKey"), new PdfInteger(pageOrder.Count + annotationEntries.Count));
        registry.SetValue(structTreeRootRef, structTreeRoot);

        return structTreeRootRef;
    }

    // ── The save-time refusals ───────────────────────────────────────────────────────────

    /// <summary>
    /// Refuses, before anything is written, what the content kids need the document to judge: a page that is not one of its
    /// pages, a link that is not registered once on its page, a field that names no widget, one annotation or one page and
    /// MCID claimed by two elements, an element with such kids that is reached by more than one path or is its own ancestor, an Mcid set on an
    /// element that was given kids, and the two rules of a claim (a Form element's one child, ISO 32000-1 Table 340; a UA-1
    /// link's Contents, ISO 14289-1, 7.18.5). It also refuses a leaf with an Mcid of 0 or more that has no page, or a page that is not one of them.
    /// Every refusal is an <see cref="InvalidOperationException"/>. It names a
    /// structure element type, except for a cycle that no element with content kids is on; not every message names a kid.
    /// </summary>
    /// <remarks>
    /// It walks each reachable element once, in the order <see cref="Build(PdfObjectRegistry, Dictionary{PdfPage, PdfIndirectReference}, out Dictionary{PdfPage, int})"/>
    /// does, and keeps the elements it has seen, so a null child ends the walk's work on that branch, and <c>Build</c> raises it.
    /// Elements without content kids that it meets twice are walked once more, all with one visited set, for a content kid
    /// below them. A cycle is raised here when content kids are on it or an element met twice has one below it, and by
    /// <c>Build</c> otherwise. In a tree without content kids, such a leaf is all that is refused here.
    /// </remarks>
    internal IReadOnlyDictionary<(string Name, string? Export), PdfStructElem> RefuseUnresolvable(StructureChecks checks)
    {
        LastCheckWalkSteps = 0;
        var seen = new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<PdfStructElem>();
        stack.Push(_documentRoot);

        // Who claims a page and an MCID, and whether that claim came through the content-kid members.
        var claims = new Dictionary<(PdfPage Page, int Mcid), (PdfStructElem Element, bool Added)>();
        var links = new HashSet<(PdfPage Page, PdfLinkAnnotation Link)>();
        var fields = new Dictionary<(string Name, string? Export), PdfStructElem>();
        // Elements without a content kid that the walk met again; what hangs below them is looked at once, after the walk.
        var shared = new List<PdfStructElem>();

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            LastCheckWalkSteps++;
            if (node is null)
                continue;
            if (!seen.Add(node))
            {
                // An element under two parents is walked once per path by Build, which would reserve its kids twice, so a
                // second link or widget reference, or a second claim of one MCID, would be found only by Build or later, when the document is spent.
                if (node.HasContentKids)
                {
                    RefuseCycleThroughContentKids();
                    throw new InvalidOperationException(
                        $"The {node.StructType} structure element holds marked content, link or form field references and is the child of more than one parent " +
                        "or was added to one parent twice. " +
                        "Its kids would be written twice, and each annotation and each MCID has one parent in the parent tree. Give each parent its own element." +
                        UnfixableTail);
                }

                shared.Add(node);
                continue;
            }

            if (!node.HasContentKids)
            {
                // A legacy leaf claims its MCID too, so that a content kid colliding with it is found here. Two legacy
                // leaves that collide are left to Build, which refuses them with its own message.
                if (node.Mcid >= 0)
                {
                    if (node.Page is not { } leafPage)
                        throw new InvalidOperationException(PagelessLeaf(node) + FixableTail);
                    if (!checks.IsOwnPage(leafPage))
                        throw new InvalidOperationException(ForeignLeaf(node, leafPage) + FixableTail);
                    ClaimMcid(claims, leafPage, node.Mcid, node, added: false);
                }
            }
            else
            {
                if (node.Mcid >= 0)
                    throw new InvalidOperationException(
                        $"The {node.StructType} structure element holds marked content, link or form field references but its Mcid is {node.Mcid}. " +
                        "An element with an Mcid of 0 or more writes only that integer and drops every other kid. Set Mcid back to -1." +
                        FixableTail);

                WidgetName? formField = null;
                for (var ki = 0; ki < node.KidCount; ki++)
                {
                    var kid = node.KidAt(ki);
                    switch (kid.Kind)
                    {
                        case StructKidKind.MarkedContent:
                            RefuseForeignPage(checks, node, kid.Page!, $"marked content (MCID {kid.Mcid})");
                            ClaimMcid(claims, kid.Page!, kid.Mcid, node, added: true);
                            break;
                        case StructKidKind.Link:
                            {
                                var number = RefuseForeignPage(checks, node, kid.Page!, "a reference to a link annotation");
                                var link = kid.Link!;
                                var registrations = checks.Registrations(kid.Page!, link);
                                string Where() => $"on page {number}, rectangle {Rectangle(link.Rect)}";
                                if (registrations == 0)
                                    throw new InvalidOperationException(
                                        $"The {node.StructType} structure element references a link {Where()}, which is not registered on that page. " +
                                        "Call RegisterLinkAnnotation for it with the same page." + FixableTail);
                                if (registrations > 1)
                                    throw new InvalidOperationException(
                                        $"The {node.StructType} structure element references a link {Where()}, which is registered more than once on that page, " +
                                        "so two annotations would answer to one reference. A registration cannot be undone." + UnfixableTail);
                                if (!links.Add((kid.Page!, link)))
                                    throw new InvalidOperationException(
                                        $"The link {Where()} is referenced from more than one place in the structure tree (the {node.StructType} structure element is the second), " +
                                        "but an annotation has one /StructParent and its parent-tree entry names one element." + UnfixableTail);
                                if (checks.Claim == PdfConformance.PdfUA1 && string.IsNullOrWhiteSpace(link.Contents))
                                    throw new InvalidOperationException(
                                        $"The {node.StructType} structure element references a link {Where()} that has no Contents. " +
                                        "ISO 14289-1, 7.18.5 requires a link to have an alternate description in its Contents entry under PDF/UA-1. " +
                                        "Contents is set when the link is created: create the PdfLinkAnnotation with Contents before registering and referencing it." + UnfixableTail);
                                break;
                            }

                        case StructKidKind.FormField:
                            {
                                var describe = new WidgetName(kid.FieldName!, kid.ExportValue);
                                var problem = checks.FieldProblem(kid.FieldName!, kid.ExportValue);
                                if (problem is not null)
                                    throw new InvalidOperationException(
                                        $"The {node.StructType} structure element references {describe}, which {problem}" +
                                        FieldAdvice(problem) +
                                        (problem == FieldNotFound ? " Call AddTextField or the method for its kind." + FixableTail : UnfixableTail));
                                if (!fields.TryAdd((kid.FieldName!, kid.ExportValue), node))
                                    throw new InvalidOperationException(
                                        $"The widget of {describe} is referenced from more than one place in the structure tree (the {node.StructType} structure element is the second), " +
                                        "but a widget has one /StructParent and its parent-tree entry names one element." + UnfixableTail);
                                formField ??= describe;
                                break;
                            }
                    }
                }

                // ISO 32000-1, Table 340: a Form element without a Role attribute has one child, the object reference to the widget.
                // The Kernel writes no Role, and a claim makes the file PDF 1.7. Without a claim the file is PDF 2.0, whose Table 368 has no such rule.
                if (formField is not null && checks.Claim != PdfConformance.None && node.KidCount > 1)
                    throw new InvalidOperationException(
                        $"The {node.StructType} structure element references {formField} and holds {node.KidCount - 1} other kid(s). " +
                        $"A document that claims {checks.Claim} is written as PDF 1.7, and ISO 32000-1, Table 340 gives a Form element without a Role attribute " +
                        "one child, the object reference to the widget. Give each kid its own element." + UnfixableTail);

                // The same row, from the other side: a Form that holds marked content and no widget reference has a child that is not
                // an object reference. A Form built with the shipped Mcid or AddChild alone has no
                // content kid, so it is not looked at here.
                if (formField is null && node.StructType == "Form" && checks.Claim != PdfConformance.None)
                    throw new InvalidOperationException(
                        $"The Form structure element holds marked content and no widget reference. " +
                        $"A document that claims {checks.Claim} is written as PDF 1.7, and ISO 32000-1, Table 340 gives a Form element without a Role attribute " +
                        "one child, the object reference to the widget. Reference a field with AddFormFieldReference, or use another structure type for the content." +
                        UnfixableTail);
            }

            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                if (node.Children[i] is { } child)
                    stack.Push(child);
            }
        }

        // A tree without content kids is left to Build from here on.
        if (!seen.Any(e => e.HasContentKids))
            return fields;

        // A cycle whose repeated element has no content kid is not met by the check above.
        var hasCycle = RefuseCycleThroughContentKids();

        // Build writes what hangs below a shared element once per path, so a content kid there is refused here. A cycle
        // keeps the message Build gives it.
        if (FindContentKidBelow(shared) is { } found)
        {
            if (hasCycle)
                throw new InvalidOperationException(CycleMessage);
            throw new InvalidOperationException(
                $"The {found.Shared.StructType} structure element is in the structure tree more than once, and the " +
                $"{found.Holder.StructType} structure element below it holds marked content, link or form field references. " +
                "Its kids would be written twice, and each annotation and each MCID has one parent in the parent tree. " +
                "Use a separate element in each place." + UnfixableTail);
        }

        return fields;
    }

    // The first element with content kids below one of the shared elements. The visited set is one for all of them, so
    // every child link is followed once, however many elements are shared and however they nest.
    private (PdfStructElem Shared, PdfStructElem Holder)? FindContentKidBelow(List<PdfStructElem> shared)
    {
        var visited = new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<PdfStructElem>();
        foreach (var root in shared)
        {
            if (!visited.Add(root))
                continue;
            stack.Push(root);
            while (stack.Count > 0)
            {
                foreach (var child in stack.Pop().Children)
                {
                    LastCheckWalkSteps++;
                    if (child is null || !visited.Add(child))
                        continue;
                    if (child.HasContentKids)
                        return (root, child);
                    stack.Push(child);
                }
            }
        }

        return null;
    }

    internal long LastCheckWalkSteps { get; private set; }

    internal const string FieldNotFound = "names no field of this document.";

    // A widget a kid names. The message text is built only when a refusal formats it.
    private readonly record struct WidgetName(string Field, string? Export)
    {
        public override string ToString() => PdfStructElem.DescribeWidget(Field, Export);
    }

    // Why PdfDocument.DescribeFieldReferenceProblem's answer is refused, and what to pass instead. The
    // cases are its texts; an answer without a case here gets no sentence.
    private static string FieldAdvice(string problem) => problem switch
    {
        FieldNotFound =>
            " An object reference points at an object in the file (ISO 32000-2, Table 358), and this document has no " +
            "widget under that name.",
        "is a radio group, which has one widget per button. Pass the export value of the button too." =>
            " An object reference points at one object (ISO 32000-2, Table 358). In a new document, use " +
            "AddFormFieldReference(fieldName, exportValue) on one Form element for each button.",
        "has no radio button with that export value." =>
            " An object reference points at an object in the file (ISO 32000-2, Table 358), and the group writes no " +
            "widget for that value. In a new document, pass the ExportValue of one of the group's RadioOption entries.",
        "is not a radio group, so it has no export value to choose a button by." =>
            " Only a radio group has a widget for each export value. In a new document, use " +
            "AddFormFieldReference(fieldName) without one.",
        "is on a page that is not one of this document's pages." =>
            " The object reference names the widget's page by an indirect reference (ISO 32000-2, Table 358), and that " +
            "page is not in this file. A field cannot be moved: in a new document, add it to a page that its AddPage " +
            "returned.",
        _ => string.Empty,
    };

    // What a refusal tells the caller about the document. Nothing is written by a refusal, and the document is not marked written.
    // Five refusals have a fix the caller can make on the same document (a link not registered, a field not added, an Mcid set
    // after kids, a leaf with no page, a leaf on a page the document does not hold); the rest cannot be fixed, because no public member removes a kid from an element or an element from the
    // document, and the init-only Contents cannot be set on a link that exists.
    private const string FixableTail = " Nothing was written, and the document is unchanged: fix it and save again; a Layout Document has to be built again.";

    private const string UnfixableTail =
        " Nothing was written, and the document is unchanged. No member removes a kid from an element or an element from the document, so build a new document.";

    // An element has no name but its type; its AltText, where set, tells two of them apart.
    private static string Leaf(PdfStructElem node)
    {
        var alt = string.IsNullOrEmpty(node.AltText) ? "" : $" (AltText '{NameRules.Quote(node.AltText)}')";
        return $"The {node.StructType} structure element with Mcid {node.Mcid}{alt}";
    }

    private static string PagelessLeaf(PdfStructElem node) =>
        $"{Leaf(node)} has no Page. An Mcid numbers marked content on a page, and the file names that page in the element's " +
        "/Pg entry (ISO 32000-2, 14.7.2, Table 355; ISO 32000-1, 14.7.4.2 and Table 323). The Page of a parent element is not " +
        "taken over, so the MCID would name nothing and the file would not comply. Set its Page to the page the content is " +
        "drawn on, or set its Mcid to -1 if it has no marked content.";

    private static string ForeignLeaf(PdfStructElem node, PdfPage page)
    {
        var owner = page.Owner is null ? "no document" : "another document";
        return $"{Leaf(node)} has a Page that belongs to {owner}. " +
            "An Mcid numbers marked content on a page, and the file names that page in the element's /Pg entry " +
            "(ISO 32000-2, 14.7.5.2; ISO 32000-1, 14.7.4.2). The page is not in this document's file, so the element could not " +
            "name it and the file would not comply. Set its Page to a page that this document's AddPage returned, or set its Mcid " +
            "to -1 if it has no marked content.";
    }

    // Refuses a cycle that runs through an element with content kids, before anything is written, and returns whether the walk
    // met any cycle. A cycle with no content kid on it or below it is left to Build, which refuses it once the document is spent.
    private bool RefuseCycleThroughContentKids()
    {
        var hasCycle = false;
        var done = new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance);
        var path = new List<PdfStructElem>();
        var next = new List<int>();
        // Where each element on the path sits, and for each position the last position at or before it whose element holds
        // content kids (-1 for none), so a back edge is judged by one lookup however long the cycle is.
        var onPath = new Dictionary<PdfStructElem, int>(ReferenceEqualityComparer.Instance);
        var lastWithKids = new List<int>();

        void Enter(PdfStructElem element)
        {
            var position = path.Count;
            onPath.Add(element, position);
            lastWithKids.Add(element.HasContentKids ? position : position == 0 ? -1 : lastWithKids[position - 1]);
            path.Add(element);
            next.Add(0);
        }

        Enter(_documentRoot);
        while (path.Count > 0)
        {
            var top = path.Count - 1;
            var node = path[top];
            if (next[top] >= node.Children.Count)
            {
                onPath.Remove(node);
                done.Add(node);
                path.RemoveAt(top);
                next.RemoveAt(top);
                lastWithKids.RemoveAt(top);
                continue;
            }

            var child = node.Children[next[top]++];
            LastCheckWalkSteps++;
            if (child is null || done.Contains(child))
                continue;
            if (onPath.TryGetValue(child, out var from))
            {
                hasCycle = true;
                if (lastWithKids[top] < from)
                    continue;

                // The message names the first element on the cycle that holds content kids. This scan runs once, to throw.
                var named = path.Skip(from).First(e => e.HasContentKids);
                throw new InvalidOperationException(
                    $"The {named.StructType} structure element holds marked content, link or form field references and is its own ancestor, " +
                    "so the structure tree cannot be walked. Nothing was written, and the document is unchanged. No member removes a kid " +
                    "from an element or an element from the document, so build a new document.");
            }

            Enter(child);
        }

        return hasCycle;
    }

    private static void ClaimMcid(
        Dictionary<(PdfPage Page, int Mcid), (PdfStructElem Element, bool Added)> claims,
        PdfPage page,
        int mcid,
        PdfStructElem element,
        bool added)
    {
        if (!claims.TryAdd((page, mcid), (element, added)))
        {
            var first = claims[(page, mcid)];
            if (added || first.Added)
                throw new InvalidOperationException(
                    $"The {element.StructType} structure element claims MCID {mcid} on a page that the {first.Element.StructType} structure element claims it on too. " +
                    "A marked-content sequence has one parent element, and the parent tree names one. Give the second sequence an MCID of its own." +
                    UnfixableTail);
        }
    }

    // Returns the 1-based number of the page.
    private static int RefuseForeignPage(StructureChecks checks, PdfStructElem node, PdfPage page, string what)
    {
        if (!checks.IsOwnPage(page))
            throw new InvalidOperationException(
                $"The {node.StructType} structure element holds {what} on a page that is not one of this document's pages. " +
                "Pass a page that this document's AddPage returned." + UnfixableTail);
        return checks.PageNumber(page);
    }

    private static string Rectangle(PdfRectangle r) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture, $"[{r.LlX:0.####} {r.LlY:0.####} {r.UrX:0.####} {r.UrY:0.####}]");

    // ── Helpers ──────────────────────────────────────────────────────────────

    // The /A entry of an element: the Table owner's dictionary (ISO 32000-1 14.8.5.7 Table 349), the
    // List owner's (14.8.5.5 Table 347) and the Layout owner's (14.8.5.4.3 Table 344), or null when
    // the element has none. One dictionary is written directly and more as an array, in that order
    // (14.7.5.1: /A holds an attribute object or an array of them). No revision numbers are written,
    // so each is 0 (14.7.5.3).
    //
    // Table: ISO 14289-1:2014 clause 7.5 requires a table header to be tagged according to Table 337
    // and Table 349, which is where /Scope, /RowSpan and /ColSpan come from. The two spans are
    // written only when greater than 1, since Table 349 defaults an absent value to 1 and a
    // validator checks each row's column count against exactly that default.
    private static PdfObject? BuildAttributes(PdfStructElem elem)
    {
        PdfDictionary? table = null;
        var scope = elem.TableHeaderScope?.Trim();
        var rowSpan = elem.TableRowSpan;
        var colSpan = elem.TableColSpan;
        if (!string.IsNullOrEmpty(scope) || rowSpan > 1 || colSpan > 1)
        {
            table = new PdfDictionary().Set(new PdfName("O"), new PdfName("Table"));
            if (!string.IsNullOrEmpty(scope))
                table.Set(new PdfName("Scope"), new PdfName(scope));
            if (rowSpan > 1)
                table.Set(new PdfName("RowSpan"), new PdfInteger(rowSpan.Value));
            if (colSpan > 1)
                table.Set(new PdfName("ColSpan"), new PdfInteger(colSpan.Value));
        }

        PdfDictionary? list = null;
        if (elem.ListNumbering is { } numbering)
        {
            list = new PdfDictionary()
                .Set(new PdfName("O"), new PdfName("List"))
                .Set(new PdfName("ListNumbering"), new PdfName(numbering));
        }

        PdfDictionary? layout = null;
        if (elem.BoundingBox is { } box)
        {
            layout = new PdfDictionary()
                .Set(new PdfName("O"), new PdfName("Layout"))
                .Set(new PdfName("BBox"), box.ToArray());
        }

        // One owner or none needs no array.
        var owners = (table is null ? 0 : 1) + (list is null ? 0 : 1) + (layout is null ? 0 : 1);
        if (owners < 2)
            return table ?? list ?? layout;
        return new PdfArray([.. new PdfObject?[] { table, list, layout }.OfType<PdfObject>()]);
    }


    // The walks below visit every element with an explicit stack, so the depth of a tree is not
    // limited by the stack of the thread that saves it. Where each element has one parent, each
    // takes time and memory in proportion to the number of elements; an element added under two
    // parents is walked once per path, so the time can grow exponentially with the depth before the
    // save refuses the tree. AddChild accepts a cycle (an untagged document never builds the tree).
    // A walk over a cycle would not stop until it ran out of memory, so the walks refuse it with
    // the cycle error first. Three of them, CollectElems, CollectPages and CollectLeavesByPage, keep
    // the elements on their current path and refuse to enter one twice. The other three,
    // BuildParentMap, FirstLeafPages and CollectStructTypes, keep no path: they are safe only
    // because each runs after CollectPages has walked the same tree from the document root and
    // refused a cycle. Reorder them and a graph put together some other way would run until memory
    // ran out instead of raising the cycle error.
    private const string CycleMessage =
        "The structure tree contains a cycle: an element is its own ancestor, so the tree cannot be walked.";

    private static void EnterElement(HashSet<PdfStructElem> path, PdfStructElem element)
    {
        if (!path.Add(element))
            throw new InvalidOperationException(
                CycleMessage);
    }

    // Work the walks of the last Build call did: one for each element a pre-order walk entered,
    // and FirstLeafPages' own steps when Build adds them. FirstLeafPages is static and counts only
    // for a caller that adds its steps, so a call that discards them is not seen here. The tests
    // read it to assert that a save does not walk the tree once per page. It belongs to the tree,
    // so saves of other documents do not share it, and Build resets it on entry.
    private long _walkSteps;

    internal long LastBuildSteps => _walkSteps;

    // Pre-order walk. visit(node, parent) runs on entry, in the order a recursive walk would enter
    // nodes; the root is visited first with a null parent. The visit runs before the node is read,
    // so a walk that must refuse a null child does it there. With guard set, the nodes on the
    // current path are kept and an element met twice on one path raises; a node leaves the path
    // when its children are done.
    private void PreOrder(PdfStructElem root, bool guard, Action<PdfStructElem, PdfStructElem?> visit)
    {
        var path = guard ? new HashSet<PdfStructElem>(ReferenceEqualityComparer.Instance) : null;
        var stack = new List<(PdfStructElem Node, int Next)>();

        void Enter(PdfStructElem node, PdfStructElem? parent)
        {
            _walkSteps++;
            visit(node, parent);
            if (path is not null)
                EnterElement(path, node);
            stack.Add((node, 0));
        }

        Enter(root, null);
        while (stack.Count > 0)
        {
            var (node, next) = stack[^1];
            if (next < node.Children.Count)
            {
                stack[^1] = (node, next + 1);
                Enter(node.Children[next], node);
            }
            else
            {
                path?.Remove(node);
                stack.RemoveAt(stack.Count - 1);
            }
        }
    }

    private void CollectElems(PdfStructElem parent, List<PdfStructElem> list)
        => PreOrder(parent, guard: true, (node, p) =>
        {
            if (p is not null)
                list.Add(node);
        });

    private void CollectPages(
        PdfStructElem root,
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap,
        List<PdfPage> pageOrder,
        Dictionary<PdfPage, int> pageStructParents)
        => PreOrder(root, guard: true, (node, _) =>
        {
            if (node is null)
                throw new ArgumentNullException("child", "A structure element has a null child.");
            // A page that is not written here gets no key: the key would be stamped on another document's page.
            if (node.Page is not null && pageRefMap.ContainsKey(node.Page))
                KeyPage(node.Page, pageOrder, pageStructParents);

            // A page that holds an MCID kid is keyed where the walk enters the element that holds the kid. An
            // object reference does not key its page: the page has no marked content of its own to find (14.7.4.4).
            if (node.HasContentKids)
            {
                for (var ki = 0; ki < node.KidCount; ki++)
                {
                    var kid = node.KidAt(ki);
                    if (kid.Kind == StructKidKind.MarkedContent)
                        KeyPage(kid.Page!, pageOrder, pageStructParents);
                }
            }
        });

    private static void KeyPage(PdfPage page, List<PdfPage> pageOrder, Dictionary<PdfPage, int> pageStructParents)
    {
        if (pageStructParents.ContainsKey(page))
            return;
        pageStructParents[page] = pageOrder.Count;
        pageOrder.Add(page);
    }

    // One walk that sorts every leaf (a page and an MCID of 0 or more, under a parent, and each
    // marked-content kid of an element) into the list of its page, in the order the walk enters them. A walk per page would visit every
    // element once per page. pageStructParents maps each page of this document that CollectPages found
    // to its index in the page order. RefuseUnresolvable has refused a leaf on any other page before Build runs, so the lookup
    // cannot miss.
    private List<(PdfStructElem Element, int Mcid)>[] CollectLeavesByPage(
        PdfStructElem root,
        int pageCount,
        Dictionary<PdfPage, int> pageStructParents)
    {
        var byPage = new List<(PdfStructElem Element, int Mcid)>[pageCount];
        for (var i = 0; i < pageCount; i++)
            byPage[i] = [];
        if (pageCount == 0)
            return byPage;

        PreOrder(root, guard: true, (node, p) =>
        {
            if (p is not null && node.Page is { } page && node.Mcid >= 0)
                byPage[pageStructParents[page]].Add((node, node.Mcid));

            // An element with an Mcid writes only that integer, so its content kids, which an element with an Mcid
            // cannot be given and which Save refuses when the Mcid was set later, are not listed.
            if (p is not null && node.HasContentKids && node.Mcid < 0)
            {
                for (var ki = 0; ki < node.KidCount; ki++)
                {
                    var kid = node.KidAt(ki);
                    if (kid.Kind == StructKidKind.MarkedContent)
                        byPage[pageStructParents[kid.Page!]].Add((node, kid.Mcid));
                }
            }
        });
        return byPage;
    }

    // Where an element is reached twice the last parent wins, as before; no saved file can show it,
    // because an element reached twice is refused (a duplicate MCID, or a reserved object that is
    // never assigned).
    private void BuildParentMap(PdfStructElem parent, Dictionary<PdfStructElem, PdfStructElem> map)
        => PreOrder(parent, guard: false, (node, p) =>
        {
            if (p is not null)
                map[node] = p;
        });

    /// <summary>
    /// Maps every element under <paramref name="root"/> (and <paramref name="root"/> itself) to the
    /// page of its first leaf descendant in document order, where a leaf is an element with a page
    /// and an MCID of 0 or more, or to null when it has none. Supplies the <c>/Pg</c> entry of a
    /// grouping element with no page of its own. <paramref name="steps"/> is the work done: one for
    /// each element entered and one for each parent-child edge followed, so a tree costs at most
    /// twice its elements, whatever its shape.
    /// </summary>
    internal static Dictionary<PdfStructElem, PdfPage?> FirstLeafPages(PdfStructElem root, out int steps)
    {
        var map = new Dictionary<PdfStructElem, PdfPage?>(ReferenceEqualityComparer.Instance);
        var stack = new List<(PdfStructElem Node, int Next, PdfPage? Found)>();
        steps = 0;
        var count = 0;
        if (root is null)
            return map;
        stack.Add((root, 0, null));
        count++;
        while (stack.Count > 0)
        {
            var (node, next, found) = stack[^1];
            if (next < node.KidCount)
            {
                var kid = node.KidAt(next);
                if (kid.Kind != StructKidKind.Element)
                {
                    // A marked-content kid is a leaf in its element's reading order: the first one met before
                    // any element kid answered names the page. A link or form kid names no marked content.
                    stack[^1] = (node, next + 1, found ?? (kid.Kind == StructKidKind.MarkedContent ? kid.Page : null));
                    continue;
                }

                var child = kid.Element!;
                count++;
                stack[^1] = (node, next + 1, found);
                if (map.TryGetValue(child, out var known))
                {
                    // An element reached by a second route: its answer is already known.
                    if (found is null)
                        stack[^1] = (node, next + 1, IsLeaf(child) ? child.Page : known);
                }
                else
                {
                    count++;
                    stack.Add((child, 0, null));
                }
                continue;
            }

            map[node] = found;
            stack.RemoveAt(stack.Count - 1);
            if (stack.Count > 0)
            {
                var (parent, parentNext, parentFound) = stack[^1];
                if (parentFound is null)
                    stack[^1] = (parent, parentNext, IsLeaf(node) ? node.Page : found);
            }
        }
        steps = count;
        return map;
    }

    private static bool IsLeaf(PdfStructElem element) => element.Page is not null && element.Mcid >= 0;

    // The page of the first marked-content kid of an element, in kid order; null when it has none.
    private static PdfPage? FirstMarkedContentPage(PdfStructElem element)
    {
        if (!element.HasContentKids || element.Mcid >= 0)
            return null;
        for (var i = 0; i < element.KidCount; i++)
        {
            var kid = element.KidAt(i);
            if (kid.Kind == StructKidKind.MarkedContent)
                return kid.Page;
        }

        return null;
    }

    private static PdfIndirectReference RequirePageRef(
        Dictionary<PdfPage, PdfIndirectReference> pageRefMap, PdfPage page, PdfStructElem element) =>
        pageRefMap.TryGetValue(page, out var pageRef)
            ? pageRef
            : throw new InvalidOperationException(
                $"The {element.StructType} structure element has a kid on a page that is not one of the document's pages.");

    // <</Type /OBJR /Pg page /Obj obj>>, in the key order of ISO 32000-1, Table 325.
    private static PdfDictionary ObjectReference(PdfIndirectReference page, PdfObject obj) =>
        new PdfDictionary()
            .Set(PdfName.Type, new PdfName("OBJR"))
            .Set(new PdfName("Pg"), page)
            .Set(new PdfName("Obj"), obj);

    private void CollectStructTypes(PdfStructElem elem, HashSet<string> types)
        => PreOrder(elem, guard: false, (node, _) => types.Add(node.StructType));
}
