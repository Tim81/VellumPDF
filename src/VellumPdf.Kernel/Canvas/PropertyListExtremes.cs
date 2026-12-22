// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>
/// The largest property-list values a canvas wrote, which a PDF/A-2 save judges (ISO 19005-2, 6.1.13).
/// </summary>
/// <param name="StringBytes">The longest <c>Lang</c> or <c>ActualText</c> string, in bytes before escaping.</param>
/// <param name="StringParameter">The parameter that string came from.</param>
/// <param name="StringPreview">That string cut for a message, for <c>lang</c> only.</param>
/// <param name="BBoxMagnitude">The largest magnitude of a written <c>BBox</c> number.</param>
internal readonly record struct PropertyListExtremes(
    int StringBytes, string? StringParameter, string? StringPreview, double BBoxMagnitude)
{
    internal const int MaxPdfAStringBytes = 32767;

    internal const double MaxPdfAReal = 3.403e38;
}
