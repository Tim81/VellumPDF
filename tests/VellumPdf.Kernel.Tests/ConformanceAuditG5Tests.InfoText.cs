// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Xml.Linq;
using VellumPdf.Document;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

// #747: the text of an Info entry and of the XMP property Table 7 of ISO 19005-2, 6.6.3 pairs it with.
public sealed partial class ConformanceAuditG5Tests
{
    // What the caller sets, and what XML 1.0 can carry of it.
    private static readonly (string Given, string Carried)[] _infoTexts =
    [
        ("plain", "plain"),
        ("a\rb", "a\rb"),
        ("a\r\nb\rc", "a\r\nb\rc"),
        ("a\nb\tc", "a\nb\tc"),
        ("a\u0085b\u2028c", "a\u0085b\u2028c"),
        ("a\U0001F600b", "a\U0001F600b"),
        ("a&#xD;b", "a&#xD;b"),
        ("a\u0000b\u0001c\u0008d\u000Be\u000Cf\u000Eg\u001Fh", "abcdefgh"),
        ("\u001Ben\u001BTitle", "enTitle"),
        ("a\uFFFEb\uFFFFc", "abc"),
        ("a\uD800b", "a\uFFFDb"),
        ("\uD800\u0001\uDC00", "\uFFFD\uFFFD"),
        ("\u0001", ""),
    ];

    private static readonly (string Key, XName Property)[] _infoPairs =
    [
        ("Title", Dc + "title"),
        ("Author", Dc + "creator"),
        ("Subject", Dc + "description"),
        ("Keywords", PdfNs + "Keywords"),
        ("Creator", Xmp + "CreatorTool"),
        ("Producer", PdfNs + "Producer"),
    ];

    private static Scan.Parsed SaveWithEveryInfoText(PdfConformance claim, string value)
    {
        using var doc = new PdfDocument { Conformance = claim, Timestamp = Pinned, DocumentId = PinnedId, Language = "en" };
        doc.Info.Title = value;
        doc.Info.Author = value;
        doc.Info.Subject = value;
        doc.Info.Keywords = value;
        doc.Info.Creator = value;
        doc.Info.Producer = value;
        doc.AddPage();
        return Scan.Parse(Save(doc));
    }

    private static string XmpText(Scan.Parsed p, XName property)
    {
        var element = Description(p.MetadataXml).Element(property)!;
        return element.Descendants(Rdf + "li").SingleOrDefault()?.Value ?? element.Value;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    public void Iso19005_2_6_6_3_UnderPdfAEveryInfoEntryAndItsXmpPropertyHoldTheSameText(PdfConformance claim)
    {
        foreach (var (given, carried) in _infoTexts)
        {
            var p = SaveWithEveryInfoText(claim, given);
            foreach (var (key, property) in _infoPairs)
            {
                Assert.Equal(carried, Decode((Scan.PStr)p.Info![key]!));
                Assert.Equal(carried, XmpText(p, property));
            }
        }
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void WithoutAPdfAClaimTheInfoEntryKeepsWhatXmlCannotCarry(PdfConformance claim)
    {
        foreach (var (given, carried) in _infoTexts)
        {
            var p = SaveWithEveryInfoText(claim, given);
            // A lone surrogate is U+FFFD in both under every claim (7.9.2.2.1).
            var kept = given.Replace("\uD800\u0001\uDC00", "\uFFFD\u0001\uFFFD").Replace('\uD800', '\uFFFD');
            foreach (var (key, property) in _infoPairs)
            {
                Assert.Equal(kept, Decode((Scan.PStr)p.Info![key]!));
                Assert.Equal(carried, XmpText(p, property));
            }
        }
    }

    [Fact]
    public void ACarriageReturnIsWrittenToTheXmpPacketAsACharacterReference()
    {
        var packet = Packet(SaveWithEveryInfoText(PdfConformance.PdfA2b, "a\rb"));

        Assert.Contains("a&#xD;b", packet);
        Assert.DoesNotContain('\r', packet);
    }
}
