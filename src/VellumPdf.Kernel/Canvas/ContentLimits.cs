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
/// <param name="Splits">Where a shown string over 32,767 bytes is divided in two or more for a
/// claimed file, or null.</param>
internal readonly record struct ContentLimits(
    string? Real, string? RealOperator, int QDepth, string? Name, string? NameOperator,
    IReadOnlyList<TextSplit>? Splits = null);

/// <summary>A place in the content bytes where one <c>Tj</c> ends and the next begins.</summary>
/// <param name="Offset">The offset in the content bytes, inside the string operand.</param>
/// <param name="Hex">Whether the operand is a hex string.</param>
internal readonly record struct TextSplit(int Offset, bool Hex);
