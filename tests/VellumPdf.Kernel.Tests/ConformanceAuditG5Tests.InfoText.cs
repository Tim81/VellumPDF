// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Xml.Linq;
using VellumPdf.Document;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

// #747: the text of an Info entry and of the XMP property Table 7 of ISO 19005-2, 6.6.3 pairs it with.
public sealed partial class ConformanceAuditG5Tests
{
    // What the caller sets, the Info entry under PDF/A, and the text of the XMP property.
    private static readonly (string Given, string Info, string Xmp)[] _infoTexts =
    [
        ("plain", "plain", "plain"),
        ("a\rb", "a\rb", "a\rb"),
        ("a\r\nb\rc", "a\r\nb\rc", "a\r\nb\rc"),
        ("a\nb\tc", "a\nb\tc", "a\nb\tc"),
        ("a\u0085b\u2028c", "a\u0085b\u2028c", "a\u0085b\u2028c"),
        ("a\U0001F600b", "a\U0001F600b", "a\U0001F600b"),
        ("a&#xD;b", "a&#xD;b", "a&#xD;b"),
        ("a\u0000b\u0001c\u0008d\u000Be\u000Cf\u000Eg\u001Fh", "abcdefgh", "abcdefgh"),
        ("a\uFFFEb\uFFFFc", "abc", "abc"),
        ("a\uD800b", "a\uFFFDb", "a\uFFFDb"),
        ("\uD800\u0001\uDC00", "\uFFFD\uFFFD", "\uFFFD\uFFFD"),
        ("\u0001", "", ""),

        // A language escape (ISO 32000-1, 7.9.2.2), a code of two bytes in one code unit: U+656E is "en",
        // U+6E6C "nl", U+5553 "US". At the start, in the middle, at the end.
        ("\u001B\u656E\u001BTitle", "\u001B\u656E\u001BTitle", "Title"),
        ("Ti\u001B\u6E6C\u001Btle", "Ti\u001B\u6E6C\u001Btle", "Title"),
        ("Title\u001B\u656E\u001B", "Title\u001B\u656E\u001B", "Title"),
        // With a country, two in a row, only an escape, and one between two lone surrogates.
        ("\u001B\u656E\u5553\u001BTitle", "\u001B\u656E\u5553\u001BTitle", "Title"),
        ("\u001B\u656E\u001B\u001B\u6E6C\u001BTitel", "\u001B\u656E\u001B\u001B\u6E6C\u001BTitel", "Titel"),
        ("\u001B\u656E\u001B", "\u001B\u656E\u001B", ""),
        ("\uD800\u001B\u656E\u001B\uDC00", "\uFFFD\u001B\u656E\u001B\uFFFD", "\uFFFD\uFFFD"),
        // Not an escape, so each U+001B is a stray control code: one code unit a letter, a byte that is no
        // letter ('1' in U+6531, 0x01 in U+0165), unfinished, three codes, and U+001B alone.
        ("\u001Ben\u001BTitle", "enTitle", "enTitle"),
        ("\u001B\u6531\u001BTitle", "\u6531Title", "\u6531Title"),
        ("\u001B\u0165\u001BTitle", "\u0165Title", "\u0165Title"),
        ("\u001B\u656ETitle", "\u656ETitle", "\u656ETitle"),
        ("\u001B\u656E\u5553\u5553\u001BTitle", "\u656E\u5553\u5553Title", "\u656E\u5553\u5553Title"),
        ("a\u001Bb", "ab", "ab"),
        ("\u001B\u001B", "", ""),
    ];

    private static (string Key, XName Property)[] InfoPairs =>
    [
        ("Title", Dc + "title"),
        ("Author", Dc + "creator"),
        ("Subject", Dc + "description"),
        ("Keywords", PdfNs + "Keywords"),
        ("Creator", Xmp + "CreatorTool"),
        ("Producer", PdfNs + "Producer"),
    ];

