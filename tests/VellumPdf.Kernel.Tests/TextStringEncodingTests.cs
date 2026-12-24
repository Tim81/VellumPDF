// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Signing;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The text-string writers (#738, #670, #668, #778, #741): one grid of inputs, and for each writer
/// the exact bytes it has to produce. The expected bytes come from the rules below, computed here
/// by code that shares nothing with the writers, never from a run of them.
/// <list type="bullet">
/// <item>ISO 32000-2, 7.9.2.2.1: a text string is PDFDocEncoding, UTF-16BE (begins 0xFE 0xFF) or
/// UTF-8 (begins 0xEF 0xBB 0xBF); NOTE 3 and 4: PDFDocEncoding cannot begin with those bytes.</item>
/// <item>ISO 32000-2, Table D.3: the PDFDocEncoding codes that equal the Latin-1 code are 0x09, 0x0A,
/// 0x0D, 0x20 to 0x7E and 0xA1 to 0xFF except 0xAD; 0x00 to 0x08, 0x0B, 0x0C, 0x0E to 0x17, 0x7F,
/// 0x9F and 0xAD are Undefined; 0x18 to 0x1F, 0x80 to 0x9E and 0xA0 are other characters.</item>
/// <item>XML 1.0 (fifth edition), 2.2, production Char: no U+0000 to U+0008, U+000B, U+000C,
/// U+000E to U+001F, no surrogate, no U+FFFE or U+FFFF.</item>
/// </list>
/// </summary>
public sealed class TextStringEncodingTests
{
    private static readonly string[] UndefinedCodes = BuildUndefinedCodes();

    private static string[] BuildUndefinedCodes()
    {
        var codes = new List<int>();
        codes.AddRange(Enumerable.Range(0x00, 0x09)); // 0x00 to 0x08
        codes.AddRange([0x0B, 0x0C]);
        codes.AddRange(Enumerable.Range(0x0E, 0x0A)); // 0x0E to 0x17
        codes.AddRange([0x7F, 0x9F, 0xAD]);
        return [.. codes.Select(c => ((char)c).ToString())];
    }

    /// <summary>Input classes, each a label and the string. Inputs are distinct.</summary>
    private static List<(string Label, string Input)> Grid()
    {
        var rows = new List<(string, string)>
        {
            ("empty", ""),
            ("ascii", "Name 1"),
            ("ascii markup and escapes", "(a\\b)&<>\"'"),
            ("tab", "a\tb"),
            ("line feed", "a\nb"),
            ("carriage return", "a\rb"),
            ("cyrillic", "тест"),
            ("euro", "a\u20ACb"),
            ("valid pair alone", "\U0001F600"),
            ("valid pair at the start", "\U0001F600ab"),
            ("valid pair in the middle", "a\U0001F600b"),
            ("valid pair at the end", "ab\U0001F600"),
            ("low then high surrogate", "a\uDC00\uD800b"),
            ("leading U+00FE U+00FF", "\u00FE\u00FFab"),
            ("only U+00FE U+00FF", "\u00FE\u00FF"),
            ("U+00FE alone", "\u00FE"),
            ("U+00FE U+00FF not leading", "a\u00FE\u00FF"),
            ("leading U+00EF U+00BB U+00BF", "\u00EF\u00BB\u00BFab"),
            ("only U+00EF U+00BB U+00BF", "\u00EF\u00BB\u00BF"),
            ("leading U+00EF U+00BB only", "\u00EF\u00BBab"),
            ("U+00EF U+00BB U+00BF not leading", "a\u00EF\u00BB\u00BF"),
            ("lone high surrogate at the start", "\uD800ab"),
            ("lone high surrogate in the middle", "a\uD800b"),
            ("lone high surrogate at the end", "ab\uD800"),
            ("lone low surrogate at the start", "\uDC00ab"),
            ("lone low surrogate in the middle", "a\uDC00b"),
            ("lone low surrogate at the end", "ab\uDC00"),
            ("U+FFFE", "a\uFFFEb"),
            ("U+FFFF", "a\uFFFFb"),
            ("U+FFFD", "a\uFFFDb"),
            ("soft hyphen", "a\u00ADb"),
        };

        // Latin-1 U+00A1 to U+00FF except U+00AD: both ends and every 16th code between.
        foreach (var code in new[] { 0xA1, 0xB1, 0xC1, 0xD1, 0xE1, 0xF1, 0xFF })
            rows.Add(($"latin-1 U+{code:X4}", "a" + (char)code + "b"));

        // Every code Table D.3 leaves undefined.
        foreach (var undefined in UndefinedCodes)
            rows.Add(($"undefined U+{(int)undefined[0]:X4}", "a" + undefined + "b"));

        // U+0018 to U+001F, and U+0080 to U+00A0, which PDFDocEncoding gives other characters.
        for (var code = 0x18; code <= 0x1F; code++)
            rows.Add(($"U+{code:X4}", "a" + (char)code + "b"));
        for (var code = 0x80; code <= 0xA0; code++)
            rows.Add(($"U+{code:X4}", "a" + (char)code + "b"));

        var seen = new HashSet<string>();
        return [.. rows.Where(r => seen.Add(r.Item2))];
    }

