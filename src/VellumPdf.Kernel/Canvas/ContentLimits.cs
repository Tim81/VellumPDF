// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Canvas;

/// <summary>
/// What a canvas wrote into its content stream that a PDF/A-2 save judges (ISO 19005-2, 6.1.13),
/// beside <see cref="PropertyListExtremes"/>.
/// </summary>
/// <param name="Real">The first number written beyond the largest real, as a message shows it, or
/// null.</param>
/// <param name="RealOperator">The operator that holds it.</param>
/// <param name="QDepth">The deepest nesting of <c>q</c>.</param>
/// <param name="Name">The first name written that is longer than 127 bytes, or null.</param>
/// <param name="NameOperator">The operator that holds it.</param>
internal readonly record struct ContentLimits(
    string? Real, string? RealOperator, int QDepth, string? Name, string? NameOperator);
