// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Graphics;

namespace VellumPdf.Canvas;

/// <summary>
/// Low-level PDF content stream builder. Emits PDF operators for graphics
/// state, text, paths, and marked content (PDF/UA tagging seam).
///
/// Coordinates are in PDF user-space (points, Y-up). The layout engine
/// performs the Y-down→Y-up flip at a single boundary before calling here.
/// </summary>
/// <remarks>
/// Every number a method writes into the content stream must be finite. <c>NaN</c> and both
/// infinities are not PDF numbers (ISO 32000-2, 7.3.3), so a method that would write one throws
/// <see cref="ArgumentException"/> with the message text <see cref="PdfReal"/> uses, and writes
/// nothing of that operator. The check is per operand and covers the colour,
/// graphics-state, path, font-size and text-positioning operators alike. Zero, negative and out-of-range finite values
/// are not refused here; for a colour component that is a "shall" in ISO 32000-2, 8.6.4.3 that
/// this class does not enforce.
/// <para><see cref="AppendArc"/> is the one exception to "writes nothing": a <c>NaN</c> or
/// positive-infinite radius, or an angle that makes the sweep non-finite, is skipped without drawing and
/// without throwing. A non-finite centre is refused when the arc is drawn, because a radius of 0 or a
/// zero sweep returns before the centre is looked at. A negative radius, negative infinity included,
/// is refused.</para>
/// <para><b>Attention</b>: a non-finite operand is never written as the token <c>NaN</c> or
/// <c>Infinity</c>; the call throws instead.</para>
/// <para>An operand is written rounded to at most five decimal places. When the rounded text has no
/// decimal point and lies outside the 32-bit range it is written with <c>.0</c>, as a real, the way
/// <see cref="PdfReal"/> writes it.</para>
/// <para><b>Under a PDF/A-2 claim the save refuses a number whose magnitude, as written, exceeds
/// 3.403 × 10^38.</b> <c>Save</c>, <c>SaveAsync</c> and <c>PrepareForSigning</c> throw
/// <see cref="InvalidOperationException"/> before writing, because ISO 19005-2, 6.1.13 allows no
/// larger real and the file would not comply. That covers operands, gradient coordinates and
/// colours, and opacity. An artifact's <c>BBox</c> beyond that magnitude is refused by the same
/// calls with <see cref="ArgumentException"/> (<c>ParamName</c> <c>bbox</c>) instead.
/// <b>Do not pass</b> such a number without a claim.</para>
/// </remarks>
public sealed partial class PdfCanvas
{
    private readonly MemoryStream _ops = new();
    private readonly PdfPage _page;
    private readonly Dictionary<string, PdfFontResource> _usedFonts = new();
    // Written form of each font resource name used here, to the name itself: two names with one form are one key.
    private readonly Dictionary<string, string> _usedFontForms = new(StringComparer.Ordinal);
    // The marked-content tag with the most characters, which a PDF/A save judges (ISO 19005-2, 6.1.13).
    private string? _longestTag;
    // What a PDF/A save judges in the content written so far (ISO 19005-2, 6.1.13).
    private ContentLimits _limits;
    // Where the shown strings over 32,767 bytes are divided when the document claims PDF/A.
    private List<TextSplit>? _splits;
    private int _qDepth;
    private int _mcidCounter;

    // ExtGState dedup: key encodes the parameters, value is the resource name.
    // Keys use format "ca:0.5" or "CA:0.5" or "ca:0.5;CA:0.75".
    private readonly Dictionary<string, string> _extGStateIndex = new(StringComparer.Ordinal);
    private int _extGStateCounter;
    // What this canvas registered on the page, restored there by Finish (#966).
    private readonly object _resourceToken = new();
    private List<(string Name, PdfDictionary Value)>? _extGStates;
    private List<(string Name, PdfDictionary Value)>? _shadings;

    // Current font retained for measurement (set by SetFont; null when only SetFontByName was used).
    private PdfFontResource? _currentFont;
    private double _currentFontSize;

    // Shading dedup: key is the canonical descriptor string, value is resource name.
    private readonly Dictionary<string, string> _shadingIndex = new(StringComparer.Ordinal);
    private int _shadingCounter;

    private readonly List<TextEncodingWarning> _textEncodingWarnings = [];

    // Glyph-0 writes, created on the first one. The resource name is kept apart from _currentFont
    // because SetFontByName selects a font the canvas holds no resource object for.
    private NotdefGlyphTally? _notdef;
    private string? _currentFontResource;
    private static readonly IReadOnlyList<NotdefGlyphWarning> NoNotdefGlyphs = [];

    /// <summary>
    /// Characters passed to <see cref="ShowText"/> that WinAnsiEncoding could not represent and
    /// that were therefore substituted with '?' in the content stream. Empty when every character
    /// shown so far is in WinAnsi. Reflects WinAnsi coverage for the 12 non-symbolic Standard-14
    /// fonts; with a Symbol or ZapfDingbats font this list is not meaningful, since those fonts
    /// use their own symbolic encoding rather than WinAnsi.
    /// </summary>
    /// <remarks>
    /// Only <see cref="ShowText"/> adds to this list. A glyph 0 written by
    /// <see cref="ShowGlyphs(System.ReadOnlySpan{ushort})"/> is listed in
    /// <see cref="NotdefGlyphs"/>.
    /// </remarks>
    public IReadOnlyList<TextEncodingWarning> TextEncodingWarnings => _textEncodingWarnings;

    /// <summary>
    /// The characters this canvas wrote as glyph 0 (<c>.notdef</c>), one entry per character and
    /// font resource, in order of first occurrence. Empty until the first one.
    /// </summary>
    /// <remarks>
    /// <b>Nothing here is refused and nothing throws.</b> The list takes no input, and the canvas
    /// writes glyph 0 whatever the list says. ISO 19005-2, 6.2.11.8, and ISO 14289-1, 7.21.8,
    /// forbid a
    /// reference to <c>.notdef</c> in a PDF/A-2 or PDF/UA-1 file, so this list is how a caller of
    /// the Kernel finds out. It is separate from <see cref="TextEncodingWarnings"/>, which lists
    /// characters that <see cref="ShowText"/> wrote as '?'; glyph 0 is not listed there.
    /// <para>The list is live: it holds everything this canvas wrote since it was created, and the
    /// entries' counts grow as the canvas draws. At most 1,000 entries are held;
    /// <see cref="NotdefGlyphsDropped"/> counts the occurrences of entries past that. Glyph ids
    /// passed to <see cref="ShowGlyphs(System.ReadOnlySpan{ushort})"/> are listed with no
    /// character, because the canvas sees ids and not text. <b>Do not</b> read an empty list as
    /// proof that the file holds no glyph 0: content bytes set directly on the page are not
    /// scanned, and a <c>Tj</c> written through another route is not seen.</para>
    /// <para>Reading the list while another thread draws on this canvas is not supported.
    /// <see cref="VellumPdf.Document.PdfDocument.NotdefGlyphs"/> gathers the lists of a document's
    /// finished pages.</para>
    /// </remarks>
    public IReadOnlyList<NotdefGlyphWarning> NotdefGlyphs => _notdef?.Entries ?? NoNotdefGlyphs;

    /// <summary>
    /// The number of glyph-0 writes not listed in <see cref="NotdefGlyphs"/> because the list
    /// already held 1,000 entries, saturating at <see cref="int.MaxValue"/>.
    /// </summary>
    /// <remarks>
    /// <b>Nothing here is refused and nothing throws.</b> A write for an entry already in the list
    /// is counted in that entry, not here. <b>Do not</b> read zero as proof that the list is
    /// complete for content written some other way; see <see cref="NotdefGlyphs"/>. Reading it
    /// while another thread draws on this canvas is not supported.
    /// </remarks>
    public int NotdefGlyphsDropped => _notdef?.Dropped ?? 0;

