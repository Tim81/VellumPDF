// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Forms;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>Strings and the object count under the limits of ISO 19005-2, 6.1.13 (#666).</summary>
public sealed class PdfAStringLimitTests
{
    private const int Max = 32767;
    private const string Entry = " It cannot be removed, so correct the value in a new document.";

    private static PdfRectangle Box => new(72, 600, 272, 620);

    private static PdfDocument New(PdfConformance claim) => new() { Conformance = claim };

    private static string A(int length) => new('a', length);

    private static byte[] Save(PdfDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // Puts a string of the given number of bytes into one input. A language is written as UTF-16BE: 2 + 2 per character.
    private static void Put(PdfDocument doc, string input, int bytes)
    {
        var text = A(bytes);
        var tagged = input is "alt" or "element-language";
        if (tagged)
            doc.Tagged = true;
        var page = doc.AddPage();
        switch (input)
        {
            case "title": doc.Info.Title = text; break;
            case "author": doc.Info.Author = text; break;
            case "subject": doc.Info.Subject = text; break;
            case "keywords": doc.Info.Keywords = text; break;
            case "creator": doc.Info.Creator = text; break;
            case "producer": doc.Info.Producer = text; break;
            case "language": doc.Language = A((bytes - 2) / 2); break;
            case "intent-identifier": doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, text, "sRGB"); break;
            case "intent-info": doc.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB", text); break;
            case "outline": doc.AddOutlineEntry(new PdfOutlineEntry { Title = text, DestPage = page }); break;
            case "uri": doc.RegisterLinkAnnotation(page, new PdfLinkAnnotation { Rect = Box, Uri = text }); break;
            case "field-name": doc.AddTextField(page, text, Box, "v"); break;
            case "field-value": doc.AddTextField(page, "t", Box, text); break;
            case "choice": doc.AddChoiceField(page, "c", Box, ["b", text]); break;
            case "caption": doc.AddPushButton(page, "p", Box, text); break;
            case "selected": doc.AddChoiceField(page, "c", Box, [text], text); break;
            case "checkbox-name": doc.AddCheckBox(page, text, Box); break;
            case "radio-name": doc.AddRadioButtonGroup(text, Buttons(page, "off-state")); break;
            case "export-value": doc.AddRadioButtonGroup("g", Buttons(page, text)); break;
            case "alt":
                doc.RegisterStructElem(new PdfStructElem("Figure") { AltText = text, Page = page });
                break;
            case "element-language":
                doc.RegisterStructElem(new PdfStructElem("P") { Language = A((bytes - 2) / 2) });
                break;
            default: throw new ArgumentOutOfRangeException(nameof(input), input, null);
        }
    }

    private static RadioOption[] Buttons(PdfPage page, string second) =>
        [new(page, Box, "on"), new(page, new PdfRectangle(72, 560, 92, 580), second)];

    public static TheoryData<string, string, string, string> Inputs() => new()
    {
        { "title", "The document information Title", "Set a shorter Info.Title", "" },
        { "author", "The document information Author", "Set a shorter Info.Author", "" },
        { "subject", "The document information Subject", "Set a shorter Info.Subject", "" },
        { "keywords", "The document information Keywords", "Set a shorter Info.Keywords", "" },
        { "creator", "The document information Creator", "Set a shorter Info.Creator", "" },
        { "producer", "The document information Producer", "Set a shorter Info.Producer", "" },
        { "language", "The document Language", "Set a shorter Language", "" },
        { "intent-identifier", "The output condition identifier", "Pass a shorter identifier to SetPdfAOutputIntent", "" },
        { "intent-info", "The output intent info", "Pass a shorter info to SetPdfAOutputIntent", "" },
        { "outline", "The title of outline entry 1, '{quote}',", "Use a shorter title", Entry },
        { "uri", "The URI of link 1 on page 1", "Use a shorter URI", Entry },
        { "field-name", "The name of the form field '{quote}'", "Use a shorter name", Entry },
        { "field-value", "The value of the form field 't'", "Use a shorter value", Entry },
        { "choice", "Choice 2 of the form field 'c'", "Use a shorter choice", Entry },
        { "selected", "The selected value of the form field 'c'", "Use a shorter selected value", Entry },
        { "checkbox-name", "The name of the form field '{quote}'", "Use a shorter name", Entry },
        { "radio-name", "The name of the form field '{quote}'", "Use a shorter name", Entry },
        { "export-value", "The export value of button 2 of the form field 'g'", "Use a shorter export value", Entry },
        { "caption", "The caption of the form field 'p'", "Use a shorter caption", Entry },
        { "alt", "The AltText of the Figure structure element on page 1", "Set a shorter AltText", "" },
        { "element-language", "The Language of the P structure element", "Set a shorter Language", "" },
    };

