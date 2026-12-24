// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// <see cref="Preformatted.IsCode"/> (#663): a <c>Code</c> under the block's <c>P</c> (ISO 32000-1,
/// 14.8.4.4, Table 338).
/// </summary>
public sealed class PreformattedCodeTests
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

    private static byte[] Block(bool isCode, PdfConformance claim = PdfConformance.None, bool tagged = true, int lines = 1, string? language = null)
    {
        using var doc = new Document { Conformance = claim, Language = "en-US" };
        doc.Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        doc.DocumentId = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        doc.Info.Title = "t";
        if (tagged)
            doc.Tagged = true;
        var text = string.Join('\n', Enumerable.Range(1, lines).Select(i => $"line {i}"));
        doc.Add(new Preformatted(text, MonoStyle(doc)) { IsCode = isCode, Language = language });
        return Save(doc);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ABlockOfCode_isAPHoldingACode_andItsSequenceIsTaggedCode(PdfConformance claim)
    {
        var pdf = Block(isCode: true, claim);

        Assert.Equal(["Code", "Document", "P"], Elements(pdf));
        Assert.StartsWith("/Code <</MCID 0>> BDC\n", Assert.Single(PageContents(pdf)), StringComparison.Ordinal);
    }

    [Fact]
    public void ABlockOverThreePages_hasOnePAndOneCode()
    {
        var pdf = Block(isCode: true, lines: 150);

        var pages = PageContents(pdf);
        Assert.Equal(3, pages.Count);
        Assert.All(pages, p => Assert.StartsWith("/Code <</MCID 0>> BDC\n", p, StringComparison.Ordinal));
        Assert.Equal(["Code", "Document", "P"], Elements(pdf));
    }

    [Fact]
    public void ABlockNotMarkedAsCode_isAP()
    {
        var pdf = Block(isCode: false);

        Assert.Equal(["Document", "P"], Elements(pdf));
        Assert.StartsWith("/P <</MCID 0>> BDC\n", Assert.Single(PageContents(pdf)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheDrawnPageIsTheSame_butForTheTagOfTheSequence()
    {
        var code = Assert.Single(PageContents(Block(isCode: true)));
        var plain = Assert.Single(PageContents(Block(isCode: false)));

        Assert.Equal(plain, code.Replace("/Code <<", "/P <<", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUntaggedDocument_isNotChanged()
    {
        var code = Block(isCode: true, tagged: false, lines: 70);
        var plain = Block(isCode: false, tagged: false, lines: 70);

        Assert.Equal(PlacementLoopSupport.Normalise(plain), PlacementLoopSupport.Normalise(code));
        Assert.Empty(Elements(code));
    }

    [Fact]
    public void TheLanguage_staysOnTheP() =>
        Assert.Equal(["Code", "Document", "P:de"], Elements(Block(isCode: true, language: "de")));
}
