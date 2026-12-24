// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Fonts;

namespace VellumPdf.Document;

/// <summary>
/// A single PDF page. Owns a content stream and a Resources dictionary.
/// The /Annots array (annotation/AcroForm seam) is populated on demand.
/// </summary>
public sealed class PdfPage
{
    private readonly PdfDictionary _fontResources = new();
    private readonly List<(string ResourceName, PdfFontResource Font)> _pendingStandard14Fonts = [];
    private readonly PdfDictionary _xObjectResources = new();
    private readonly PdfDictionary _extGStateResources = new();
    private readonly PdfDictionary _shadingResources = new();
    private readonly PdfDictionary _colorSpaceResources = new();
    private readonly PdfArray _annots = new();
    private bool _hasAnnots;
    private bool _hasExtGState;
    private bool _hasShading;
    private bool _hasColorSpace;

    /// <summary>
    /// /StructParents integer key for the ParentTree. Set by <see cref="PdfDocument.Save"/>
    /// when tagged content is present on this page. -1 means "not set".
    /// </summary>
    internal int StructParentsKey { get; set; } = -1;

    /// <summary>
    /// The document whose <see cref="PdfDocument.AddPage()"/> created this page, or
    /// <see langword="null"/> for a page built with the constructor. A document's page list changes
    /// only in <c>AddPage</c>, so a page that is not owned by a document when a member asks never
    /// becomes one of its pages later.
    /// </summary>
    internal PdfDocument? Owner { get; set; }

    /// <summary>The page's media box (its physical dimensions in PDF user space).</summary>
    public PdfRectangle MediaBox { get; }

    /// <summary>Page rotation in degrees clockwise (must be a multiple of 90). Default 0.</summary>
    public int Rotate { get; set; } = 0;

    /// <summary>Creates a page with the given media box.</summary>
    public PdfPage(PdfRectangle mediaBox) => MediaBox = mediaBox;

    private byte[]? _contentBytes;

    /// <summary>Raw PDF content stream bytes. Set by <see cref="Canvas.PdfCanvas.Finish"/>.</summary>
    /// <remarks>
    /// Any value is accepted and nothing is scanned. Setting it discards the glyph-0 entries the
    /// page took from <see cref="Canvas.PdfCanvas.Finish"/>, because the bytes they described are
    /// gone, so <see cref="PdfDocument.NotdefGlyphs"/> does not list a glyph 0 that bytes set here
    /// hold. <b>Do not</b> read an empty <see cref="PdfDocument.NotdefGlyphs"/> as proof that bytes
    /// set here reference no glyph 0.
    /// <para><b>Marked-content numbers are those the bytes hold.</b> Nothing renumbers them. Every canvas counts from
    /// 0, so an element matches bytes set here only if they hold the sequence it was registered for under the same
    /// number. <b>Do not pass</b> bytes joined from two canvases that both hold numbered sequences: their numbers repeat (ISO 32000-2, 14.7.5.2 gives each sequence of a
    /// content stream its own).</para>
    /// <para>Setting it also discards what <see cref="Canvas.PdfCanvas.Finish"/> recorded about marked-content
    /// tags, property-list strings, artifact boxes, numbers, <c>q</c> nesting and resource names,
    /// so a PDF/A save does not check their limits for this page's content,
    /// even when the bytes set are ones a canvas wrote. A font name given to
    /// <see cref="Canvas.PdfCanvas.SetFont"/> stays among the page's resources and is still
    /// checked.</para>
    /// <para>It discards as well where a long shown string is divided. Bytes set here are written as they are, so
    /// under a PDF/A-2 claim a string over 32,767 bytes in them is neither divided nor refused, even when they are the
    /// bytes this property returned. <b>Do not pass</b> one.</para>
    /// </remarks>
    public byte[]? ContentBytes
    {
        get => _contentBytes;
        set
        {
            _contentBytes = value;
            NotdefTally = null;
            LongestMarkedContentTag = null;
            PropertyListExtremes = default;
            ContentLimits = default;
        }
    }

    /// <summary>
    /// The marked-content tag with the most characters that the canvas which last finished this page
    /// wrote, or null. A PDF/A save judges its length. Cleared when <see cref="ContentBytes"/> is set directly.
    /// </summary>
    internal string? LongestMarkedContentTag { get; private set; }

    /// <summary>
    /// The largest property-list values of the canvas which last finished this page. A PDF/A save judges them.
    /// Cleared when <see cref="ContentBytes"/> is set directly.
    /// </summary>
    internal Canvas.PropertyListExtremes PropertyListExtremes { get; private set; }

    /// <summary>
    /// The numbers, <c>q</c> depth and names of the canvas which last finished this page that a
    /// PDF/A save judges. Cleared when <see cref="ContentBytes"/> is set directly.
    /// </summary>
    internal Canvas.ContentLimits ContentLimits { get; private set; }

    /// <summary>
    /// The content bytes a save writes. Under a PDF/A claim each shown string over 32,767 bytes is written as
    /// several <c>Tj</c> operators, which draw the same (ISO 19005-2, 6.1.13; ISO 32000-1, 9.4.3).
    /// </summary>
    internal byte[] ContentToSave(bool limitApplies)
    {
        var content = _contentBytes ?? [];
        if (!limitApplies || ContentLimits.Splits is not { Count: > 0 } splits)
            return content;

        using var buffer = new MemoryStream(content.Length + (splits.Count * 7));
        var written = 0;
        foreach (var split in splits)
        {
            buffer.Write(content, written, split.Offset - written);
            buffer.Write(split.Hex ? "> Tj\n<"u8 : ") Tj\n("u8);
            written = split.Offset;
        }

        buffer.Write(content, written, content.Length - written);
        return buffer.ToArray();
    }

