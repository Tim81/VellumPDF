// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules;

namespace VellumPdf.Conformance.Tests;

/// <summary>When two PDF text strings stand for the same text (#919). The bytes are written as hex.</summary>
public sealed class TextStringKeyTests
{
    [Theory]
    // "Ab" in the three encodings.
    [InlineData("4162", "FEFF00410062")]
    [InlineData("4162", "EFBBBF4162")]
    [InlineData("FEFF00410062", "EFBBBF4162")]
    // Damaged strings of the same bytes: UTF-16BE of an odd length, UTF-8 that is not well formed.
    [InlineData("FEFF004100", "FEFF004100")]
    [InlineData("EFBBBFFF", "EFBBBFFF")]
    // No text, four ways.
    [InlineData("", "FEFF")]
    [InlineData("", "EFBBBF")]
    // Where PDFDocEncoding differs from Latin-1: bullet, breve, Euro.
    [InlineData("80", "FEFF2022")]
    [InlineData("18", "FEFF02D8")]
    [InlineData("A0", "EFBBBFE282AC")]
    // A letter Latin-1 and PDFDocEncoding share.
    [InlineData("E9", "FEFF00E9")]
    // Outside the basic plane.
    [InlineData("FEFFD83DDE00", "EFBBBFF09F9880")]
    // The same bytes with a language escape sequence.
    [InlineData("FEFF001B656E001B0041", "FEFF001B656E001B0041")]
    public void SameText(string first, string second) => Assert.Equal(Key(first), Key(second));

    [Theory]
    [InlineData("4162", "4163")]
    [InlineData("4162", "FEFF00410063")]
    [InlineData("4162", "EFBBBF4163")]
    // A byte of PDFDocEncoding is not the Latin-1 character of the same value.
    [InlineData("80", "FEFF0080")]
    [InlineData("A0", "FEFF00A0")]
    // No normalization.
    [InlineData("E9", "FEFF00650301")]
    // A UTF-16LE mark is no mark: the bytes are PDFDocEncoding.
    [InlineData("41", "FFFE4100")]
    // Damaged strings are equal only to the same bytes.
    [InlineData("FEFF0041", "FEFF004100")]
    [InlineData("FEFFD800", "FEFFD801")]
    [InlineData("EFBBBFFF", "EFBBBFFE")]
    [InlineData("EFBBBFFF", "EFBBBFEFBFBD")]
    // A language escape sequence, "en" and "enUS", is counted as part of the text.
    [InlineData("41", "FEFF001B656E001B0041")]
    [InlineData("41", "FEFF001B656E5553001B0041")]
    [InlineData("41", "EFBBBF1B656E1B41")]
    [InlineData("FEFF001B656E001B0041", "FEFF001B6465001B0041")]
    public void DifferentText(string first, string second) => Assert.NotEqual(Key(first), Key(second));

    private static string Key(string hex) => TextString.ComparisonKey(Convert.FromHexString(hex));
}