    // For the layout channel, which reads the tally by difference.
    internal NotdefGlyphTally? NotdefTally => _notdef;

    // The q depth, and the depth at which the outermost cm still in force was written, or -1.
    private int _transformDepth = -1;

    // True while a matrix written by Concat applies, so a position in the operands is not one in
    // default user space. Content set on the page by another route is not seen.
    internal bool HasTransform => _transformDepth >= 0;

    /// <summary>Creates a content stream builder targeting the given page.</summary>
    public PdfCanvas(PdfPage page) => _page = page;

    // ── Graphics state ──────────────────────────────────────────────────────

    /// <summary>Pushes the current graphics state onto the stack. Emits <c>q</c>.</summary>
    /// <remarks>
    /// <b>Under a PDF/A-2 claim the save refuses a page whose <c>q</c> operators nest more than 28
    /// deep</b> with <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13 allows no
    /// deeper nesting and the file would not comply. <b>Do not</b> nest deeper without a claim.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for <c>q</c> operators nested
    /// more than 28 deep (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas SaveState()
    {
        WriteOp("q"u8);
        if (++_qDepth > _limits.QDepth)
            _limits = _limits with { QDepth = _qDepth };
        return this;
    }
    /// <summary>Pops the graphics state off the stack, restoring the previous state. Emits <c>Q</c>.</summary>
    public PdfCanvas RestoreState()
    {
        WriteOp("Q"u8);
        // A Q with no q to match does not lower the depth of the q operators that follow it.
        if (_qDepth > 0)
        {
            if (_transformDepth == _qDepth) _transformDepth = -1;
            _qDepth--;
        }
        return this;
    }

    /// <summary>Concatenates the matrix [a b c d e f] onto the current transformation matrix. Emits <c>cm</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas Concat(double a, double b, double c, double d, double e, double f)
    {
        WriteOpAscii($"{N(a)} {N(b)} {N(c)} {N(d)} {N(e)} {N(f)} cm");
        if (_transformDepth < 0) _transformDepth = _qDepth;
        return this;
    }

    /// <summary>Sets the line width for stroking. Emits <c>w</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetLineWidth(double w) { WriteOpAscii($"{N(w)} w"); return this; }
    /// <summary>Sets the line cap style (0 butt, 1 round, 2 square). Emits <c>J</c>.</summary>
    public PdfCanvas SetLineCap(int cap) { WriteOpAscii($"{cap} J"); return this; }
    /// <summary>Sets the line join style (0 miter, 1 round, 2 bevel). Emits <c>j</c>.</summary>
    public PdfCanvas SetLineJoin(int join) { WriteOpAscii($"{join} j"); return this; }
    /// <summary>Sets the miter limit for mitered line joins. Emits <c>M</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetMiterLimit(double m) { WriteOpAscii($"{N(m)} M"); return this; }

    /// <summary>Sets the stroke colour in DeviceRGB (each component in [0, 1]). Emits <c>RG</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetStrokeColorRgb(double r, double g, double b)
    { WriteOpAscii($"{N(r)} {N(g)} {N(b)} RG"); return this; }

    /// <summary>Sets the fill colour in DeviceRGB (each component in [0, 1]). Emits <c>rg</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetFillColorRgb(double r, double g, double b)
    { WriteOpAscii($"{N(r)} {N(g)} {N(b)} rg"); return this; }

    /// <summary>Sets the stroke colour in DeviceGray (in [0, 1]). Emits <c>G</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetStrokeColorGray(double g) { WriteOpAscii($"{N(g)} G"); return this; }
    /// <summary>Sets the fill colour in DeviceGray (in [0, 1]). Emits <c>g</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetFillColorGray(double g) { WriteOpAscii($"{N(g)} g"); return this; }

    // ── Feature 4: CMYK colour ──────────────────────────────────────────────

    /// <summary>
    /// Sets the fill colour to the given CMYK values (each in [0, 1]).
    /// Emits the <c>k</c> operator.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetFillColorCmyk(double c, double m, double y, double k)
    { WriteOpAscii($"{N(c)} {N(m)} {N(y)} {N(k)} k"); return this; }

    /// <summary>
    /// Sets the stroke colour to the given CMYK values (each in [0, 1]).
    /// Emits the <c>K</c> operator.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetStrokeColorCmyk(double c, double m, double y, double k)
    { WriteOpAscii($"{N(c)} {N(m)} {N(y)} {N(k)} K"); return this; }

    // ── ICCBased / general N-component colour spaces ────────────────────────

    /// <summary>
    /// Selects the named colour space as the current non-stroking (fill) colour space.
    /// Emits <c>/resourceName cs</c>.
    /// Use after registering an ICCBased space via
    /// <see cref="Document.PdfDocument.RegisterIccBasedColorSpace"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="resourceName"/> holds the null character (ISO 32000-2, 7.3.5); nothing is written.
    /// A character above U+00FF is written as a Latin-1 byte, the closest one or <c>?</c>: <b>do not pass</b> one, version 3.0 will refuse it.
    /// </exception>
    /// <remarks><b>A null <paramref name="resourceName"/> is refused</b> with
    /// <see cref="ArgumentNullException"/> (a null has no name to write).
    /// <para><b>Under a PDF/A-2 claim the save refuses a name longer than 127 bytes</b> with
    /// <see cref="InvalidOperationException"/>, not this call, because ISO 19005-2, 6.1.13 allows
    /// no longer name and the file would not comply. <b>Do not pass</b> one without a claim.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="resourceName"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a name longer than
    /// 127 bytes (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas SetFillColorSpace(string resourceName)
    {
        ArgumentNullException.ThrowIfNull(resourceName);
        WriteEscapedName(resourceName);
        JudgeName(resourceName, "cs");
        _ops.Write(" cs"u8);
        _ops.WriteByte((byte)'\n');
        return this;
    }

    /// <summary>
    /// Selects the named colour space as the current stroking colour space.
    /// Emits <c>/resourceName CS</c>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="resourceName"/> holds the null character (ISO 32000-2, 7.3.5); nothing is written.
    /// A character above U+00FF is written as a Latin-1 byte, the closest one or <c>?</c>: <b>do not pass</b> one, version 3.0 will refuse it.
    /// </exception>
    /// <remarks><b>A null <paramref name="resourceName"/> is refused</b> with
    /// <see cref="ArgumentNullException"/> (a null has no name to write).
    /// <para><b>Under a PDF/A-2 claim the save refuses a name longer than 127 bytes</b> with
    /// <see cref="InvalidOperationException"/>, not this call, because ISO 19005-2, 6.1.13 allows
    /// no longer name and the file would not comply. <b>Do not pass</b> one without a claim.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="resourceName"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a name longer than
    /// 127 bytes (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas SetStrokeColorSpace(string resourceName)
    {
        ArgumentNullException.ThrowIfNull(resourceName);
        WriteEscapedName(resourceName);
        JudgeName(resourceName, "CS");
        _ops.Write(" CS"u8);
        _ops.WriteByte((byte)'\n');
        return this;
    }

