// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;

namespace VellumPdf.Core;

/// <summary>
/// The implementation limits of ISO 19005-2, 6.1.13 that a save judges under a PDF/A claim, and the
/// wording of the refusals. The name limit is <see cref="NameRules.MaxPdfABytes"/>.
/// </summary>
internal static class PdfALimits
{
    internal const double MaxReal = 3.403e38;

    internal const int MinPageSide = 3;

    internal const int MaxPageSide = 14400;

    internal const int MaxQDepth = 28;

    internal const int MaxStringBytes = 32767;

    /// <summary>The length of the shortest written number token that can exceed
    /// <see cref="MaxReal"/>.</summary>
    internal const int ShortestOverLimitToken = 39;

    internal static bool Applies(PdfConformance claim) =>
        claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;

    /// <summary>
    /// Whether the number written for <paramref name="value"/> exceeds the largest real. The
    /// written token is judged, not the double. A value that is not finite answers false: it is
    /// refused elsewhere.
    /// </summary>
    internal static bool RealExceeds(double value, bool appearance = false)
    {
        if (!double.IsFinite(value) || Math.Abs(value) < 3.4e38)
            return false;
        var token = appearance ? PdfNumberFormat.FormatAppearance(value) : PdfNumberFormat.FormatReal(value);
        return TokenExceeds(token);
    }

    internal static bool TokenExceeds(ReadOnlySpan<char> token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        && Math.Abs(value) > MaxReal;

    /// <summary>A number as a message shows it, culture-invariant.</summary>
    internal static string Show(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// The refusal of one value: what and how large, the claim and the limit it breaks, that the
    /// file would not comply, and what to do.
    /// </summary>
    internal static InvalidOperationException Refusal(
        PdfConformance claim, string what, string allows, string remedy, string? retryNote) =>
        new(Message(claim, what, allows, remedy, retryNote));

    /// <summary>The text of <see cref="Refusal"/>, for a refusal of another exception
    /// type.</summary>
    internal static string Message(
        PdfConformance claim, string what, string allows, string remedy, string? retryNote) =>
        $"{what} The document claims {ClaimName(claim)}, and ISO 19005-2, 6.1.13 allows {allows}, so the saved " +
        $"file would not comply. {remedy}, or set Conformance to None.{retryNote}";

    /// <summary>A PDF/A-2 claim as a message names it.</summary>
    internal static string ClaimName(PdfConformance claim) => claim switch
    {
        PdfConformance.PdfA2b => "PDF/A-2b",
        PdfConformance.PdfA2u => "PDF/A-2u",
        _ => "PDF/A-2a",
    };
}
