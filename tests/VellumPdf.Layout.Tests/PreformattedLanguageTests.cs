// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The language of a preformatted block (#759): <c>/Lang</c> on its <c>P</c> (ISO 32000-1,
/// 14.9.2.3), and the refusal of a value that is not a language tag (ISO 32000-2:2020, 14.9.2.2).
/// </summary>
public sealed class PreformattedLanguageTests
{
    // Every structure element as its type, followed by ":tag" when it has a /Lang, sorted.
    private static List<string> Elements(byte[] pdf)
    {
        var found = new List<string>();
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"\d+ 0 obj\n(?<body>.*?)\nendobj", RegexOptions.Singleline))
        {
            var body = m.Groups["body"].Value;
            if (!Regex.IsMatch(body, @"/Type /StructElem\b")) continue;
            var type = Regex.Match(body, @"/S /(\w+)").Groups[1].Value;
            var lang = Regex.Match(body, @"/Lang \((?<v>[^)]*)\)");
            found.Add(lang.Success ? type + ":" + Decode(Encoding.Latin1.GetBytes(lang.Groups["v"].Value)) : type);
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static string Decode(byte[] bytes) =>
        bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.Latin1.GetString(bytes);

    private static Document Doc(PdfConformance claim = PdfConformance.None, bool tagged = true)
    {
        var doc = new Document { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "t";
        if (tagged)
            doc.Tagged = true;
        return doc;
    }

    private static byte[] Block(string? language, PdfConformance claim = PdfConformance.None, int lines = 1)
    {
        using var doc = Doc(claim);
        var text = string.Join('\n', Enumerable.Range(1, lines).Select(i => $"line {i}"));
        doc.Add(new Preformatted(text, MonoStyle(doc)) { Language = language });
        return Save(doc);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ALanguage_isWrittenOnTheBlocksElement(PdfConformance claim) =>
        Assert.Equal(["Document", "P:de"], Elements(Block("de", claim)));

    [Fact]
    public void ABlockOverThreePages_hasOneElementWithOneLanguage()
    {
        var pdf = Block("de", lines: 150);

        Assert.Equal(3, PageContents(pdf).Count);
        Assert.Equal(["Document", "P:de"], Elements(pdf));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoLanguage_writesNone(string? language)
    {
        var pdf = Block(language);

        Assert.Equal(["Document", "P"], Elements(pdf));
        Assert.Equal(PageContents(Block(null)), PageContents(pdf));
    }

    [Fact]
    public void AnUntaggedDocument_writesNoLanguageForTheBlock()
    {
        using var doc = new Document();
        doc.Add(new Preformatted("code") { Language = "de" });

        Assert.DoesNotContain("/Lang", Encoding.Latin1.GetString(Save(doc)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zxx")]
    [InlineData("nl-NL")]
    [InlineData("zh-Hant-TW")]
    [InlineData("i-klingon")]
    [InlineData("x-private")]
    public void AWellFormedTag_isKeptAndWritten(string language)
    {
        Assert.Equal(language, new Preformatted("code") { Language = language }.Language);
        Assert.Equal(["Document", "P:" + language], Elements(Block(language)));
    }

    [Fact]
    public void ATagWithWhiteSpaceRoundIt_isKeptAsGivenAndWrittenTrimmed()
    {
        Assert.Equal(" nl-NL ", new Preformatted("code") { Language = " nl-NL " }.Language);
        Assert.Equal(["Document", "P:nl-NL"], Elements(Block(" nl-NL ")));
    }

    [Theory]
    [InlineData("en_US")]
    [InlineData("en-")]
    [InlineData("en-1")]
    [InlineData("e")]
    [InlineData("not a tag")]
    [InlineData("en-é")]
    public void AValueThatIsNotATag_isRefused(string language)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Preformatted("code") { Language = language });

        Assert.Equal("Language", ex.ParamName);
        Assert.Contains($"\"{language}\"", ex.Message, StringComparison.Ordinal);
        Assert.Contains("RFC 5646, section 2.1", ex.Message, StringComparison.Ordinal);
        Assert.Contains("ISO 32000-2:2020, 14.9.2.2", ex.Message, StringComparison.Ordinal);
        Assert.Contains("\"nl-NL\"", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongValue_isCutInTheMessage()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Preformatted("code") { Language = new string('a', 500) });

        Assert.Contains(new string('a', 40) + "...\"", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('a', 41), ex.Message, StringComparison.Ordinal);
    }
}