    // ── The expected bytes, from the rules ──────────────────────────────────────────────────

    /// <summary>UTF-16BE of the string, a code unit that is not half of a pair written as U+FFFD.</summary>
    private static List<byte> Utf16BigEndian(string s)
    {
        var bytes = new List<byte>();
        void Add(int unit)
        {
            bytes.Add((byte)(unit >> 8));
            bytes.Add((byte)(unit & 0xFF));
        }

        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c is >= '\uD800' and <= '\uDBFF' && i + 1 < s.Length && s[i + 1] is >= '\uDC00' and <= '\uDFFF')
            {
                Add(c);
                Add(s[i + 1]);
                i++;
            }
            else if (c is >= '\uD800' and <= '\uDFFF')
            {
                Add(0xFFFD);
            }
            else
            {
                Add(c);
            }
        }

        return bytes;
    }

    private static byte[] ExpectedUtf16WithMark(string s) => [0xFE, 0xFF, .. Utf16BigEndian(s)];

    private static bool EqualsInBothEncodings(char c) =>
        c is '\t' or '\n' or '\r' or (>= ' ' and <= '~') or (>= '\u00A1' and <= '\u00FF' and not '\u00AD');

    private static byte[] ExpectedTextString(string s)
    {
        if (s.All(EqualsInBothEncodings))
        {
            var bytes = s.Select(c => (byte)c).ToArray();
            var utf16Mark = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF;
            var utf8Mark = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            if (!utf16Mark && !utf8Mark)
                return bytes;
        }

        return ExpectedUtf16WithMark(s);
    }

    /// <summary>The element text the XMP writer has to produce: the XML Char production, then the five entity
    /// escapes and a character reference for a carriage return, which XML 1.0, 2.11 would otherwise read as a line
    /// feed.</summary>
    private static string ExpectedXmlText(string s)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c is >= '\uD800' and <= '\uDBFF' && i + 1 < s.Length && s[i + 1] is >= '\uDC00' and <= '\uDFFF')
            {
                sb.Append(c).Append(s[i + 1]);
                i++;
                continue;
            }

            if (c is >= '\uD800' and <= '\uDFFF')
            {
                // Not a character; the UTF-8 encoder the packet is written with replaces it (#741: left as it is).
                sb.Append('\uFFFD');
                continue;
            }

            if ((c < ' ' && c is not ('\t' or '\n' or '\r')) || c is '\uFFFE' or '\uFFFF')
                continue;

            sb.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\r' => "&#xD;",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }

    private static string Describe(byte[] bytes) => Convert.ToHexString(bytes);

    // ── The grids ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FromUnicode_WritesTheByteOrderMarkAndUtf16BigEndianWithALoneSurrogateAsTheReplacementCharacter()
    {
        var failures = new List<string>();
        foreach (var (label, input) in Grid())
        {
            var written = PdfLiteralString.FromUnicode(input).Bytes.ToArray();
            var expected = ExpectedUtf16WithMark(input);
            if (!expected.AsSpan().SequenceEqual(written))
                failures.Add($"{label}: wrote {Describe(written)}, expected {Describe(expected)}");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        // The construct: the rows hold a lone surrogate, and a valid pair that keeps its two code units.
        Assert.Equal("FEFF0061FFFD0062", Describe(PdfLiteralString.FromUnicode("a\uD800b").Bytes.ToArray()));
        Assert.Equal("FEFFD83DDE00", Describe(PdfLiteralString.FromUnicode("\U0001F600").Bytes.ToArray()));
    }

    [Fact]
    public void FromTextString_WritesPdfDocEncodingWhereItEqualsLatin1AndUtf16BigEndianForTheRest()
    {
        var failures = new List<string>();
        foreach (var (label, input) in Grid())
        {
            var written = PdfLiteralString.FromTextString(input).Bytes.ToArray();
            var expected = ExpectedTextString(input);
            if (!expected.AsSpan().SequenceEqual(written))
                failures.Add($"{label}: wrote {Describe(written)}, expected {Describe(expected)}");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        // The construct, by hand: an undefined code takes the mark, tab keeps its byte, café keeps Latin-1.
        Assert.Equal("FEFF006100010062", Describe(PdfLiteralString.FromTextString("a\u0001b").Bytes.ToArray()));
        Assert.Equal("610962", Describe(PdfLiteralString.FromTextString("a\tb").Bytes.ToArray()));
        Assert.Equal("636166E9", Describe(PdfLiteralString.FromTextString("café").Bytes.ToArray()));
        Assert.Equal("FEFF00FE00FF", Describe(PdfLiteralString.FromTextString("\u00FE\u00FF").Bytes.ToArray()));
        Assert.Equal("FEFF00EF00BB00BF", Describe(PdfLiteralString.FromTextString("\u00EF\u00BB\u00BF").Bytes.ToArray()));
    }

    [Fact]
    public void FieldNamesAndOptions_AreWrittenAsTextStrings()
    {
        var failures = new List<string>();
        foreach (var (label, input) in Grid().Where(r => r.Input.Length > 0))
        {
            var expected = ExpectedTextString(input);

            var named = NewDocument(PdfConformance.None);
            named.AddCheckBox(named.AddPage(), input, Box(700));
            var p = Scan.Parse(Save(named));
            var written = Assert.IsType<Scan.PStr>(p.RootFields().Single().Dict!["T"]).Bytes;
            if (!expected.AsSpan().SequenceEqual(written))
                failures.Add($"/T, {label}: wrote {Describe(written)}, expected {Describe(expected)}");

            var choice = NewDocument(PdfConformance.None);
            choice.AddChoiceField(choice.AddPage(), "c", Box(700), [input, "z"], "z");
            var q = Scan.Parse(Save(choice));
            var option = Assert.IsType<Scan.PStr>(q.Arr(q.FieldNamed("c").Dict!["Opt"])[0]).Bytes;
            if (!expected.AsSpan().SequenceEqual(option))
                failures.Add($"/Opt, {label}: wrote {Describe(option)}, expected {Describe(expected)}");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void FormValuesAndCaptionsTheAppearanceCanDraw_AreWrittenAsTextStrings()
    {
        // A value and a caption are drawn by Helvetica, so only WinAnsiEncoding text reaches the file.
        // U+0001 and U+0017 are codes PDFDocEncoding leaves undefined, and the appearance still draws
        // them as their byte, so /V and /MK /CA are where the UTF-16BE form shows (#778).
        foreach (var input in new[] { "Name 1", "caf\u00E9", "a\u00FEb", "x\u00ADy", "a\u0001b", "a\u0017b", "a\tb" })
        {
            var doc = NewDocument(PdfConformance.None);
            var page = doc.AddPage();
            doc.AddTextField(page, "t", Box(700), input);
            doc.AddPushButton(page, "b", Box(660), input);
            var p = Scan.Parse(Save(doc));

            var expected = ExpectedTextString(input);
            Assert.Equal(Describe(expected), Describe(Assert.IsType<Scan.PStr>(p.FieldNamed("t").Dict!["V"]).Bytes));
            var mk = Assert.IsType<Scan.PDict>(p.FieldNamed("b").Dict!["MK"]);
            Assert.Equal(Describe(expected), Describe(Assert.IsType<Scan.PStr>(mk["CA"]).Bytes));
        }
    }

    [Fact]
    public void TheXmpPacketKeepsTheCharsXml10AllowsAndDropsTheRest()
    {
        var failures = new List<string>();
        foreach (var (label, input) in Grid().Where(r => r.Input.Length > 0))
        {
            using var doc = new PdfDocument { Conformance = PdfConformance.PdfA2b, Timestamp = Pinned, DocumentId = PinnedId };
            doc.Info.Title = input;
            doc.AddPage();
            var packet = Scan.Parse(Save(doc)).MetadataXml;

            var expectedText = ExpectedXmlText(input);
            var needle = Encoding.UTF8.GetBytes("<rdf:li xml:lang=\"x-default\">" + expectedText + "</rdf:li>");
            if (expectedText.Length == 0)
            {
                // An empty element is still written for a title that is all dropped characters.
                Assert.NotEqual(-1, packet.AsSpan().IndexOf(needle));
            }
            else if (packet.AsSpan().IndexOf(needle) < 0)
            {
                failures.Add($"{label}: the packet does not hold {Describe(Encoding.UTF8.GetBytes(expectedText))} as the title");
            }

            // The packet parses with character checking on, which is what 6.6.2.1 asks of it.
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, CheckCharacters = true, XmlResolver = null };
                using var reader = XmlReader.Create(new MemoryStream(packet), settings);
                _ = XDocument.Load(reader);
            }
            catch (XmlException e)
            {
                failures.Add($"{label}: the packet is not well-formed XML: {e.Message}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void EveryXmpPropertyThatTakesCallerTextDropsU_FFFEAndU_FFFF()
    {
        using var doc = new PdfDocument { Conformance = PdfConformance.PdfA2b, Timestamp = Pinned, DocumentId = PinnedId };
        doc.Info.Title = "t\uFFFEi\uFFFFt";
        doc.Info.Author = "a\uFFFEu\uFFFFt";
        doc.Info.Subject = "s\uFFFEu\uFFFFb";
        doc.Info.Keywords = "k\uFFFEe\uFFFFy";
        doc.Info.Creator = "c\uFFFEr\uFFFFe";
        doc.Info.Producer = "p\uFFFEr\uFFFFo";
        doc.Language = "e\uFFFEn\uFFFF-US";
        doc.AddPage();
        var packet = Encoding.UTF8.GetString(Scan.Parse(Save(doc)).MetadataXml);

        foreach (var expected in new[]
        {
            ">tit</rdf:li>", ">aut</rdf:li>", ">sub</rdf:li>", ">key</pdf:Keywords>", ">cre</xmp:CreatorTool>", ">pro</pdf:Producer>", ">en-US</rdf:li>",
        })
            Assert.Contains(expected, packet);
        Assert.DoesNotContain('\uFFFE', packet);
        Assert.DoesNotContain('\uFFFF', packet);
    }

    // ── The members of #738 and #670 that reach FromUnicode, end to end ─────────────────────

    [Fact]
    public void AnUnpairedSurrogateInAnInfoLangOutlineOrAltStringIsWrittenAsTheReplacementCharacter()
    {
        foreach (var input in new[] { "a\uD800b", "x\uDC00y", "\uD800", "tail\uDBFF" })
        {
            var expected = Describe(ExpectedUtf16WithMark(input));

            var doc = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId, Tagged = true };
            var page = doc.AddPage();
            doc.Info.Title = input;
            doc.Info.Author = input;
            doc.Info.Subject = input;
            doc.Info.Keywords = input;
            doc.Info.Creator = input;
            doc.Info.Producer = input;
            doc.Language = input;
            doc.AddOutlineEntry(new PdfOutlineEntry { Title = input, DestPage = page, DestTop = 800 });
            doc.RegisterStructElem(new PdfStructElem("Figure") { AltText = input, Language = input });
            var p = Scan.Parse(Save(doc));

            foreach (var key in new[] { "Title", "Author", "Subject", "Keywords", "Creator", "Producer" })
                Assert.Equal(expected, Describe(Assert.IsType<Scan.PStr>(p.Info![key]).Bytes));
            Assert.Equal(expected, Describe(Assert.IsType<Scan.PStr>(p.Catalog["Lang"]).Bytes));

            var outline = Assert.Single(p.Objects, o => o.Dict is { } d && d.Has("Title") && d.Has("Parent"));
            Assert.Equal(expected, Describe(Assert.IsType<Scan.PStr>(outline.Dict!["Title"]).Bytes));

            var figure = Assert.Single(p.Objects, o => o.Dict is { } d && d.Has("Alt"));
            Assert.Equal(expected, Describe(Assert.IsType<Scan.PStr>(figure.Dict!["Alt"]).Bytes));
            Assert.Equal(expected, Describe(Assert.IsType<Scan.PStr>(figure.Dict["Lang"]).Bytes));
        }
    }

    [Fact]
    public void APageLabelPrefixWithAnUnpairedSurrogateIsStillRefused()
    {
        // R2: the refusal 2.3.3 wrote stays; the substitution above does not reach this member.
        using var doc = new PdfDocument();
        doc.AddPage();
        foreach (var prefix in new[] { "a\uD800b", "x\uDC00y" })
        {
            var refused = Assert.Throws<ArgumentException>(() => doc.AddPageLabelRange(0, PdfPageLabelStyle.Decimal, prefix));
            Assert.Equal("prefix", refused.ParamName);
        }
    }

    // ── R1: a well-formed document keeps its bytes (hashes recorded on 57ac17d5) ────────────

    private static readonly string[] PopulationTexts =
    [
        "Plain ASCII title",
        "Café déjà vu ÿþ",
        "Привет мир",
        "日本語のタイトル",
        "Emoji \U0001F600 and clef \U0001D11E",
        "Price \u20AC5 (a\\b) \u2022 tab\tend",
        "\u00FE\u00FFlead",
        "\u00EF\u00BB\u00BFlead",
        "line1\r\nline2",
        "x\u0080y\u00ADz\u00A0",
    ];

    private static PdfDocument NewPopulationDocument(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Timestamp = Pinned, DocumentId = PinnedId };
        doc.AddPage();
        return doc;
    }

    private static byte[] BuildPopulationDocument(string group, string text)
    {
        switch (group)
        {
            case "info":
                {
                    using var doc = NewPopulationDocument(PdfConformance.PdfA2b);
                    doc.Info.Title = text;
                    doc.Info.Author = text;
                    doc.Info.Subject = text;
                    doc.Info.Keywords = text;
                    doc.Info.Creator = text;
                    doc.Info.Producer = text;
                    return Save(doc);
                }

            case "lang":
                {
                    using var doc = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId, Tagged = true, Language = text };
                    doc.AddPage();
                    var root = new PdfStructElem("Document") { Language = text };
                    root.AddChild(new PdfStructElem("Figure") { AltText = text, Language = text });
                    doc.RegisterStructElem(root);
                    return Save(doc);
                }

            case "outline":
                {
                    using var doc = NewPopulationDocument(PdfConformance.None);
                    var page = doc.Pages[0];
                    doc.AddOutlineEntry(new PdfOutlineEntry { Title = text, DestPage = page, DestTop = 800 });
                    doc.AddOutlineEntry(new PdfOutlineEntry { Title = text + "!", DestPage = page, DestTop = 700, Level = 1 });
                    doc.AddPageLabelRange(0, PdfPageLabelStyle.Decimal, text);
                    return Save(doc);
                }

            case "form":
                {
                    using var doc = NewPopulationDocument(PdfConformance.None);
                    var page = doc.Pages[0];
                    doc.AddTextField(page, text, Box(700), "Hello");
                    doc.AddCheckBox(page, "cb" + text, Box(660));
                    doc.AddChoiceField(page, "ch" + text, Box(620), [text, "z"], "z");
                    doc.AddPushButton(page, "pb" + text, Box(580), "Go");
                    return Save(doc);
                }

            case "signature":
                {
                    using var doc = NewPopulationDocument(PdfConformance.None);
                    var options = new SignaturePlaceholderOptions
                    {
                        SignerName = text,
                        Reason = text,
                        Location = text,
                        ContactInfo = text,
                        SigningTime = Pinned,
                    };
                    return doc.PrepareForSigning(options);
                }

            case "intent":
                {
                    using var doc = NewPopulationDocument(PdfConformance.PdfA2b);
                    doc.SetPdfAOutputIntent(CmykIccProfile.Bytes, 4, text, text + "!");
                    return Save(doc);
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(group), group, null);
        }
    }

    private static readonly string[] PopulationGroups = ["info", "lang", "outline", "form", "signature", "intent"];

    private static IEnumerable<(string Label, Func<byte[]> Build)> Population()
    {
        foreach (var group in PopulationGroups)
        {
            for (var i = 0; i < PopulationTexts.Length; i++)
            {
                var text = PopulationTexts[i];
                yield return ($"{group}-{i}", () => BuildPopulationDocument(group, text));
            }
        }

        // The empty string through the members that take one.
        yield return ("info-empty", () =>
        {
            using var doc = NewPopulationDocument(PdfConformance.PdfA2b);
            doc.Info.Title = "";
            doc.Info.Author = "";
            return Save(doc);
        }
        );
        yield return ("outline-empty", () =>
        {
            using var doc = NewPopulationDocument(PdfConformance.None);
            doc.AddOutlineEntry(new PdfOutlineEntry { Title = "", DestPage = doc.Pages[0], DestTop = 800 });
            return Save(doc);
        }
        );
        yield return ("signature-empty", () =>
        {
            using var doc = NewPopulationDocument(PdfConformance.None);
            return doc.PrepareForSigning(new SignaturePlaceholderOptions { SignerName = "", SigningTime = Pinned });
        }
        );
    }

    [Fact]
    public void AWellFormedDocumentKeepsItsBytes()
    {
        var failures = new List<string>();
        var count = 0;
        foreach (var (label, build) in Population())
        {
            count++;
            var hash = Convert.ToHexString(SHA256.HashData(build()));
            if (!BaseHashes.TryGetValue(label, out var recorded))
                failures.Add($"        [\"{label}\"] = \"{hash}\",");
            else if (recorded != hash)
                failures.Add($"{label}: hash {hash} differs from the one recorded on 57ac17d5, {recorded}");
        }

        Assert.True(count >= 40, $"The population holds {count} documents.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal(count, BaseHashes.Count);
    }

    // SHA-256 of each document saved by the writers at 57ac17d5, before the encoders changed.
    // Re-recorded for #742, which writes the XMP packet begin attribute as EF BB BF, and, for the
    // signature-* hashes, for #743, which dropped the closing apostrophe of the /M date. info-8 and
    // lang-8 were re-recorded for #747: their text holds a carriage return, which the XMP packet now
    // writes as &#xD;.
    private static readonly Dictionary<string, string> BaseHashes = new(StringComparer.Ordinal)
    {
        ["info-0"] = "A829E116E9FA878D30636D60C235FF5AF33DEE5D4BC3A3618BFF19811D7FF108",
        ["info-1"] = "AA018E763DB87A28ED60986C6F5A663B7F4C1D9846F9B8EF422451F018C23007",
        ["info-2"] = "3993012D88B1C02ED39B6C8F4A36683E3C3BE86674DF078A02C75D1A984A8478",
        ["info-3"] = "28824C4301AD9160E3DBD56A3E0DF6605FAF3C92B2B48F853C7488E752146D89",
        ["info-4"] = "DAB592987D558A8851B7B4805726CEAFD2DE19BA2D0864D50ABCD68FB5310D39",
        ["info-5"] = "C66348BB4A1545D06629CE4A182D4B0317352460B639EB239AEA267C6CB6356C",
        ["info-6"] = "2F50B800F7E96C34D5238E206560859B2ECAA7812E47E1BFD1C211745E07D6E1",
        ["info-7"] = "5A8C6469A91B1C54A42667B905D97F1106141D4151D3180E8210E4315FD2384B",
        ["info-8"] = "9361B6988959E3546CD82B22CCDC4537C6E14A7A51D5CD4EC3833F87276C4453",
        ["info-9"] = "2B0EBB0382A756F5061861A02314227F7A59A0C611190E0BCCC476F78EF4CFE4",
        ["lang-0"] = "6995AA4D1BA19FA592F1D4545D8A2D046D3EECEBFF39D63306EC631BA8CB4CF9",
        ["lang-1"] = "1A4705684F4EE6B0642C62C63CF7FCD44A02FB690018E5317D3B7A38D4DF48B4",
        ["lang-2"] = "D88B2B55F2FE09A3ECB1B54E97B4D2FFEA569F0F176D00047BF8F0E0685FBD6A",
        ["lang-3"] = "7576A006737ECA6534E6D437F0A493AFD11298140A9B582F820CA495A99D1E7D",
        ["lang-4"] = "7FD838A7DC4233588619A665E9C382E37FB944DA0B6E38F81E2F23725961EF45",
        ["lang-5"] = "7538902B5DC83530B9EEF98B93D3A26A8052E339323614C142FB8AD3C334FD43",
        ["lang-6"] = "BC05D7FE1887BE6759700EB1633A5DA54BD64578AC568C7D1694F84C0A8E19A5",
        ["lang-7"] = "E2DB77008F68EBB8C48B7E1B995505E3885CB0EE58A0A8CAA2414CEC7AC94D9B",
        ["lang-8"] = "1AF650F402B3CC5F93009D54C4483AD62A2A08908EAF07BFB70A710A692CC09E",
        ["lang-9"] = "3FC77E3E519C3AD71E824E58307B9268FB9882D097FE469F18ED9ABC820AC2AD",
        ["outline-0"] = "B08A18B492DF7AD560EFD4748786297CD62A3CACADADF2FA09340ECF5EF78B7C",
        ["outline-1"] = "2AD94E537707FE4082388205603322E20D0E3C27F1722B4979CBD9A60DCBA230",
        ["outline-2"] = "2EC1E7ABC75BB2789E7D9CBD22AA77FB658F97849A4D6F0648E42FA679EE465E",
        ["outline-3"] = "94C9DEBB893A06E8755D391EEE5711B0D4A93DAAF9A83BB67A361D6F2981F672",
        ["outline-4"] = "85994C147B53B1C391E1BB775AF91DD76E6EA03DBFEAE65A38C2486DDC07E29B",
        ["outline-5"] = "ADA7FDA0A39B250CD7241E2E0C05B20CBE3F4ED09158A9B074D6E6866108D6EC",
        ["outline-6"] = "1C8A2DAFD487C35289F62081199C2B20538F561071057E9BD41FCD12D8FBC01D",
        ["outline-7"] = "A6CCE3FE15F738FA71941BACA7E47A3FCDE9FAFC950B014423E6F05232B7EB75",
        ["outline-8"] = "79AFD92D99D809B20E70E07FDC87DE148E54C8225BB5F0C6416CFF6334C6BDF2",
        ["outline-9"] = "85C57C06DFDEEA53792F2BF6EAE2686E3984BB8FBD7FB3B7CF99AA59A4BEC2B3",
        ["form-0"] = "9C304BB5CB1932ECDB604383EF86E27DC8D558905D2BF99A8E24487360568EB5",
        ["form-1"] = "54EA5D8A5417465D6DC7533521B562FB718C4D96676E9AAB02DC3E6C8E78F96B",
        ["form-2"] = "72659EF7E1A27FF6E985FAF287E698936D0E36E84553F6C89A0264431B3FB266",
        ["form-3"] = "CFF9B4087DBD0FE3202181AC9F4E727A5884BB436006679A12106DC2B18A102D",
        ["form-4"] = "BABDED6DE9DB094BAA02220B7A6899241B0ACCA2FBAD4E057F4BB2ED18B4E41D",
        ["form-5"] = "55E06D010D106ADA6124FBD882376F527C7D6018F8C245E42635B38497FE9AFE",
        ["form-6"] = "48665344709545F4456A923315F81E4BE976F9D5AAA1FFA7C7EFFD610FD1EDE0",
        ["form-7"] = "54B95ED8E9059C3C7B0DE85722EE963754A43A5540876C684F70F18236BD31EA",
        ["form-8"] = "42C39663EC76AC6C4BC3A21EFC0D4C190612F746E968B36EDD018D7456B2788E",
        ["form-9"] = "E28C9EFE5903EC567010EC92CFF53BDE496AE6CE717FA3ABEFA7CEDEC3DFE3C7",
        ["signature-0"] = "BED82D773FF3C2D6696024ECCCE3BCD5006890766AB2D58C7439D9472A9B3A00",
        ["signature-1"] = "63A7A50D30E612093176C2BF89B938B14A545B6510C08FA238358222241DE0AA",
        ["signature-2"] = "F4979A6FBBC513D7E09F9A0CA8978D746226A118EDEEEB6BE3CA37C6787AF68E",
        ["signature-3"] = "BCFC55BBAFD31C8C5A40B876FDFBF36F45F715F7C7249DFAA81D4158C29B25A9",
        ["signature-4"] = "C1915EED24FF603C56241B4E3C40D7827E590035B469E02B392128890577BCFD",
        ["signature-5"] = "0AD16BA8143DE026D1240EBEBC01A4CEB20B85D5A8023E153597F4A14714A1FF",
        ["signature-6"] = "14B1363EB6B1CF814E68D8829EB7113F90B270AA131283DA334E57B8104CC8A1",
        ["signature-7"] = "A7BBA2ED9E9C20615BF7E3CE9D738F4B06184E1DF360DA3A433EAF22A1E45AFA",
        ["signature-8"] = "CA785F2F0A2FB20633B9076449393985E79BBE464B9A6D69B7C5BB796B8E22BC",
        ["signature-9"] = "499299DD552B39EF5FFFE3C7044C55203A55A72C5962256BA2BAF5AD99102A24",
        ["intent-0"] = "6054E79D66887F973F21C4860998F2EEBF6ABCCA226CD01F11852B1A7DB5774E",
        ["intent-1"] = "4340D48CF379E1C8AC87D97556EABFE81497CA289F6A1A0A6B0F74F1A87D642E",
        ["intent-2"] = "4024C952B75946FFA6CC9DB536DA4B283D566BD45A2CC13A9AE5D4B438CD561A",
        ["intent-3"] = "61F1694B19969D0E89B32178F2BB9CBE7F8316F24E9792F1F871895EF375CFC9",
        ["intent-4"] = "90A1045A669C2032B3F291F1646EDC8DE24BDC14906068A1CFCF3407B2FF3101",
        ["intent-5"] = "BD6404C8EF252687F65BEBFC281DC8CA83DBA8E45EDF82C87E7728D14EED2F1A",
        ["intent-6"] = "E558A3DEE841409BAAF7AAE0E501989E3D6B6DC385FED067D7F0FD835DF256D7",
        ["intent-7"] = "40F68E15599E1DB3870D5E4D4B6ADEFF597490C800E8E670C90A09F4C3326D4E",
        ["intent-8"] = "F69BDE07BD3EF63103A16BEA05B167BC6D868976411E8FEF2E1D868687303380",
        ["intent-9"] = "465A4A8A2EAB2BFE30C20EB8F65487A863F53A804FA72B8AF7F0AEFC406AB3E4",
        ["info-empty"] = "B571731B3FFB8548D1E71D0DE9D3FE4C2E47E2B79D526DA9D395A39519D3158F",
        ["outline-empty"] = "BFC971A1DEC2D10FABFDCEE1C70FDD3944AEECD76832D1B7A643DD9208B07AD0",
        ["signature-empty"] = "4F8E288C07B0866B98C6A9738686B4F18BE1DC0D6C8F2242C3D701E2AAD6EE65",
    };
}
