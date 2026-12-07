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

    /// <summary>The element text the XMP writer has to produce: the XML Char production, then the five entity escapes.</summary>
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
    // The signature-* hashes were re-recorded when #743 dropped the closing apostrophe of the /M date;
    // the other hashes are untouched.
    private static readonly Dictionary<string, string> BaseHashes = new(StringComparer.Ordinal)
    {
        ["info-0"] = "BC9CF0203A4CF9490094A7E191F87D34694F8CBF5F97DDBB4A762DE6DD658533",
        ["info-1"] = "FD3653F1476DCE2374E01487D63F4C94778D3E145946908E2C7E5C5BCA4745CA",
        ["info-2"] = "A6E7DD8C562CFD1129B6390B104083A2E42BCFC627E6898F17C5A4008E7BEB81",
        ["info-3"] = "259EFBCB2B2726DA77F0E8A3EBFDFD30182A1ABA0E52DD94826A04EA8C148556",
        ["info-4"] = "4A57727A2D048B732ED162AEB53EB0D35F718AE55C5D5BFC424AF87F1B7091A6",
        ["info-5"] = "AC660C26EAE1677B1FDD15F1E552AA7004DBDA57B405674425666A052C180651",
        ["info-6"] = "F5EE9237B4E633448516624967BE735772350306F39F055CA5FF112D98602622",
        ["info-7"] = "8869DAEC48DC098EEBE828E8A5F7084F9271DEEFC89D001D24FA9DA7AE541CE9",
        ["info-8"] = "7131D8A93A156556290A19F1F8588D685898E75081549FC84CC4162218E8B560",
        ["info-9"] = "6B4620802D948DABC4ED5397AE83161855FCCBA5362C925EB35DF796F37AA32D",
        ["lang-0"] = "C762283C1E81E8E7F7B3E7C3E8F26B5EB7DE3C92831DCD4096D46196AC8723BE",
        ["lang-1"] = "9071FF467C943CF0E0D2DF9CD9ADA83F703B757FD94F5827ECE9A524127F820B",
        ["lang-2"] = "1448BF478FAF6F65DCE47837971E174E8F9D45B9B39E289F2E441181E036C072",
        ["lang-3"] = "23F10656A206898C853FD670210F4C28E925E45290EDCEA2A804100F1B283352",
        ["lang-4"] = "EC0D9883B0DA793EB92DB69CD5CBABC458B393504A2C233A957D0E9DB6391FB5",
        ["lang-5"] = "8DF3A779DE6E56E0229584FDA191EC20EB6D7C05D80AC689D714CCAAA21B0601",
        ["lang-6"] = "EAC72BA7E13B027A7EB5E6090074F6418746079799B2D97AABA7EE94ED73782D",
        ["lang-7"] = "C167696193ED99D2A1D648081034337A8C50B8FA1A3B3DB56B8BF8B807D5EDE3",
        ["lang-8"] = "85252F5CC97EE33C52EF78E8F43BCF40DCBF6F8F5DEAE17B5A27819D0406B762",
        ["lang-9"] = "4FD2E79BAC0FF038B32F68BEA4333D8A891B3685A31FDA9DB3E64DCA4AB3F416",
        ["outline-0"] = "AF5FCFCB364DB1CA963FE26B2984A36270C51E6A3923A0D5C52A7A1E9D3ACC12",
        ["outline-1"] = "14F5FD0F0490090C2636B3B10C1BD7A1D58431579AC7242A74EBD6067C2FE524",
        ["outline-2"] = "B94E2FBB80E39F8C220F7734C6A9D9F65E9D540729B5ACA520647B239BB2F224",
        ["outline-3"] = "EEBE9E98B687F411B6E3F5B980482449DE4765F842DDB68B76FBDB99DEE2B145",
        ["outline-4"] = "42D3C3129A46F9C65358C8DEDC9076D1AB366CAE9757FD312216D11348C7A1F4",
        ["outline-5"] = "B63F8B624B4520A7A261D0BBD71E720ABC2AA714B9458E4FD8FD7CEAB57B77AC",
        ["outline-6"] = "63997D71A8C06D8CB407836FAF539F4A5A78D57A0EB10D40096CD7534859144A",
        ["outline-7"] = "9996EA71DBF05357E73C8AC4EA182E7A4234F0E1C644111816ACAAB2F35A14B3",
        ["outline-8"] = "24071E31770FDC78B65F25F6CEC94F108B695CC78E9A884FF3BF3530C17F441A",
        ["outline-9"] = "E949150DB397897278A766B827F958C6BC3FE3182448445B2E007B39021C80DB",
        ["form-0"] = "84B4DD6600C7C0C39A1FACD6BFFB324C06F069A5AA4C7EBB41FEF63B18FEF1AD",
        ["form-1"] = "D992FC92FB7127E8261452BD4B631440900BE2B6E22F49290C823D6461FAC002",
        ["form-2"] = "E9C0C547977B6E11643CA286678F8E00EA013D1CCD994E4FEE1A57F242E15238",
        ["form-3"] = "F36855601ADD60710AF28CC2381201635479CBCC28E91462DE1A6CCAD572865E",
        ["form-4"] = "AD04E1081FF5308FAA93EDE44742F617BBB1C96ABD5FE224757F25CEE87206E3",
        ["form-5"] = "3A9C75B72D369D32C85F40AFA8F255885418718BDF5D82776AF8E7C36FBDFAC9",
        ["form-6"] = "833A7C4DB361DFF240370AF7FFEA3B2519E90D90C6A62912BD96861023F3DB47",
        ["form-7"] = "D646838C3BB570661D966046D515F4A46501E162DE09211B69EDABCE77EA3BB5",
        ["form-8"] = "31F37E19E61EEB65501A7BB78CF5E2F3D57D73B94436FE231439B3E96D9A9C03",
        ["form-9"] = "9A2279F94F1254BCDC964D112628702DE6899BBD377F716F43B18B6A63CC9A9F",
        ["signature-0"] = "79906E915AB2427AE86F1A8F94AA255A88F65EE3DD2D1ADB867D14D83B57BB4B",
        ["signature-1"] = "43BF40A7D3614601307D4D03012A138AD4F7CCBBE4CAC5873CB2FD9F29BB73BE",
        ["signature-2"] = "EAB4954B13F0D9D3C6F7F94D6601E88D046E5B67ECA8FB01E62E79B180A97A41",
        ["signature-3"] = "522C064E8DDDA40320169FE8A41F19972C133BF4E29C857CD834B145967FE7D7",
        ["signature-4"] = "B13E0BBAD915444C51C3D69E58DF5E428BA8E5EE1FDACB9576A6E6C4385BC0D2",
        ["signature-5"] = "043711AB8F4401D07BB22F915272DA620F5F54915CE2EF48A22B0906785318B3",
        ["signature-6"] = "C57CF9EFCE617200E9D65B6B83E1A31E2C893EC32CE223E4C41BC2BD6F2A3CEA",
        ["signature-7"] = "FDC6659196DFF1853F96818AA6D38954D6E5A4597D89F119E5E4FCC2D2DA0A10",
        ["signature-8"] = "A662ECF9572BBF493712DC01E9353486483E96D9673DC4E1D7CB8A0996E835D6",
        ["signature-9"] = "28760E85E7F92A915F0D41E29D2A1501AEF8534A349E86A13B736AB5E32A6825",
        ["intent-0"] = "6AB06976E6DB523275831445D0567D3D01CCE1E8F7C98BCBCDB228CCAE35DF9A",
        ["intent-1"] = "5F64AC56F5A9AA3D855F207509B8F883124180A977C8234973541E931EE731AC",
        ["intent-2"] = "91CFBF0133AF569CE1D4E8129E3A3644DD78B2FB5CF3E75DD8CD29149ADE8F08",
        ["intent-3"] = "86E125C4CE82C55FCBE8B62EB97075BF497B076E0D7C1DC648F674879933759C",
        ["intent-4"] = "37B431A2B75D3FE7B1C94F19638D110A89EFB37EE3585181C37D88EB9B63F17A",
        ["intent-5"] = "95FAAA6EE3531D1818CC9D171E53844F761DF54A6C40DC9AE046CAF8AFE846CF",
        ["intent-6"] = "E0FEFF22B8465240745EBC4D521541013E843C6EB8C980D762C58B9C8FFA5547",
        ["intent-7"] = "F95C116619F833671C67E9B46B54398A7297C123642DF5B00811FF8F10943FCE",
        ["intent-8"] = "A846D989F23CE0DBBD7AB624551A6FED9C3A85F67777BF5E639665A08ED554C4",
        ["intent-9"] = "993C904DD06D067B0DBEF7B7B25F78442A69F83270932CA48EB128DB674315E1",
        ["info-empty"] = "BC7EDB1A44065AC8B48F7B627A9059283EC9F2E4F79552EF57E205224BA8B04F",
        ["outline-empty"] = "F152F7B83CE786E2F855CD875F68DA92F752156A31C72684CFDF2D3EFBECD6A3",
        ["signature-empty"] = "31EB59D268BE73E8DBB4CDD4FDAD2527691E4B4B995E94B8F108C2E82802CCEA",
    };
}
