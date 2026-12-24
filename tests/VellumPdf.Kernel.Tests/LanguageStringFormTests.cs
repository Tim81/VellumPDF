// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Reader;
using VellumPdf.Signing;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The string form of <c>/Lang</c> in the catalog and on a structure element (#844): a value made only of U+0020 to
/// U+007E is its own bytes, and any other is UTF-16BE behind FE FF. The expected bytes are written out by hand.
/// </summary>
public sealed class LanguageStringFormTests
{
    public static TheoryData<string, string> Forms => new()
    {
        { "en", "(en)" },
        { "nl-NL", "(nl-NL)" },
        { " en ", "(en)" },
        { "a(b)c\\d", "(a\\(b\\)c\\\\d)" },
        // Neither is a language tag. They are the two ends of the range.
        { "a b~", "(a b~)" },
        { "a\u007F", "(\u00FE\u00FF\0a\0\u007F)" },
        { "a\tb", "(\u00FE\u00FF\0a\0\t\0b)" },
        { "n\u00E9", "(\u00FE\u00FF\0n\0\u00E9)" },
    };

    [Theory]
    [MemberData(nameof(Forms))]
    public void Save_WritesTheCatalogLanguageInItsForm(string language, string expected)
    {
        using var document = NewDocument();
        document.Language = language;

        var output = Save(document);

        AssertOneLanguage(output, expected);
        Assert.Equal(language.Trim(), CatalogLanguage(output));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void PrepareForSigning_WritesTheCatalogLanguageInItsForm(string language, string expected)
    {
        using var document = NewDocument();
        document.Language = language;

        var output = document.PrepareForSigning(new SignaturePlaceholderOptions());

        AssertOneLanguage(output, expected);
        Assert.Equal(language.Trim(), CatalogLanguage(output));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void Save_WritesAStructureElementLanguageInItsForm(string language, string expected)
    {
        using var document = NewDocument();
        document.Tagged = true;
        var page = document.Pages[0];
        document.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 0, Language = language });

        AssertOneLanguage(Save(document), expected);
    }

    // A file written before #844 holds the value behind a byte order mark. The plain literal of 12 letters and the
    // hex string of FE FF "en" are both 14 bytes, so the swap leaves every offset as it was.
    [Fact]
    public void Reader_GivesTheSameLanguageForBothForms()
    {
        using var document = NewDocument();
        document.Language = "en";
        using var placeholder = NewDocument();
        placeholder.Language = "abcdefghijkl";
        var written = Encoding.Latin1.GetString(Save(placeholder));
        Assert.Contains("/Lang (abcdefghijkl)", written, StringComparison.Ordinal);
        var marked = Encoding.Latin1.GetBytes(written.Replace("(abcdefghijkl)", "<FEFF0065006E>"));

        Assert.Equal("en", CatalogLanguage(Save(document)));
        Assert.Equal("en", CatalogLanguage(marked));
    }

    private static PdfDocument NewDocument()
    {
        var document = new PdfDocument();
        document.AddPage();
        return document;
    }

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static void AssertOneLanguage(byte[] pdf, string expected)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var at = text.IndexOf("/Lang ", StringComparison.Ordinal);
        Assert.True(at >= 0, "no /Lang");
        Assert.Equal(at, text.LastIndexOf("/Lang ", StringComparison.Ordinal));
        Assert.StartsWith("/Lang " + expected + "\n", text[at..], StringComparison.Ordinal);
    }

    private static string CatalogLanguage(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        var bytes = reader.Catalog.Get(new PdfName("Lang")) switch
        {
            PdfLiteralString literal => literal.Bytes.ToArray(),
            PdfHexString hex => hex.Bytes.ToArray(),
            var other => throw new InvalidOperationException($"/Lang is {other}"),
        };
        return bytes is [0xFE, 0xFF, ..]
            ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2)
            : Encoding.Latin1.GetString(bytes);
    }
}