    /// <summary>
    /// Sets the fill (non-stroking) colour components for the current colour space.
    /// Emits <c>c1 c2 … scn</c>. Use with ICCBased or Separation colour spaces
    /// after calling <see cref="SetFillColorSpace"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="components"/> is empty, reported with <c>ParamName</c> <c>components</c>, or a
    /// component is <c>NaN</c> or infinite; see the type remarks.
    /// </exception>
    public PdfCanvas SetFillColor(params ReadOnlySpan<double> components)
    {
        if (components.IsEmpty)
            throw new ArgumentException("At least one colour component is required.", nameof(components));
        var sb = new StringBuilder();
        for (var i = 0; i < components.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(N(components[i]));
        }
        sb.Append(" scn");
        WriteOpAscii(sb.ToString());
        return this;
    }

    /// <summary>
    /// Sets the stroking colour components for the current colour space.
    /// Emits <c>c1 c2 … SCN</c>. Use with ICCBased or Separation colour spaces
    /// after calling <see cref="SetStrokeColorSpace"/>.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="components"/> is empty, reported with <c>ParamName</c> <c>components</c>, or a
    /// component is <c>NaN</c> or infinite; see the type remarks.
    /// </exception>
    public PdfCanvas SetStrokeColor(params ReadOnlySpan<double> components)
    {
        if (components.IsEmpty)
            throw new ArgumentException("At least one colour component is required.", nameof(components));
        var sb = new StringBuilder();
        for (var i = 0; i < components.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(N(components[i]));
        }
        sb.Append(" SCN");
        WriteOpAscii(sb.ToString());
        return this;
    }

    // ── Feature 3: Dash patterns ────────────────────────────────────────────

    /// <summary>
    /// Sets the line dash pattern.
    /// Emits <c>[a b …] phase d</c>.
    /// Pass an empty span to set a solid line.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetLineDash(ReadOnlySpan<double> pattern, double phase)
    {
        var sb = new StringBuilder("[");
        for (var i = 0; i < pattern.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(N(pattern[i]));
        }
        sb.Append("] ");
        sb.Append(N(phase));
        sb.Append(" d");
        WriteOpAscii(sb.ToString());
        return this;
    }

    /// <summary>
    /// Resets the line to solid (no dash).
    /// Emits <c>[] 0 d</c>.
    /// </summary>
    public PdfCanvas SetSolidLine() { WriteOp("[] 0 d"u8); return this; }

    // ── Feature 1: Transparency / ExtGState ────────────────────────────────

    /// <summary>
    /// Sets the fill (non-stroking) opacity.
    /// Registers an inline <c>/ExtGState</c> resource entry
    /// <c>&lt;&lt; /ca <paramref name="alpha"/> &gt;&gt;</c> and emits
    /// <c>/GSn gs</c>. Values are deduplicated by alpha value so repeated
    /// calls with the same alpha reuse a single resource entry.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetFillAlpha(double alpha)
    {
        var gsName = GetOrRegisterExtGState($"ca:{N(alpha)}", fillAlpha: alpha, strokeAlpha: null);
        WriteOpAscii($"/{gsName} gs");
        return this;
    }

    /// <summary>
    /// Sets the stroke opacity.
    /// Registers an inline <c>/ExtGState</c> resource entry
    /// <c>&lt;&lt; /CA <paramref name="alpha"/> &gt;&gt;</c> and emits
    /// <c>/GSn gs</c>.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetStrokeAlpha(double alpha)
    {
        var gsName = GetOrRegisterExtGState($"CA:{N(alpha)}", fillAlpha: null, strokeAlpha: alpha);
        WriteOpAscii($"/{gsName} gs");
        return this;
    }

    private string GetOrRegisterExtGState(string key, double? fillAlpha, double? strokeAlpha)
    {
        if (_extGStateIndex.TryGetValue(key, out var existing))
            return existing;

        var name = $"GS{++_extGStateCounter}";
        _extGStateIndex[key] = name;

        var dict = new PdfDictionary();
        if (fillAlpha.HasValue)
            dict.Set(new PdfName("ca"), new PdfReal(fillAlpha.Value));
        if (strokeAlpha.HasValue)
            dict.Set(new PdfName("CA"), new PdfReal(strokeAlpha.Value));

        (_extGStates ??= []).Add((name, dict));
        _page.RegisterExtGState(name, dict, _resourceToken);
        return name;
    }

    // ── Feature 2: Clipping ─────────────────────────────────────────────────

    /// <summary>
    /// Intersects the current path with the clipping path using the non-zero
    /// winding rule. Emits the <c>W</c> operator.
    ///
    /// <para>
    /// Per PDF spec (ISO 32000-2 §8.5.4), <c>W</c> must be paired with a path-painting
    /// or <c>n</c> operator on the same path. Typical usage:
    /// <code>
    /// canvas.Rectangle(...).Clip().EndPath(); // establish clip, discard path
    /// canvas.PaintAxialGradient(...);          // paint within clip
    /// </code>
    /// </para>
    /// </summary>
    public PdfCanvas Clip() { WriteOp("W"u8); return this; }

    /// <summary>
    /// Intersects the current path with the clipping path using the even-odd rule.
    /// Emits the <c>W*</c> operator.
    ///
    /// <para>See <see cref="Clip"/> for usage notes.</para>
    /// </summary>
    public PdfCanvas ClipEvenOdd() { WriteOp("W*"u8); return this; }

    // ── Path construction ───────────────────────────────────────────────────

    /// <summary>Begins a new subpath at (<paramref name="x"/>, <paramref name="y"/>). Emits <c>m</c>.</summary>
    /// <exception cref="ArgumentException">A number this method would write is <c>NaN</c> or infinite; see the type remarks.</exception>
    public PdfCanvas MoveTo(double x, double y)
    { WriteOpAscii($"{N(x)} {N(y)} m"); _pathBegun = true; return this; }
    /// <summary>Appends a straight line segment to (<paramref name="x"/>, <paramref name="y"/>). Emits <c>l</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas LineTo(double x, double y) { WriteOpAscii($"{N(x)} {N(y)} l"); return this; }

    /// <summary>Appends a cubic Bézier curve with control points (x1,y1) and (x2,y2) ending at (x3,y3). Emits <c>c</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    { WriteOpAscii($"{N(x1)} {N(y1)} {N(x2)} {N(y2)} {N(x3)} {N(y3)} c"); return this; }

    /// <summary>
    /// Appends a circular arc centred at (<paramref name="cx"/>, <paramref name="cy"/>) with the
    /// given <paramref name="radius"/>, sweeping from <paramref name="startAngle"/> to
    /// <paramref name="endAngle"/>, approximated by cubic Bézier segments (one <c>c</c> per ≤90°).
    ///
    /// <para>
    /// Angles are in radians, measured counter-clockwise from the +X axis in PDF user space
    /// (Y-up). A sweep where <paramref name="endAngle"/> &lt; <paramref name="startAngle"/>
    /// runs clockwise.
    /// </para>
    /// <para>
    /// This is an append-only path operator: it emits no <c>m</c>. The caller must already have
    /// positioned the current point at the arc start
    /// (cx + radius·cos(startAngle), cy + radius·sin(startAngle)) via <see cref="MoveTo"/> or
    /// <see cref="LineTo"/>, otherwise an implicit straight segment is drawn to the first
    /// control span.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The centre is <c>NaN</c> or infinite and the arc is drawn; see the type remarks. A zero
    /// radius, a <c>NaN</c> or positive-infinite radius, or a zero or non-finite sweep, returns
    /// without drawing and without checking the centre.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="radius"/> is negative, negative infinity included. It is checked before the
    /// sweep, so a negative radius is refused even when the sweep is zero.
    /// </exception>
    public PdfCanvas AppendArc(double cx, double cy, double radius, double startAngle, double endAngle)
    {
        if (radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius), radius, "Radius must be non-negative.");