    /// <summary>The inline graphics states and shadings of this page, for a PDF/A save to
    /// judge.</summary>
    internal PdfDictionary ExtGStateResources => _extGStateResources;

    internal PdfDictionary ShadingResources => _shadingResources;

    /// <summary>
    /// What the canvas that last finished this page wrote as glyph 0, as it stood at that
    /// <c>Finish</c>. Cleared when <see cref="ContentBytes"/> is set directly.
    /// </summary>
    internal Canvas.NotdefGlyphTally? NotdefTally { get; private set; }

    // Called by PdfCanvas.Finish(): the bytes and the glyph-0 snapshot belong together.
    internal void SetContent(byte[] bytes, Canvas.NotdefGlyphTally? notdef, string? longestMarkedContentTag,
        Canvas.PropertyListExtremes propertyListExtremes, Canvas.ContentLimits contentLimits)
    {
        _contentBytes = bytes;
        NotdefTally = notdef;
        LongestMarkedContentTag = longestMarkedContentTag;
        PropertyListExtremes = propertyListExtremes;
        ContentLimits = contentLimits;
    }

    // Called by PdfCanvas.Finish() — the font dict itself is materialised as a shared
    // indirect object (once per face, document-wide) by PdfDocument.Save() before the
    // page dictionary is built; see RegisterFontRef and PendingStandard14Fonts below.
    internal void RegisterStandard14FontUsage(string resourceName, PdfFontResource font) =>
        _pendingStandard14Fonts.Add((resourceName, font));

    // Consumed by PdfDocument.Save() to allocate the shared font objects and wire them
    // in via RegisterFontRef.
    internal IReadOnlyList<(string ResourceName, PdfFontResource Font)> PendingStandard14Fonts =>
        _pendingStandard14Fonts;

    // Called when embedding custom fonts — the font is its own indirect object.
    internal void RegisterFontRef(string resourceName, PdfIndirectReference fontRef) =>
        _fontResources.Set(new PdfName(resourceName), fontRef);

    internal void RegisterXObject(string resourceName, PdfIndirectReference xObjRef) =>
        _xObjectResources.Set(new PdfName(resourceName), xObjRef);

    /// <summary>
    /// Registers an inline /ExtGState entry (e.g. <c>&lt;&lt; /ca 0.5 &gt;&gt;</c>).
    /// Called by <see cref="Canvas.PdfCanvas"/> when setting alpha.
    /// </summary>
    internal void RegisterExtGState(string resourceName, PdfDictionary stateDict)
    {
        _extGStateResources.Set(new PdfName(resourceName), stateDict);
        _hasExtGState = true;
    }

    /// <summary>
    /// Registers an inline /Shading entry for a gradient shading dictionary.
    /// Called by <see cref="Canvas.PdfCanvas"/> when painting a gradient.
    /// </summary>
    internal void RegisterShading(string resourceName, PdfDictionary shadingDict)
    {
        _shadingResources.Set(new PdfName(resourceName), shadingDict);
        _hasShading = true;
    }

    /// <summary>
    /// Registers a /ColorSpace resource entry for an ICCBased or other colour space.
    /// Called by <see cref="PdfDocument"/> during materialisation.
    /// </summary>
    internal void RegisterColorSpace(string resourceName, PdfObject colorSpace)
    {
        _colorSpaceResources.Set(new PdfName(resourceName), colorSpace);
        _hasColorSpace = true;
    }

    /// <summary>Adds an annotation reference (annotation/AcroForm seam).</summary>
    public void AddAnnotation(PdfIndirectReference annotRef)
    {
        _annots.Add(annotRef);
        _hasAnnots = true;
    }

    internal PdfDictionary BuildDictionary(
        PdfIndirectReference parentRef,
        PdfIndirectReference contentRef,
        bool structureTabOrder = false)
    {
        var procSet = new PdfArray([PdfName.PDF, PdfName.Text, PdfName.ImageB, PdfName.ImageC, PdfName.ImageI]);
        var resources = new PdfDictionary()
            .Set(PdfName.ProcSet, procSet)
            .Set(PdfName.Font, _fontResources)
            .Set(PdfName.XObject, _xObjectResources);

        if (_hasExtGState)
            resources.Set(PdfName.ExtGState, _extGStateResources);

        if (_hasShading)
            resources.Set(PdfName.Shading, _shadingResources);

        if (_hasColorSpace)
            resources.Set(PdfName.ColorSpace, _colorSpaceResources);

        var pageDict = new PdfDictionary()
            .Set(PdfName.Type, PdfName.Page)
            .Set(PdfName.Parent, parentRef)
            .Set(PdfName.MediaBox, MediaBox.ToArray())
            .Set(PdfName.Resources, resources)
            .Set(PdfName.Contents, contentRef);

        if (Rotate != 0)
            pageDict.Set(PdfName.Rotate, Rotate);

        if (_hasAnnots)
        {
            pageDict.Set(PdfName.Annots, _annots);

            // PDF/UA-1 (ISO 14289-1 §7.18.3): a page with annotations must declare a tab
            // order; /Tabs /S means "follow the structure tree" — the accessible choice.
            if (structureTabOrder)
                pageDict.Set(new PdfName("Tabs"), new PdfName("S"));
        }

        if (StructParentsKey >= 0)
            pageDict.Set(new PdfName("StructParents"), new PdfInteger(StructParentsKey));

        return pageDict;
    }
}