    // A language is two bytes a character and the mark, so its sizes are even.
    private static (int At, int Over) Sizes(string input) =>
        input is "language" or "element-language" ? (Max - 1, Max + 1) : (Max, Max + 1);

    [Theory]
    [MemberData(nameof(Inputs))]
    public void AStringOverTheLimitIsRefusedUnderAClaimAndTheWholeMessageSaysWhy(
        string input, string what, string remedy, string retry)
    {
        var over = Sizes(input).Over;
        var form = input is "language" or "element-language" ? ", in UTF-16" : "";
        var doc = New(PdfConformance.PdfA2b);
        Put(doc, input, over);
        using var ms = new MemoryStream();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.Equal(
            what.Replace("{quote}", NameRules.Quote(A(over)), StringComparison.Ordinal)
            + $" is {over.ToString(CultureInfo.InvariantCulture)} bytes as written{form}. The document claims PDF/A-2b, and "
            + "ISO 19005-2, 6.1.13 allows no string longer than 32767 bytes, so the saved file would not comply. "
            + $"{remedy}, or set Conformance to None.{retry}",
            refusal.Message);
        Assert.Equal(0, ms.Length);
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void AStringAtTheLimitIsSaved(string input, string what, string remedy, string retry)
    {
        _ = (what, remedy, retry);
        var doc = New(PdfConformance.PdfA2b);
        Put(doc, input, Sizes(input).At);

        var bytes = Save(doc);

        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, bytes), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Inputs))]
    public void AStringOverTheLimitIsSavedWithoutAClaim(string input, string what, string remedy, string retry)
    {
        _ = (what, remedy, retry);
        var doc = New(PdfConformance.None);
        Put(doc, input, Sizes(input).Over);

        Assert.NotEmpty(Save(doc));
    }

    private static string Refused(string what, string remedy, string retry = "") =>
        $"{what} The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 allows no string longer than 32767 bytes, "
        + $"so the saved file would not comply. {remedy}, or set Conformance to None.{retry}";

    private static string RefusalOf(PdfDocument doc) =>
        Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream())).Message;

    // 16,383 characters outside Latin-1 are 32,768 bytes as UTF-16BE and have no shorter form.
    [Fact]
    public void ATitleOfTwoByteCharactersIsMeasuredAsUtf16()
    {
        var doc = New(PdfConformance.PdfA2b);
        doc.AddPage();
        doc.Info.Title = new string('\u6F22', 16_383);

        Assert.Equal(
            Refused("The document information Title is 32768 bytes as written, in UTF-16.", "Set a shorter Info.Title"),
            RefusalOf(doc));
    }

    // #747: under a claim the entry is written without what XML cannot carry, so the limit counts that text and the
    // message names its form. A language escape stays, is three code units and takes the UTF-16BE form.
    [Fact]
    public void AnInfoTitleIsMeasuredAsTheTextThatIsWritten()
    {
        const string escape = "\u001B\u656E\u001B";
        var han = new string('\u6F22', 16_382);
        foreach (var (given, written, bytes) in new[]
        {
            (A(Max) + "\u0001", A(Max), Max),
            (A(16_382) + "\u0001", A(16_382), 32_766),
            (han + "\u0001", han, 32_766),
            (escape + A(16_379) + "\u0001", escape + A(16_379), 32_766),
        })
        {
            var doc = New(PdfConformance.PdfA2b);
            doc.AddPage();
            doc.Info.Title = given;

            var title = Assert.IsType<Scan.PStr>(Scan.Parse(Save(doc)).Info!["Title"]).Bytes;
            Assert.Equal(bytes, title.Length);
            Assert.Equal(written, title[0] == 0xFE ? Encoding.BigEndianUnicode.GetString(title, 2, title.Length - 2) : Encoding.Latin1.GetString(title));
        }

        foreach (var (given, form) in new[]
        {
            (A(Max + 1) + "\u0001", ""),
            (han + "\u6F22\u0001", ", in UTF-16"),
            (escape + A(16_380) + "\u0001", ", in UTF-16"),
        })
        {
            var doc = New(PdfConformance.PdfA2b);
            doc.AddPage();
            doc.Info.Title = given;

            Assert.Equal(
                Refused($"The document information Title is 32768 bytes as written{form}.", "Set a shorter Info.Title"),
                RefusalOf(doc));
        }
    }

    // 5,462 characters, each %C3%A9 in the file.
    [Fact]
    public void AUriIsMeasuredAsPercentEncoded()
    {
        var doc = New(PdfConformance.PdfA2b);
        doc.RegisterLinkAnnotation(doc.AddPage(), new PdfLinkAnnotation { Rect = Box, Uri = new string('\u00E9', 5_462) });

        Assert.Equal(
            Refused("The URI of link 1 on page 1 is 32772 bytes as written, percent-encoded.", "Use a shorter URI", Entry),
            RefusalOf(doc));
    }

    [Fact]
    public void TheMessageNumbersTheOutlineEntry()
    {
        var doc = New(PdfConformance.PdfA2b);
        var page = doc.AddPage();
        doc.AddOutlineEntry(new PdfOutlineEntry { Title = "short", DestPage = page });
        doc.AddOutlineEntry(new PdfOutlineEntry { Title = A(Max + 1), DestPage = page });

        Assert.StartsWith(
            $"The title of outline entry 2, '{NameRules.Quote(A(Max + 1))}', is 32768 bytes as written.",
            RefusalOf(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMessageNumbersTheLinkAndItsPage()
    {
        var doc = New(PdfConformance.PdfA2b);
        doc.AddPage();
        var second = doc.AddPage();
        doc.RegisterLinkAnnotation(second, new PdfLinkAnnotation { Rect = Box, Uri = "a" });
        doc.RegisterLinkAnnotation(second, new PdfLinkAnnotation { Rect = Box, Uri = A(Max + 1) });

        Assert.StartsWith("The URI of link 2 on page 2 is 32768 bytes as written.", RefusalOf(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMessageNamesTheMethodThatGaveTheIdentifier()
    {
        var doc = New(PdfConformance.PdfA2b);
        doc.AddPage();
        doc.UseCmykOutputIntent(A(Max + 1));

        Assert.Equal(
            Refused(
                "The output condition identifier is 32768 bytes as written.",
                "Pass a shorter identifier to UseCmykOutputIntent"),
            RefusalOf(doc));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfUA1)]
    public void ATitleOverTheLimitKeepsItsUtf16BytesUnderAClaimThatIsNotPdfA(PdfConformance claim)
    {
        var doc = New(claim);
        doc.UseObjectStreams = false;
        Put(doc, "title", 16_384);

        var p = Scan.Parse(Save(doc));

        var info = Assert.IsType<Scan.PDict>(p.Resolve(p.Trailer["Info"]));
        byte[] expected = [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(A(16_384))];
        Assert.Equal(expected, Assert.IsType<Scan.PStr>(info["Title"]).Bytes);
    }

    // The division has to reach the file, through both writers that take a page's content.
    [Theory]
    [InlineData(PdfConformance.PdfA2b, false, new[] { 32_766, 2, 32_766, 2 })]
    [InlineData(PdfConformance.PdfA2b, true, new[] { 32_766, 2, 32_766, 2 })]
    [InlineData(PdfConformance.PdfUA1, false, new[] { 32_768, 32_768 })]
    [InlineData(PdfConformance.None, false, new[] { 32_768, 32_768 })]
    public void ASavedDocumentHoldsLongShownStringsDividedUnderAPdfAClaim(PdfConformance claim, bool signing, int[] lengths)
    {
        var doc = New(claim);
        var page = doc.AddPage();
        var font = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("DejaVuSans.ttf"));
        var glyphs = new ushort[16_384];
        Array.Fill(glyphs, font.GetGlyphId('a'));
        doc.RegisterEmbeddedFontUsage(page, font);
        var canvas = new PdfCanvas(page);
        canvas.BeginText().SetFont(new PdfFontResource(Standard14.Helvetica, "H"), 9).ShowText(A(32_768)).EndText();
        canvas.BeginText().SetFontByName(font.ResourceName, 9).ShowGlyphs(glyphs).EndText();
        canvas.Finish();

        var bytes = signing ? doc.PrepareForSigning(new()) : Save(doc);

        var p = Scan.Parse(bytes);
        var leaf = p.ByNumber.Values.Single(o => o.Dict?.Name("Type") == "Page");
        var tokens = Content(p.Get(Assert.IsType<Scan.PRef>(leaf.Dict!["Contents"]).Number));
        var shown = tokens.Skip(1).Select((token, i) => (Operator: token, Operand: tokens[i]))
            .Where(t => t.Operator is Scan.PKeyword { Text: "Tj" })
            .Select(t => Assert.IsType<Scan.PStr>(t.Operand).Bytes.Length);
        Assert.Equal(lengths, shown);
        // An unsigned prepared file still holds the /ByteRange nines, over the integer limit, so only the strings are asked for.
        var rule = signing ? "6.1.13-3" : "6.1.13";
        if (claim == PdfConformance.PdfA2b)
            Assert.DoesNotContain(Failed(claim, bytes), f => f.StartsWith(rule, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(32_767, 1)]
    [InlineData(32_768, 2)]
    [InlineData(65_534, 3)]
    public void ALiteralStringIsDividedOnlyWhenItIsOverTheLimit(int length, int strings)
    {
        var page = New(PdfConformance.PdfA2b).AddPage();
        var canvas = new PdfCanvas(page);
        canvas.ShowText(A(length));
        canvas.Finish();

        var written = Encoding.Latin1.GetString(page.ContentToSave(true))
            .Split(" Tj\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(strings, written.Length);
        Assert.Equal(length, written.Sum(s => s.Length - 2));
        if (strings > 1)
            Assert.All(written.SkipLast(1), s => Assert.Equal(32_766, s.Length - 2));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void TheOtherPdfAClaimsRefuseToo(PdfConformance claim)
    {
        var doc = New(claim);
        Put(doc, "title", Max + 1);

        Assert.Throws<InvalidOperationException>(() => doc.Save(new MemoryStream()));
    }

    [Fact]
    public async Task EverySaveCallRefusesAndTheDocumentCanBeSavedAfterTheCorrection()
    {
        var doc = New(PdfConformance.PdfA2b);
        doc.AddPage();
        doc.Info.Title = A(Max + 1);
        using var ms = new MemoryStream();

        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync(ms, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => doc.PrepareForSigning(new()));
        Assert.Equal(0, ms.Length);
        doc.Info.Title = "short";
        doc.Save(ms);

        Assert.NotEqual(0, ms.Length);
    }

    [Theory]
    [InlineData("SignerName")]
    [InlineData("Reason")]
    [InlineData("Location")]
    [InlineData("ContactInfo")]
    public void ASignatureStringOverTheLimitIsRefused(string name)
    {
        SignaturePlaceholderOptions Options(int length) => new()
        {
            SignerName = name == "SignerName" ? A(length) : null,
            Reason = name == "Reason" ? A(length) : null,
            Location = name == "Location" ? A(length) : null,
            ContactInfo = name == "ContactInfo" ? A(length) : null,
        };
        var doc = New(PdfConformance.PdfA2b);
        doc.AddPage();

        var refusal = Assert.Throws<InvalidOperationException>(() => doc.PrepareForSigning(Options(Max + 1)));

        Assert.Equal(
            $"The signature {name} is 32768 bytes as written. The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 "
            + "allows no string longer than 32767 bytes, so the saved file would not comply. "
            + $"Pass a shorter {name}, or set Conformance to None.",
            refusal.Message);
        Assert.NotNull(doc.PrepareForSigning(Options(Max)));
    }

    // Latin text that is over the limit only as UTF-16 is written one byte a character instead.
    [Theory]
    [InlineData("title")]
    [InlineData("outline")]
    [InlineData("alt")]
    public void LatinTextOverTheLimitAsUtf16IsWrittenOneByteACharacter(string input)
    {
        var claimed = New(PdfConformance.PdfA2b);
        Put(claimed, input, 16_383);
        var bytes = Save(claimed);

        Assert.Contains($"({A(16_383)})", Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain(Failed(PdfConformance.PdfA2b, bytes), f => f.StartsWith("6.1.13", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PdfConformance.None, 16_383)]
    [InlineData(PdfConformance.PdfA2b, 16_382)]
    public void ATitleKeepsItsUtf16FormWithoutAClaimAndWithinTheLimit(PdfConformance claim, int characters)
    {
        var doc = New(claim);
        doc.UseObjectStreams = false;
        Put(doc, "title", characters);

        Assert.DoesNotContain($"({A(characters)})", Encoding.Latin1.GetString(Save(doc)), StringComparison.Ordinal);
    }

    [Fact]
    public void AShownStringOverTheLimitIsDividedUnderAClaimBetweenBytesAndNotInsideAnEscape()
    {
        var page = New(PdfConformance.PdfA2b).AddPage();
        var canvas = new PdfCanvas(page);
        canvas.ShowText(new string('(', Max + 1));
        canvas.Finish();
        var escaped = string.Concat(Enumerable.Repeat("\\(", Max - 1));

        Assert.Equal($"({escaped}) Tj\n(\\(\\() Tj\n", Encoding.Latin1.GetString(page.ContentToSave(true)));
        Assert.Equal($"({escaped}\\(\\() Tj\n", Encoding.Latin1.GetString(page.ContentToSave(false)));
    }

    [Theory]
    [InlineData(16_383, 1)]
    [InlineData(16_384, 2)]
    [InlineData(32_767, 3)]
    public void AGlyphStringOverTheLimitIsDividedBetweenGlyphs(int glyphs, int strings)
    {
        var page = New(PdfConformance.PdfA2b).AddPage();
        var canvas = new PdfCanvas(page);
        canvas.ShowGlyphs(new ushort[glyphs]);
        canvas.Finish();

        var written = Encoding.Latin1.GetString(page.ContentToSave(true))
            .Split(" Tj\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(strings, written.Length);
        Assert.All(written, s => Assert.True((s.Length - 2) / 2 <= Max));
        Assert.Equal(glyphs * 4, written.Sum(s => s.Length - 2));
    }

    [Fact]
    public void ContentSetOnThePageIsNotDivided()
    {
        var page = New(PdfConformance.PdfA2b).AddPage();
        var canvas = new PdfCanvas(page);
        canvas.ShowText(A(Max + 1));
        canvas.Finish();
        page.ContentBytes = "q Q\n"u8.ToArray();

        Assert.Equal("q Q\n"u8.ToArray(), page.ContentToSave(true));
    }

    [Theory]
    [InlineData("classic")]
    [InlineData("object-streams")]
    [InlineData("linearized")]
    [InlineData("signing")]
    public void MoreIndirectObjectsThanTheLimitAreRefused(string path)
    {
        PdfDocument Build(int limit)
        {
            var doc = New(PdfConformance.PdfA2b);
            doc.UseObjectStreams = path == "object-streams";
            doc.Linearize = path == "linearized";
            doc.MaxIndirectObjects = limit;
            doc.AddPage();
            return doc;
        }

        void Write(PdfDocument doc, Stream to)
        {
            if (path == "signing")
                to.Write(doc.PrepareForSigning(new()));
            else
                doc.Save(to);
        }

        using var ms = new MemoryStream();
        var probe = Assert.Throws<InvalidOperationException>(() => Write(Build(1), ms));
        var needed = int.Parse(probe.Message.Split(' ')[3], CultureInfo.InvariantCulture);

        Assert.Equal(
            $"The document needs {needed} indirect objects. The document claims PDF/A-2b, and ISO 19005-2, 6.1.13 "
            + "allows at most 1 indirect objects, so the saved file would not comply. Divide the pages over more than one "
            + "document, or set Conformance to None. Nothing was written. This document cannot be saved again, so build a "
            + "new one for either change.",
            probe.Message);
        Assert.Throws<InvalidOperationException>(() => Write(Build(needed - 1), ms));
        Assert.Equal(0, ms.Length);
        Write(Build(needed), ms);
        // /Size counts object 0 too.
        Assert.Equal((long?)needed, Scan.Parse(ms.ToArray()).AllTrailers.Max(t => t.Int("Size")) - 1);
    }

    [Fact]
    public void TheObjectLimitIsThatOfTheClause() => Assert.Equal(8_388_607, new PdfDocument().MaxIndirectObjects);
}