        var sweep = endAngle - startAngle;
        if (radius == 0 || sweep == 0 || !double.IsFinite(sweep) || !double.IsFinite(radius))
            return this;

        var segments = (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2));
        var delta = sweep / segments;
        var kappa = (4.0 / 3.0) * Math.Tan(delta / 4);

        var theta1 = startAngle;
        for (var i = 0; i < segments; i++)
        {
            var theta2 = theta1 + delta;
            var cos1 = Math.Cos(theta1);
            var sin1 = Math.Sin(theta1);
            var cos2 = Math.Cos(theta2);
            var sin2 = Math.Sin(theta2);

            var c1x = cx + (radius * (cos1 - (kappa * sin1)));
            var c1y = cy + (radius * (sin1 + (kappa * cos1)));
            var c2x = cx + (radius * (cos2 + (kappa * sin2)));
            var c2y = cy + (radius * (sin2 - (kappa * cos2)));
            var ex = cx + (radius * cos2);
            var ey = cy + (radius * sin2);

            CurveTo(c1x, c1y, c2x, c2y, ex, ey);
            theta1 = theta2;
        }

        return this;
    }

    /// <summary>Appends a rectangle with lower-left corner (<paramref name="x"/>, <paramref name="y"/>), width <paramref name="w"/> and height <paramref name="h"/> as a complete subpath. Emits <c>re</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas Rectangle(double x, double y, double w, double h)
    { WriteOpAscii($"{N(x)} {N(y)} {N(w)} {N(h)} re"); _pathBegun = true; return this; }

    /// <summary>Closes the current subpath with a line back to its start point. Emits <c>h</c>.</summary>
    public PdfCanvas ClosePath() { WriteOp("h"u8); return this; }
    /// <summary>Strokes the current path. Emits <c>S</c>.</summary>
    public PdfCanvas Stroke() { WriteOp("S"u8); _pathBegun = false; return this; }
    /// <summary>Fills the current path using the non-zero winding rule. Emits <c>f</c>.</summary>
    public PdfCanvas Fill() { WriteOp("f"u8); _pathBegun = false; return this; }
    /// <summary>Fills the current path using the even-odd rule. Emits <c>f*</c>.</summary>
    public PdfCanvas FillEvenOdd() { WriteOp("f*"u8); _pathBegun = false; return this; }
    /// <summary>Fills (non-zero winding) then strokes the current path. Emits <c>B</c>.</summary>
    public PdfCanvas FillAndStroke() { WriteOp("B"u8); _pathBegun = false; return this; }
    /// <summary>Closes then strokes the current subpath. Emits <c>s</c>.</summary>
    public PdfCanvas CloseAndStroke() { WriteOp("s"u8); _pathBegun = false; return this; }
    /// <summary>Ends the current path without filling or stroking (no-op painting). Emits <c>n</c>.</summary>
    public PdfCanvas EndPath() { WriteOp("n"u8); _pathBegun = false; return this; }

    // ── Feature 5: Axial and radial shadings ────────────────────────────────

    /// <summary>
    /// Paints an axial (linear) gradient from point (<paramref name="x0"/>, <paramref name="y0"/>)
    /// to (<paramref name="x1"/>, <paramref name="y1"/>), blending from colour <paramref name="c0"/>
    /// to <paramref name="c1"/>. Registers an inline <c>/Shading</c> resource and emits <c>sh</c>.
    ///
    /// <para>
    /// Typical usage to paint within a clipped region:
    /// <code>
    /// canvas.SaveState();
    /// canvas.Rectangle(x, y, w, h).Clip().EndPath();
    /// canvas.PaintAxialGradient(x, y, x + w, y, c0, c1);
    /// canvas.RestoreState();
    /// </code>
    /// </para>
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas PaintAxialGradient(
        double x0, double y0, double x1, double y1,
        KernelColor c0, KernelColor c1)
    {
        var key = $"axial:{N(x0)},{N(y0)},{N(x1)},{N(y1)};c0:{N(c0.R)},{N(c0.G)},{N(c0.B)};c1:{N(c1.R)},{N(c1.G)},{N(c1.B)}";
        var shName = GetOrRegisterAxialShading(key, x0, y0, x1, y1, c0, c1);
        WriteOpAscii($"/{shName} sh");
        return this;
    }

    /// <summary>
    /// Paints a radial (circular) gradient between two circles.
    /// Circle 0: centre (<paramref name="x0"/>, <paramref name="y0"/>), radius <paramref name="r0"/>.
    /// Circle 1: centre (<paramref name="x1"/>, <paramref name="y1"/>), radius <paramref name="r1"/>.
    /// Colour blends from <paramref name="c0"/> to <paramref name="c1"/>.
    /// Registers an inline <c>/Shading</c> resource and emits <c>sh</c>.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas PaintRadialGradient(
        double x0, double y0, double r0,
        double x1, double y1, double r1,
        KernelColor c0, KernelColor c1)
    {
        var key = $"radial:{N(x0)},{N(y0)},{N(r0)},{N(x1)},{N(y1)},{N(r1)};c0:{N(c0.R)},{N(c0.G)},{N(c0.B)};c1:{N(c1.R)},{N(c1.G)},{N(c1.B)}";
        var shName = GetOrRegisterRadialShading(key, x0, y0, r0, x1, y1, r1, c0, c1);
        WriteOpAscii($"/{shName} sh");
        return this;
    }

    private string GetOrRegisterAxialShading(
        string key, double x0, double y0, double x1, double y1,
        KernelColor c0, KernelColor c1)
    {
        if (_shadingIndex.TryGetValue(key, out var existing))
            return existing;

        var name = $"Sh{++_shadingCounter}";
        _shadingIndex[key] = name;

        var fn = BuildType2Function(c0, c1);
        var coords = new PdfArray([
            new PdfReal(x0), new PdfReal(y0),
            new PdfReal(x1), new PdfReal(y1),
        ]);
        var shading = new PdfDictionary()
            .Set(PdfName.ShadingType, new PdfInteger(2))
            .Set(PdfName.ColorSpace, PdfName.DeviceRGB)
            .Set(PdfName.Coords, coords)
            .Set(PdfName.Function, fn)
            .Set(PdfName.Extend, new PdfArray([PdfBoolean.True, PdfBoolean.True]));

        (_shadings ??= []).Add((name, shading));
        _page.RegisterShading(name, shading, _resourceToken);
        return name;
    }

    private string GetOrRegisterRadialShading(
        string key, double x0, double y0, double r0,
        double x1, double y1, double r1,
        KernelColor c0, KernelColor c1)
    {
        if (_shadingIndex.TryGetValue(key, out var existing))
            return existing;

        var name = $"Sh{++_shadingCounter}";
        _shadingIndex[key] = name;

        var fn = BuildType2Function(c0, c1);
        var coords = new PdfArray([
            new PdfReal(x0), new PdfReal(y0), new PdfReal(r0),
            new PdfReal(x1), new PdfReal(y1), new PdfReal(r1),
        ]);
        var shading = new PdfDictionary()
            .Set(PdfName.ShadingType, new PdfInteger(3))
            .Set(PdfName.ColorSpace, PdfName.DeviceRGB)
            .Set(PdfName.Coords, coords)
            .Set(PdfName.Function, fn)
            .Set(PdfName.Extend, new PdfArray([PdfBoolean.True, PdfBoolean.True]));

        (_shadings ??= []).Add((name, shading));
        _page.RegisterShading(name, shading, _resourceToken);
        return name;
    }

    /// <summary>
    /// Builds a Type 2 (exponential interpolation) function with
    /// /Domain [0 1], /N 1, /C0 and /C1 from the two colours.
    /// </summary>
    private static PdfDictionary BuildType2Function(KernelColor c0, KernelColor c1)
    {
        var domain = new PdfArray([new PdfReal(0), new PdfReal(1)]);
        var c0Array = new PdfArray([new PdfReal(c0.R), new PdfReal(c0.G), new PdfReal(c0.B)]);
        var c1Array = new PdfArray([new PdfReal(c1.R), new PdfReal(c1.G), new PdfReal(c1.B)]);
        return new PdfDictionary()
            .Set(PdfName.FunctionType, new PdfInteger(2))
            .Set(PdfName.Domain, domain)
            .Set(PdfName.C0, c0Array)
            .Set(PdfName.C1, c1Array)
            .Set(PdfName.N, new PdfInteger(1));
    }

    // ── Text operators ──────────────────────────────────────────────────────

    /// <summary>Begins a text object. Emits <c>BT</c>.</summary>
    public PdfCanvas BeginText() { WriteOp("BT"u8); return this; }
    /// <summary>Ends the current text object. Emits <c>ET</c>.</summary>
    public PdfCanvas EndText() { WriteOp("ET"u8); return this; }

    /// <summary>Selects the given font resource at the specified size, registering it for inclusion in the page resources. Emits <c>Tf</c>.</summary>
    /// <remarks>
    /// <b>A font whose resource name is written as the same bytes as a different font resource name
    /// already used on this canvas is refused</b> with <see cref="ArgumentException"/> (<c>ParamName</c>
    /// <c>font</c>), and nothing changes. A character above U+00FF is written as one Latin-1 byte, the closest one or <c>?</c>, so two names
    /// that differ only there would be one key of the page's font dictionary, and ISO 32000-2, 7.3.7
    /// allows a key once. This call compares the font resources this canvas was given;
    /// <see cref="Finish"/> compares them with the other font names of the page.
    /// <para><b>A null <paramref name="font"/> is refused</b> with <see cref="ArgumentNullException"/> (a null has no font to write).</para>
    /// <para><b>Under a PDF/A-2 claim the save refuses a resource name longer than 127 bytes</b>
    /// with <see cref="InvalidOperationException"/>, not this call, because ISO 19005-2, 6.1.13
    /// allows no longer name and the file would not comply. The name stays on the page when the page
    /// is drawn again. <b>Do not pass</b> one without a claim.</para>
    /// </remarks>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    /// <exception cref="ArgumentException">
    /// The collision above. A name that holds the null character is refused earlier, when the
    /// <see cref="PdfFontResource"/> is constructed.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a resource name longer than
    /// 127 bytes or a size beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas SetFont(PdfFontResource font, double size)
    {
        ArgumentNullException.ThrowIfNull(font);
        // Format the size and judge the name before touching any state or writing it, so a refused
        // call leaves neither a half-written operator nor a changed current font behind.
        var sizeToken = N(size);
        // A name this canvas already holds has its form claimed.
        if (font.ResourceName is not { } used || !_usedFonts.ContainsKey(used))
            Core.NameRules.ClaimForm(_usedFontForms, font.ResourceName, nameof(font), "font resource on this canvas");
        _usedFonts[font.ResourceName] = font;
        _currentFont = font;
        _currentFontResource = font.ResourceName;
        _currentFontSize = size;
        WriteEscapedName(font.ResourceName);
        JudgeName(font.ResourceName, "Tf");
        _ops.Write(Encoding.ASCII.GetBytes($" {sizeToken} Tf\n"));
        JudgeToken(sizeToken, "Tf");
        return this;
    }

    /// <summary>
    /// Selects an embedded TrueType font by resource name and size.
    /// The resource must already be registered on the page (via <c>RegisterFontRef</c>)
    /// before the content stream is consumed.
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    /// <exception cref="ArgumentException">
    /// <paramref name="resourceName"/> holds the null character (ISO 32000-2, 7.3.5); nothing is written.
    /// A character above U+00FF is written as a Latin-1 byte, the closest one or <c>?</c>: <b>do not pass</b> one, version 3.0 will refuse it.
    /// </exception>
    /// <remarks><b>A null <paramref name="resourceName"/> is refused</b> with
    /// <see cref="ArgumentNullException"/> (a null has no name to write).
    /// <para><b>Under a PDF/A-2 claim the save refuses a name longer than 127 bytes</b> with
    /// <see cref="InvalidOperationException"/>, not this call, because ISO 19005-2, 6.1.13 allows
    /// no longer name and the file would not comply. <b>Do not pass</b> one without a claim.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="resourceName"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a resource name longer than
    /// 127 bytes or a size beyond 3.403 × 10^38 (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas SetFontByName(string resourceName, double size)
    {
        ArgumentNullException.ThrowIfNull(resourceName);
        var sizeToken = N(size);
        Core.NameRules.RefuseNull(resourceName, nameof(resourceName));
        _currentFont = null;
        _currentFontResource = resourceName;
        WriteEscapedName(resourceName);
        JudgeName(resourceName, "Tf");
        _ops.Write(Encoding.ASCII.GetBytes($" {sizeToken} Tf\n"));
        JudgeToken(sizeToken, "Tf");
        return this;
    }

    /// <summary>
    /// Renders a WinAnsiEncoding-encoded string (see <see cref="ShowText"/>) at position
    /// (<paramref name="x"/>, <paramref name="y"/>), offsetting horizontally so that
    /// <paramref name="x"/> is the alignment edge:
    /// left edge for <see cref="TextAlignment.Left"/>, midpoint for <see cref="TextAlignment.Center"/>,
    /// right edge for <see cref="TextAlignment.Right"/>.
    ///
    /// <para>Must be called between <see cref="BeginText"/> and <see cref="EndText"/>.
    /// A Standard-14 font must have been set with <see cref="SetFont"/> first; if only
    /// <see cref="SetFontByName"/> was used (embedded fonts), call
    /// <see cref="ShowGlyphsAligned"/> and supply the measured width instead.</para>
    ///
    /// <para>The width comes from the last <see cref="SetFont"/> call. It does not track a
    /// font restored by <see cref="RestoreState"/>, nor does it include character spacing
    /// (<c>Tc</c>), word spacing (<c>Tw</c>), or horizontal scaling (<c>Tz</c>) set on the canvas.
    /// Alignment is exact only when the drawn text uses that base font with none of those applied.</para>
    /// </summary>
    /// <remarks>
    /// <b>A null <paramref name="text"/> is refused</b> with <see cref="ArgumentNullException"/> (a null has no text to write) when a
    /// measurable font is set.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no measurable font has been set (e.g. only <see cref="SetFontByName"/> was called).
    /// Call <see cref="SetFont"/> first, or use <see cref="ShowGlyphsAligned"/> for embedded fonts.
    /// </exception>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null and a measurable font is set.</exception>
    public PdfCanvas ShowTextAligned(string text, double x, double y, TextAlignment align = TextAlignment.Left)
    {
        if (_currentFont is null)
            throw new InvalidOperationException(
                "No measurable font is set. Call SetFont before ShowTextAligned, " +
                "or use ShowGlyphsAligned (supplying the width from EmbeddedFontHandle.MeasureString) " +
                "for embedded fonts set via SetFontByName.");
        ArgumentNullException.ThrowIfNull(text);

        var w = _currentFont.MeasureString(text, _currentFontSize);
        var xAdjusted = align switch
        {
            TextAlignment.Center => x - w / 2.0,
            TextAlignment.Right => x - w,
            _ => x,
        };

        SetTextMatrix(1, 0, 0, 1, xAdjusted, y);
        return ShowText(text);
    }

    /// <summary>
    /// Renders an embedded-font glyph run at position (<paramref name="x"/>, <paramref name="y"/>),
    /// offsetting horizontally so that <paramref name="x"/> is the alignment edge.
    /// Use this with fonts set via <see cref="SetFontByName"/>; obtain
    /// <paramref name="measuredWidth"/> from <c>EmbeddedFontHandle.MeasureString</c>.
    ///
    /// <para>Must be called between <see cref="BeginText"/> and <see cref="EndText"/>.
    /// The offset uses <paramref name="measuredWidth"/> verbatim, so include the effect of any
    /// character spacing (<c>Tc</c>), word spacing (<c>Tw</c>), or horizontal scaling (<c>Tz</c>)
    /// in that value when those are set on the canvas.</para>
    /// </summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas ShowGlyphsAligned(ReadOnlySpan<ushort> glyphIds, double measuredWidth, double x, double y, TextAlignment align = TextAlignment.Left)
    {
        var xAdjusted = align switch
        {
            TextAlignment.Center => x - measuredWidth / 2.0,
            TextAlignment.Right => x - measuredWidth,
            _ => x,
        };

        SetTextMatrix(1, 0, 0, 1, xAdjusted, y);
        return ShowGlyphs(glyphIds);
    }

    /// <summary>
    /// Emits a hex-encoded glyph-id run using the PDF <c>Tj</c> operator.
    /// Each glyph id is encoded as 2 bytes big-endian (Identity-H CIDFont encoding).
    /// </summary>
    /// <remarks>
    /// Every id is written as given and nothing is refused. Each id 0 is counted in
    /// <see cref="NotdefGlyphs"/> with no character and no font name, under the resource name of
    /// the last font selected on this canvas; it is not counted in
    /// <see cref="TextEncodingWarnings"/>. <c>EmbeddedFontHandle.GetGlyphId</c> returns 0 for a
    /// character the font has no glyph for, so a caller holding the text can find which characters
    /// those are. A PDF/A-2 or PDF/UA-1 file must not reference glyph 0 (ISO 19005-2, 6.2.11.8; ISO
    /// 14289-1, 7.21.8). <b>Do not pass</b> glyph 0 for either claim; the save accepts it, and a
    /// validator then reports the file.
    /// <para>A file with a PDF/A-2 claim holds a shown string over 32,767 bytes as several <c>Tj</c> operators (ISO
    /// 19005-2, 6.1.13), except in content bytes a caller sets (<see cref="Document.PdfPage.ContentBytes"/>).</para>
    /// </remarks>
    public PdfCanvas ShowGlyphs(ReadOnlySpan<ushort> glyphIds)
    {
        WriteGlyphs(glyphIds);
        var zeros = 0;
        foreach (var gid in glyphIds)
            if (gid == 0) zeros++;
        if (zeros > 0) (_notdef ??= new()).Add(null, _currentFontResource, null, zeros);
        return this;
    }

    /// <summary>
    /// Maps <paramref name="text"/> to glyph ids in <paramref name="font"/> and writes the run as
    /// <see cref="ShowGlyphs(System.ReadOnlySpan{ushort})"/> does, but lists each glyph 0 with its
    /// character and the font's name. The bytes written are the same.
    /// </summary>
    internal PdfCanvas ShowEmbeddedText(EmbeddedFontHandle font, string text)
    {
        var gids = new ushort[text.Length];
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var gid = font.GetGlyphId(rune.Value);
            gids[count++] = gid;
            if (gid == 0) (_notdef ??= new()).Add(rune, font.ResourceName, font.PostScriptName);
        }
        WriteGlyphs(gids.AsSpan(0, count));
        return this;
    }

    private void WriteGlyphs(ReadOnlySpan<ushort> glyphIds)
    {
        _ops.WriteByte((byte)'<');
        const int GlyphsInString = PdfALimits.MaxStringBytes / 2;
        for (var i = 0; i < glyphIds.Length; i++)
        {
            var gid = glyphIds[i];
            if (i > 0 && i % GlyphsInString == 0)
                (_splits ??= []).Add(new TextSplit((int)_ops.Position, Hex: true));
            _ops.WriteByte(HexNibble(gid >> 12));
            _ops.WriteByte(HexNibble((gid >> 8) & 0xF));
            _ops.WriteByte(HexNibble((gid >> 4) & 0xF));
            _ops.WriteByte(HexNibble(gid & 0xF));
        }
        _ops.Write("> Tj\n"u8);
    }

    private static byte HexNibble(int v) => (byte)(v < 10 ? '0' + v : 'A' + v - 10);

    /// <summary>Sets the text matrix and text line matrix to [a b c d e f]. Emits <c>Tm</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetTextMatrix(double a, double b, double c, double d, double e, double f)
    { WriteOpAscii($"{N(a)} {N(b)} {N(c)} {N(d)} {N(e)} {N(f)} Tm"); return this; }

    /// <summary>Moves to the start of the next line, offset by (<paramref name="tx"/>, <paramref name="ty"/>) from the current line start. Emits <c>Td</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas MoveTextPosition(double tx, double ty)
    { WriteOpAscii($"{N(tx)} {N(ty)} Td"); return this; }

    /// <summary>Sets the character spacing. Emits <c>Tc</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetCharSpacing(double cs) { WriteOpAscii($"{N(cs)} Tc"); return this; }
    /// <summary>Sets the word spacing. Emits <c>Tw</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetWordSpacing(double ws) { WriteOpAscii($"{N(ws)} Tw"); return this; }
    /// <summary>Sets the text rise (vertical baseline shift). Emits <c>Ts</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetTextRise(double tr) { WriteOpAscii($"{N(tr)} Ts"); return this; }
    /// <summary>Sets the horizontal text scaling as a percentage. Emits <c>Tz</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetHorizScaling(double s) { WriteOpAscii($"{N(s)} Tz"); return this; }
    /// <summary>Sets the text leading (line spacing) used by <see cref="NextLine"/>. Emits <c>TL</c>.</summary>
    /// <inheritdoc cref="MoveTo(double, double)" path="/exception"/>
    public PdfCanvas SetTextLeading(double tl) { WriteOpAscii($"{N(tl)} TL"); return this; }
    /// <summary>Moves to the start of the next text line using the current leading. Emits <c>T*</c>.</summary>
    public PdfCanvas NextLine() { WriteOp("T*"u8); return this; }

    /// <summary>
    /// Renders a string using the standard PDF string operator (Tj), encoded with WinAnsiEncoding,
    /// the encoding <see cref="Fonts.PdfFontResource.BuildDictionary"/> declares for the 12
    /// non-symbolic Standard-14 fonts. Characters outside WinAnsi (code points WinAnsi does not
    /// cover) are written as '?' and reported via <see cref="TextEncodingWarnings"/>; use an
    /// embedded font (<see cref="SetFontByName"/> + <see cref="ShowGlyphs"/>) to render those.
    /// </summary>
    /// <remarks>
    /// U+202F NARROW NO-BREAK SPACE and U+2007 FIGURE SPACE are the exception. WinAnsi has
    /// neither, but it has U+00A0 NO-BREAK SPACE, so they are written as that (byte 0xA0) and
    /// reported nowhere. The fallback is as wide as
    /// U+00A0, which is wider than a real narrow space; a Standard-14 font cannot draw a narrower
    /// one. <see cref="Fonts.Standard14Metrics"/> measures them the same way, so the width measured
    /// for a string is the width drawn.
    /// <para><b>A null <paramref name="text"/> is refused</b> with <see cref="ArgumentNullException"/> (a null has no text to write).</para>
    /// <para>A file with a PDF/A-2 claim holds a shown string over 32,767 bytes as several <c>Tj</c> operators (ISO
    /// 19005-2, 6.1.13), except in content bytes a caller sets (<see cref="Document.PdfPage.ContentBytes"/>).</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public PdfCanvas ShowText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            if (WinAnsiEncoding.TryGetByteWithSpaceFallback(text[i], out var b))
            {
                bytes[i] = b;
                continue;
            }

            bytes[i] = (byte)'?'; // defensible fallback for non-WinAnsi glyphs

            // One warning per Unicode scalar, not per UTF-16 code unit. Reporting a surrogate half
            // as a CodePoint stated something that cannot be true — a surrogate is not a code point.
            //
            // The byte output is deliberately unchanged: still one '?' per code unit, so an astral
            // character still occupies two bytes. Collapsing it to one would alter the width a
            // caller already measured for the string and shift laid-out text.
            if (Rune.TryCreate(text[i], out var scalar))
            {
                _textEncodingWarnings.Add(new TextEncodingWarning(scalar));
            }
            else if (i + 1 < text.Length && Rune.TryCreate(text[i], text[i + 1], out var astral))
            {
                _textEncodingWarnings.Add(new TextEncodingWarning(astral));
                bytes[i + 1] = (byte)'?'; // the low surrogate's own byte, written here since it is skipped
                i++;
            }
            else
            {
                // An unpaired surrogate: not a scalar at all, so it is reported as U+FFFD rather
                // than as a number that no Unicode character has.
                _textEncodingWarnings.Add(new TextEncodingWarning(Rune.ReplacementChar));
            }
        }
        WriteShownString(bytes);
        _ops.Write(" Tj\n"u8);
        return this;
    }

    // ── Marked content (PDF/UA tagging seam) ───────────────────────────────

    /// <summary>
    /// Opens a BDC marked-content sequence with an inline MCID property dict.
    /// Returns the MCID so callers can register a structure element.
    /// When tagging is disabled this can still be called harmlessly.
    /// </summary>
    /// <remarks>
    /// <b>A tag that holds the null character is refused at this call</b> (ISO 32000-2, 7.3.5), and nothing is
    /// written. <b>Under a PDF/A claim a tag longer than 127 bytes is refused by the save</b> (ISO 19005-2, 6.1.13),
    /// not by this call: <see cref="VellumPdf.Document.PdfDocument.Save(System.IO.Stream)"/> throws before it writes anything.
    /// <para><b>Do not pass</b> a character above U+00FF. It is written as a Latin-1 byte, the closest one or <c>?</c>, today, and version 3.0 will refuse it.</para>
    /// <para><b>A null <paramref name="tag"/> is refused</b> with <see cref="ArgumentNullException"/> (a null has no name to write).</para>
    /// <para><b>Do not</b> call this while a sequence with an MCID is open: it is written today, against ISO 32000-2,
    /// 14.7.5.1.1, and version 3.0 will refuse it. <b>Do not</b> call it inside a path either.</para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="tag"/> holds the null character (<c>ParamName</c> <c>tag</c>).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is null.</exception>
    public int BeginMarkedContent(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        Core.NameRules.RefuseNull(tag, nameof(tag));
        _sequences.Reserve();
        var mcid = _mcidCounter++;
        // /<tag> <</MCID mcid>> BDC
        WriteEscapedName(tag, nameof(tag));
        // Recorded after the write, so a tag the write refuses is neither measured here nor kept.
        if (_longestTag is null || tag.Length > _longestTag.Length)
            _longestTag = tag;
        _ops.Write(Encoding.ASCII.GetBytes($" <</MCID {mcid}>> BDC\n"));
        _sequences.Push(contentItem: true);
        return mcid;
    }

    /// <summary>Closes the current marked-content sequence. Emits <c>EMC</c>.</summary>
    public PdfCanvas EndMarkedContent()
    {
        WriteOp("EMC"u8);
        _sequences.Pop();
        return this;
    }

    /// <summary>Opens an /Artifact marked-content sequence (no MCID; not part of the
    /// logical structure). Close it with <see cref="EndMarkedContent"/>. Use for purely
    /// decorative content (rules, table borders/fills) so tagged/PDF-UA output has no
    /// untagged "real" content.</summary>
    public PdfCanvas BeginArtifactMarkedContent()
    {
        _sequences.Reserve();
        WriteOp("/Artifact BMC"u8);
        _sequences.Push(contentItem: false);
        return this;
    }

    // ── XObject ─────────────────────────────────────────────────────────────

    /// <summary>Paints the named XObject (image or form) from the page resources. Emits <c>Do</c>.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="resourceName"/> holds the null character (ISO 32000-2, 7.3.5); nothing is written.
    /// A character above U+00FF is written as a Latin-1 byte, the closest one or <c>?</c>: <b>do not pass</b> one, version 3.0 will refuse it.
    /// </exception>
    /// <remarks><b>A null <paramref name="resourceName"/> is refused</b> with
    /// <see cref="ArgumentNullException"/> (a null has no name to write).
    /// <para><b>Under a PDF/A-2 claim the save refuses a name longer than 127 bytes</b> with
    /// <see cref="InvalidOperationException"/>, not this call, because ISO 19005-2, 6.1.13 allows
    /// no longer name and the file would not comply. <b>Do not pass</b> one without a claim.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="resourceName"/> is null.</exception>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this call,
    /// under a PDF/A-2 claim, for a name longer than
    /// 127 bytes (ISO 19005-2, 6.1.13).</exception>
    public PdfCanvas DoXObject(string resourceName)
    {
        ArgumentNullException.ThrowIfNull(resourceName);
        WriteEscapedName(resourceName);
        JudgeName(resourceName, "Do");
        _ops.Write(" Do\n"u8);
        return this;
    }

    // ── Finalise ────────────────────────────────────────────────────────────

    /// <summary>
    /// Records the fonts used on this page (materialised as shared indirect objects by
    /// <see cref="Document.PdfDocument.Save"/>) and stores the accumulated operator bytes
    /// as the page content. Call it when the page is complete; a later call replaces the content
    /// and the glyph-0 snapshot with the canvas's state at that call.
    /// </summary>
    /// <remarks>
    /// Also stores a snapshot of <see cref="NotdefGlyphs"/> and <see cref="NotdefGlyphsDropped"/>
    /// on the page, which <see cref="VellumPdf.Document.PdfDocument.NotdefGlyphs"/> gathers. The
    /// snapshot replaces whatever an earlier canvas finished on the same page stored, as the
    /// content bytes replace the earlier canvas's bytes. Drawing after <c>Finish</c> is not part of
    /// the snapshot until <c>Finish</c> runs again.
    /// <para>The graphics states and shadings the content names are this canvas's own, as the content is.
    /// Every canvas numbers them from 1. After a canvas has been finished on a page, another canvas drawn
    /// there replaces none of the page's graphics states and shadings until it is finished itself. The names
    /// an unfinished, refused or replaced canvas added stay on the page, and under a PDF/A claim a number over
    /// the limit under one of them still refuses the save.</para>
    /// <para><b>A canvas with a font resource name that is written as the same bytes as a different font
    /// name the page already holds is refused</b> with <see cref="InvalidOperationException"/>, and the
    /// call changes nothing. The page holds the names of every canvas finished on it, replaced content
    /// included, and of the embedded fonts registered for it with
    /// <see cref="Document.PdfDocument.RegisterEmbeddedFontUsage"/>. A character above U+00FF is written
    /// as one Latin-1 byte, the closest one or <c>?</c>, so two such names would be one key of the page's
    /// font dictionary, and ISO 32000-2, 7.3.7 allows a key once. The same name twice is accepted: of two
    /// canvases the font finished last is the one the dictionary holds, and an embedded font of that name
    /// takes its place.</para>
    /// <para><b>Do not pass</b> one name for two different fonts of a page. The file is valid and the text
    /// of both is shown in one of them.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The collision above.</exception>
    public void Finish()
    {
        // Every name is judged before one is added, so a refused call leaves the page as it was.
        foreach (var used in _usedFonts.Keys)
        {
            if (_page.OtherFontNameWrittenAs(used) is { } other)
            {
                // A Layout save drives this call, and its document cannot be saved again (LimitRetryNote says so).
                var after = _page.Owner is null ? " Draw the content on a new PdfCanvas."
                    : _page.Owner.LimitRetryNote ?? " The document can still be saved: draw the content on a new PdfCanvas.";
                throw new InvalidOperationException(
                    $"Finish cannot add this canvas to {_page.Describe()}: the font resource name " +
                    $"{Core.NameRules.PageFontClash(used, other)} Name the PdfFontResource differently. This call changed " +
                    $"nothing.{after}");
            }
        }

        foreach (var (name, font) in _usedFonts)
            _page.RegisterStandard14FontUsage(name, font);
        _page.KeepResourcesOf(_resourceToken, _extGStates, _shadings);
        _page.SetContent(
            _ops.ToArray(), _notdef?.Snapshot(), _longestTag, _extremes, _limits with { Splits = _splits?.ToArray() });
    }

    // ── Private helpers ─────────────────────────────────────────────────────

    // Formats an operand for the content stream. It matches PdfReal on both counts: the shared
    // PdfNumberFormat rule (up to five decimals, #80; a whole value outside the 32-bit range gets
    // ".0", #639) and the refusal of NaN and Infinity, which are not PDF numbers
    // (ISO 32000-2 7.3.3). Every number the canvas writes goes through here, so an invalid token
    // cannot be written whichever caller reaches the canvas (#519). The exception type and the
    // message text are PdfReal's, so the object model and the content stream read alike; the
    // ParamName differs (null here, "value" there).
    private static string N(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v))
            throw new ArgumentException(
                $"PDF does not support NaN or Infinity as a real number value. Got: {v.ToString(CultureInfo.InvariantCulture)}");
        return PdfNumberFormat.FormatReal(v);
    }

    // PDF delimiters that must be #XX-escaped in a name token (ISO 32000-2 §7.3.5).
    // Mirrors PdfName._delimiters so both escaping paths stay in sync.
    private static readonly System.Collections.Generic.HashSet<byte> _nameDelimiters = new()
    {
        (byte)'(', (byte)')', (byte)'<', (byte)'>', (byte)'[', (byte)']',
        (byte)'{', (byte)'}', (byte)'/', (byte)'%'
    };

    /// <summary>
    /// Writes a PDF name token (with leading '/') to the content stream,
    /// applying the same #XX escaping as <see cref="VellumPdf.Core.PdfName.WriteTo"/>.
    /// </summary>
    private void WriteEscapedName(string name, string paramName = "resourceName")
    {
        // ISO 32000-2, 7.3.5: no name holds the null character. Refused here, before a byte is
        // written, so a refused call leaves the content stream as it was.
        Core.NameRules.RefuseNull(name, paramName);
        WriteEscapedName(_ops, name);
    }

    private static void WriteEscapedName(MemoryStream target, string name)
    {
        target.WriteByte((byte)'/');
        foreach (var b in Encoding.Latin1.GetBytes(name))
        {
            if (b == '#' || b < 0x21 || b > 0x7E || _nameDelimiters.Contains(b))
            {
                target.WriteByte((byte)'#');
                target.WriteByte(HexNibble(b >> 4));
                target.WriteByte(HexNibble(b & 0xF));
            }
            else
            {
                target.WriteByte(b);
            }
        }
    }

    private void WriteOp(ReadOnlySpan<byte> op)
    {
        _ops.Write(op);
        _ops.WriteByte((byte)'\n');
    }

    private void WriteOpAscii(string line)
    {
        _ops.Write(Encoding.ASCII.GetBytes(line));
        _ops.WriteByte((byte)'\n');
        if (line.Length >= PdfALimits.ShortestOverLimitToken)
            JudgeLine(line);
    }

    // Reads the numbers of a written operator line. Only a token long enough to exceed the largest
    // real is parsed, so an ordinary line costs one pass over its characters.
    private void JudgeLine(string line)
    {
        var start = 0;
        for (var i = 0; i <= line.Length; i++)
        {
            if (i < line.Length && line[i] is not (' ' or '[' or ']'))
                continue;
            if (i - start >= PdfALimits.ShortestOverLimitToken)
                JudgeToken(line.AsSpan(start, i - start), line[(line.LastIndexOf(' ') + 1)..]);
            start = i + 1;
        }
    }

    private void JudgeToken(ReadOnlySpan<char> token, string op)
    {
        if (_limits.RealOperator is null && token.Length >= PdfALimits.ShortestOverLimitToken
            && PdfALimits.TokenExceeds(token))
        {
            // A token near the end of the double range reads back as infinity, so it is shown as
            // written and shortened.
            var value = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            _limits = _limits with
            {
                Real = double.IsFinite(value) ? PdfALimits.Show(value) : NameRules.Quote(token.ToString()),
                RealOperator = op,
            };
        }
    }

    private void JudgeName(string name, string op)
    {
        // A name is written one byte per char (NameRules.WrittenBytes), so its length is its size.
        if (_limits.Name is null && name.Length > NameRules.MaxPdfABytes)
        {
            _limits = _limits with { Name = name, NameOperator = op };
        }
    }

    private static void WritePdfString(MemoryStream target, byte[] bytes)
    {
        target.WriteByte((byte)'(');
        foreach (var b in bytes)
            WriteEscapedByte(target, b);
        target.WriteByte((byte)')');
    }

    private static void WriteEscapedByte(MemoryStream target, byte b)
    {
        switch (b)
        {
            case (byte)'(': target.WriteByte((byte)'\\'); target.WriteByte((byte)'('); break;
            case (byte)')': target.WriteByte((byte)'\\'); target.WriteByte((byte)')'); break;
            case (byte)'\\': target.WriteByte((byte)'\\'); target.WriteByte((byte)'\\'); break;
            case 0x0A: target.WriteByte((byte)'\\'); target.WriteByte((byte)'n'); break;
            case 0x0D: target.WriteByte((byte)'\\'); target.WriteByte((byte)'r'); break;
            default: target.WriteByte(b); break;
        }
    }

    // WritePdfString for a shown string, noting where one over 32,767 bytes can be divided. A part is an even
    // number of bytes, so that two-byte codes written through ShowText stay whole.
    private void WriteShownString(byte[] bytes)
    {
        const int Part = PdfALimits.MaxStringBytes - 1;
        var divide = bytes.Length > PdfALimits.MaxStringBytes;
        _ops.WriteByte((byte)'(');
        for (var i = 0; i < bytes.Length; i++)
        {
            if (divide && i > 0 && i % Part == 0)
                (_splits ??= []).Add(new TextSplit((int)_ops.Position, Hex: false));
            WriteEscapedByte(_ops, bytes[i]);
        }

        _ops.WriteByte((byte)')');
    }
}
