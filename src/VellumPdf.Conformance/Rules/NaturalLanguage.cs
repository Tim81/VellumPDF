// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules;

/// <summary>What one place says about the natural language (ISO 32000-1, 14.9.2).</summary>
internal enum LangState
{
    /// <summary>No entry, or the null object: a place further out is asked (7.3.9).</summary>
    Absent,

    /// <summary>An entry that names no language: the empty string, which says the language is
    /// unknown (14.9.2.2), or a value that is no string. Where the entry counts, no place further
    /// out is asked.</summary>
    Unknown,

    /// <summary>An entry with text.</summary>
    Given,
}

/// <summary>Reads a <c>/Lang</c> entry for the PDF/UA-1 rules that ask for a language.</summary>
internal static class NaturalLanguage
{
    private static readonly PdfName _lang = new("Lang");

    internal static LangState Of(PreflightContext context, PdfDictionary dict) =>
        context.Resolve(dict.Get(_lang)) is null or PdfNull ? LangState.Absent
        : TextEntry.HasText(context, dict, _lang) ? LangState.Given
        : LangState.Unknown;

    // The value of an inline property list as ContentStreamUsage decodes it: a UTF-16 byte order
    // mark is gone already, a UTF-8 one arrives as its three bytes.
    internal static LangState Of(string? value) => value switch
    {
        null => LangState.Absent,
        "" or "\u00EF\u00BB\u00BF" => LangState.Unknown,
        _ => LangState.Given,
    };
}
