// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Samples.Manual;

/// <summary>One item of a list in the inline markup, with the items nested under it.</summary>
/// <param name="Text">The text of the item.</param>
/// <param name="Children">The nested items, which can hold nested items of their own.</param>
public sealed record Item(string Text, params Item[] Children)
{
    /// <summary>An item without nested items.</summary>
    /// <param name="text">The text of the item.</param>
    public static implicit operator Item(string text) => new(text);
}
