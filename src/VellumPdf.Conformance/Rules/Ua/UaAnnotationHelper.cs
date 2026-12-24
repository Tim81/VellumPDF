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
///   <item><b>Outside the crop box</b>: the <c>/Rect</c> lies outside the page's <c>/CropBox</c>, or its
///     <c>/MediaBox</c> when there is none (both inheritable), or only touches its edge, as the save in the Kernel reads it. When the rectangle or the box cannot be read, the annotation is not exempt. The crop box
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
    /// Popup, or its <c>/Rect</c> is outside <paramref name="cropBox"/>.
    /// </summary>
    public static bool IsExempt(PreflightContext context, PdfDictionary annot, PageCropBox cropBox)
        => IsHidden(context, annot) || IsPopup(context, annot) || IsOutsideCropBox(context, annot, cropBox);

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
    /// Returns <see langword="true"/> when the annotation's <c>/Rect</c> lies outside <paramref name="cropBox"/> or only
    /// touches its edge. If the rectangle or the box cannot be read the method returns <see langword="false"/> (conservative:
    /// the annotation is NOT considered exempt).
    /// </summary>
    public static bool IsOutsideCropBox(PreflightContext context, PdfDictionary annot, PageCropBox cropBox)
    {
        // /Rect [x0 y0 x1 y1] — lower-left to upper-right, PDF coordinate space.
        if (!TryGetRect(context, annot.Get(_rect), out var ax0, out var ay0, out var ax1, out var ay1))
            return false;
        if (cropBox.Box is not { } box)
            return false;

        // PDF allows reversed corners.
        var (ax0n, ax1n) = (Math.Min(ax0, ax1), Math.Max(ax0, ax1));
        var (ay0n, ay1n) = (Math.Min(ay0, ay1), Math.Max(ay0, ay1));

        return ax1n <= box.Left  // annotation entirely to the left
            || ax0n >= box.Right  // annotation entirely to the right
            || ay1n <= box.Bottom  // annotation entirely below
            || ay0n >= box.Top; // annotation entirely above
    }

    /// <summary>
    /// The crop box of one page: its <c>/CropBox</c>, else its <c>/MediaBox</c>. It is read when an annotation first asks for
    /// it, and kept for the others on the page.
    /// </summary>
    public sealed class PageCropBox(PreflightContext context, PdfDictionary page)
    {
        private bool _read;
        private (double Left, double Bottom, double Right, double Top)? _box;

        /// <summary>The box with its corners in order, or <see langword="null"/> when it cannot be read.</summary>
        public (double Left, double Bottom, double Right, double Top)? Box
        {
            get
            {
                if (!_read)
                {
                    var entry = context.ResolveInherited(page, _cropBox) ?? context.ResolveInherited(page, _mediaBox);
                    if (TryGetRect(context, entry, out var x0, out var y0, out var x1, out var y1))
                        _box = (Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1));
                    _read = true;
                }

                return _box;
            }
        }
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
