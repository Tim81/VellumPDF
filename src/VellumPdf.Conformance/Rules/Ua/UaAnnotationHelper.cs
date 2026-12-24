// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// The three exemptions of ISO 14289-1, 7.18.1: the requirements of 7.18 do not apply to an annotation whose hidden flag is
/// set, whose rectangle is outside the crop box, or whose subtype is Popup. Every rule of 7.18 that judges an annotation asks
/// here:
/// <list type="bullet">
///   <item><b>Hidden flag</b>: <c>(F &amp; 2) == 2</c>. An absent <c>/F</c> is 0.</item>
///   <item><b>Outside the crop box</b>: the <c>/Rect</c> shares no area with the page's <c>/CropBox</c>, or its
///     <c>/MediaBox</c> when there is none, both inheritable. A rectangle that only touches the box is outside it, as the
///     save in the Kernel reads it. When the rectangle or the box cannot be read, the annotation is not exempt. The crop box
///     is taken as written, without cutting it to the media box.</item>
///   <item><b>Popup</b>: <c>/Subtype /Popup</c>. veraPDF 1.30.4 does not apply this one
///     (<c>docs/conformance-divergences.md</c>, D11).</item>
/// </list>
/// </summary>
internal static class UaAnnotationHelper
{
    private static readonly PdfName _f = new("F");
    private static readonly PdfName _rect = new("Rect");
    private static readonly PdfName _cropBox = new("CropBox");
    private static readonly PdfName _mediaBox = new("MediaBox");
    private static readonly PdfName _popup = new("Popup");

    // Bit 2 in the annotation flags word (bit position 2, 1-indexed) — the Hidden flag.
    private const int HiddenFlag = 1 << 1; // 0-indexed bit 1 → value 2

    /// <summary>
    /// Returns <see langword="true"/> when the requirements of 7.18 do not apply to the annotation: it is hidden, it is a
    /// Popup, or its <c>/Rect</c> is outside the crop box of <paramref name="page"/>.
    /// </summary>
    public static bool IsExempt(PreflightContext context, PdfDictionary annot, PdfDictionary page)
        => IsHidden(context, annot) || IsPopup(context, annot) || IsOutsideCropBox(context, annot, page);

    private static bool IsPopup(PreflightContext context, PdfDictionary annot)
        => context.Resolve(annot.Get(PdfName.Subtype)) is PdfName subtype && subtype.Value == _popup.Value;

    // ─── Hidden flag ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns <see langword="true"/> when the hidden flag is set. It is the one exemption that needs no page.
    /// </summary>
    public static bool IsHidden(PreflightContext context, PdfDictionary annot)
    {
        var flags = NumericValue(context.Resolve(annot.Get(_f))) ?? 0;
        return (flags & HiddenFlag) != 0;
    }

    // ─── Outside-CropBox ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns <see langword="true"/> when the annotation's <c>/Rect</c> lies entirely outside the
    /// effective crop box of <paramref name="page"/> (the <c>/CropBox</c> if present and
    /// inheritable, else the <c>/MediaBox</c>). If any dimension cannot be resolved the method
    /// returns <see langword="false"/> (conservative: the annotation is NOT considered exempt).
    /// </summary>
    public static bool IsOutsideCropBox(PreflightContext context, PdfDictionary annot, PdfDictionary page)
    {
        // /Rect [x0 y0 x1 y1] — lower-left to upper-right, PDF coordinate space.
        if (!TryGetRect(context, annot.Get(_rect), out var ax0, out var ay0, out var ax1, out var ay1))
            return false;

        // The effective crop box: /CropBox if present (inheritable), else /MediaBox.
        var boxObj = context.ResolveInherited(page, _cropBox) ?? context.ResolveInherited(page, _mediaBox);
        if (!TryGetRect(context, boxObj, out var bx0, out var by0, out var bx1, out var by1))
            return false;

        // Normalise both rects (PDF allows reversed corners).
        var (ax0n, ax1n) = (Math.Min(ax0, ax1), Math.Max(ax0, ax1));
        var (ay0n, ay1n) = (Math.Min(ay0, ay1), Math.Max(ay0, ay1));
        var (bx0n, bx1n) = (Math.Min(bx0, bx1), Math.Max(bx0, bx1));
        var (by0n, by1n) = (Math.Min(by0, by1), Math.Max(by0, by1));

        // The annotation is outside when it does not overlap the box in at least one dimension.
        // "Not intersecting" means: right of box, left of box, above box, or below box.
        return ax1n <= bx0n  // annotation entirely to the left
            || ax0n >= bx1n  // annotation entirely to the right
            || ay1n <= by0n  // annotation entirely below
            || ay0n >= by1n; // annotation entirely above
    }

    // ─── Helpers ────────────────────────────────────────────────────────────────────────────────

    private static bool TryGetRect(
        PreflightContext context, PdfObject? obj,
        out double x0, out double y0, out double x1, out double y1)
    {
        x0 = y0 = x1 = y1 = 0;
        if (context.Resolve(obj) is not PdfArray { Count: >= 4 } arr)
            return false;
        var v0 = DoubleValue(context.Resolve(arr[0]));
        var v1 = DoubleValue(context.Resolve(arr[1]));
        var v2 = DoubleValue(context.Resolve(arr[2]));
        var v3 = DoubleValue(context.Resolve(arr[3]));
        if (v0 is null || v1 is null || v2 is null || v3 is null)
            return false;
        x0 = v0.Value; y0 = v1.Value; x1 = v2.Value; y1 = v3.Value;
        return true;
    }

    private static double? DoubleValue(PdfObject? obj) => obj switch
    {
        PdfInteger i => (double)i.Value,
        PdfReal r => r.Value,
        _ => null,
    };

    private static long? NumericValue(PdfObject? obj) => obj switch
    {
        PdfInteger i => i.Value,
        PdfReal r => (long)r.Value,
        _ => null,
    };
}