    private static PdfDocument DocumentWithEveryInfoText(PdfConformance claim, string value)
    {
        var doc = new PdfDocument { Conformance = claim, Timestamp = Pinned, DocumentId = PinnedId, Language = "en" };
        doc.Info.Title = value;
        doc.Info.Author = value;
        doc.Info.Subject = value;
        doc.Info.Keywords = value;
        doc.Info.Creator = value;
        doc.Info.Producer = value;
        doc.AddPage();
        return doc;
    }

    private static Scan.Parsed SaveWithEveryInfoText(PdfConformance claim, string value)
    {
        using var doc = DocumentWithEveryInfoText(claim, value);
        return Scan.Parse(Save(doc));
    }

    // Null where the packet has no such property.
    private static string? XmpText(Scan.Parsed p, XName property)
    {
        var element = Description(p.MetadataXml).Element(property);
        return element?.Descendants(Rdf + "li").SingleOrDefault()?.Value ?? element?.Value;
    }

    private static string? InfoText(Scan.Parsed p, string key) => p.Info![key] is Scan.PStr s ? Decode(s) : null;

    private static string Shown(string? text) =>
        text is null ? "none" : string.Concat(text.Select(c => c is > ' ' and < '\u007F' ? c.ToString() : $"<{(int)c:X4}>"));

    private static void CheckEveryPair(List<string> failures, Scan.Parsed p, string given, string? info, string xmp)
    {
        foreach (var (key, property) in InfoPairs)
        {
            var actualInfo = InfoText(p, key);
            var actualXmp = XmpText(p, property);
            if (actualInfo != info)
                failures.Add($"{Shown(given)} {key}: Info {Shown(actualInfo)}, expected {Shown(info)}");
            if (actualXmp != xmp)
                failures.Add($"{Shown(given)} {key}: XMP {Shown(actualXmp)}, expected {Shown(xmp)}");
        }
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    public void Iso19005_2_6_6_3_UnderPdfAEveryInfoEntryAndItsXmpPropertyHoldTheSameText(PdfConformance claim)
    {
        var failures = new List<string>();
        foreach (var (given, info, xmp) in _infoTexts)
            CheckEveryPair(failures, SaveWithEveryInfoText(claim, given), given, info, xmp);

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void WithoutAPdfAClaimTheInfoEntryKeepsWhatXmlCannotCarry(PdfConformance claim)
    {
        var failures = new List<string>();
        foreach (var (given, _, xmp) in _infoTexts)
        {
            // As given, but a lone surrogate is U+FFFD under every claim (7.9.2.2.1): what the encoder does.
            var kept = Encoding.BigEndianUnicode.GetString(Encoding.BigEndianUnicode.GetBytes(given));
            CheckEveryPair(failures, SaveWithEveryInfoText(claim, given), given, kept, xmp);
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    public void AnEmptyStringKeepsAnEmptyInfoEntryAndNoXmpPropertyButTheProducer(PdfConformance claim)
    {
        var p = SaveWithEveryInfoText(claim, "");
        foreach (var (key, property) in InfoPairs)
        {
            Assert.Equal("", InfoText(p, key));
            Assert.Equal(key == "Producer" ? "" : null, XmpText(p, property));
        }
    }

    [Fact]
    public void TheSaveForSigningWritesTheSameInfoAndXmpText()
    {
        const string given = "\u001B\u656E\u001Ba\u0001\rb";
        using var doc = DocumentWithEveryInfoText(PdfConformance.PdfA2b, given);
        var p = Scan.Parse(doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned }));

        var failures = new List<string>();
        CheckEveryPair(failures, p, given, "\u001B\u656E\u001Ba\rb", "a\rb");
        Assert.Empty(failures);
    }

    [Fact]
    public void ACarriageReturnIsWrittenToTheXmpPacketAsACharacterReference()
    {
        var packet = Packet(SaveWithEveryInfoText(PdfConformance.PdfA2b, "a\rb"));

        Assert.Contains("a&#xD;b", packet);
        Assert.DoesNotContain('\r', packet);
    }
}
