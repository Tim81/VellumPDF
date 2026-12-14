// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Annotations;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Reader;
using VellumPdf.TestSupport;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Pins the bytes of the document catalog as <see cref="PdfDocument.Save(Stream)"/> and
/// <see cref="PdfDocument.PrepareForSigning"/> write it (#606). The two paths build the catalog in
/// separate blocks of <c>PdfDocument</c> and they do not agree. <c>Save</c> writes <c>/AcroForm</c>
/// only for a document with form fields, and after <c>/StructTreeRoot</c>; the signing path always
/// writes one, because it holds the signature field, and puts it straight after <c>/Metadata</c>.
/// <c>Save</c> also reserves the output-intent objects before the outline tree and the signing path
/// reserves them after it, so a document with both an outline and a PDF/A claim numbers them
/// differently on each path. A refactor that merges the blocks has to keep every one of those
/// bytes, so each classic-xref configuration below is pinned twice: by the SHA-256 of the whole
/// file, normalised as described below, and by the exact text of the catalog object.
/// </summary>
/// <remarks>
/// <para>
/// Reproducibility needs two pins. <see cref="PdfDocument.Timestamp"/> fixes the XMP, the file
/// identifier and the dates; <see cref="SignaturePlaceholderOptions.SigningTime"/> fixes the
/// signature dictionary's <c>/M</c>, which otherwise defaults to the wall clock.
/// </para>
/// <para>
/// The hash is taken over a normalised file, so it does not move with the runtime's Deflate
/// output, which the library does not control, and a changed compressed size moves every later
/// offset.
/// <see cref="Normalise"/> inflates every <c>/FlateDecode</c> stream, sets its
/// <c>/Length</c> to the inflated length, and replaces what depends on a byte offset or on a
/// compressed size: the cross-reference entries, <c>startxref</c>, the trailer or
/// cross-reference stream <c>/Prev</c> offset (not an outline item's <c>/Prev N 0 R</c>), the
/// linearization dictionary's <c>/L</c>, <c>/H</c>, <c>/E</c> and <c>/T</c> (its <c>/O</c> and
/// <c>/N</c> stay pinned), and the contents of a hint stream or a cross-reference stream.
/// Everything else is hashed as written, so object order, object numbers, every dictionary key
/// and every stream's decoded content stay pinned; what the normalisation drops,
/// <c>qpdf --check</c> checks in the same file. One hash therefore serves both target frameworks.
/// </para>
/// <para>
/// An encrypted file has no hash here: the file key, the <c>/U</c> and <c>/O</c> salts and every
/// initialisation vector come from the system random number generator, so the same document saved
/// twice differs in content and can differ in length. Its catalog object and trailer are stable,
/// and are pinned structurally instead.
/// </para>
/// </remarks>
public sealed class CatalogGoldenTests
{
    private static readonly DateTimeOffset Pinned = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// One configuration's expected output: the SHA-256 (upper-case hex) of the normalised file,
    /// and the exact catalog object text (<see langword="null"/> where the catalog sits inside an
    /// object stream and has no plain text).
    /// </summary>
    private sealed record Golden(string Sha, string? CatalogText);

    // The catalog object text is Latin-1 as written; "þÿ\0e\0n" is the UTF-16BE string for "en".
    private static readonly Dictionary<string, Golden> SaveGoldens = new()
    {
        ["plain"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "328F31141D7599CAB93FAC49C0B3F82B7A404A1528FCB837D5B48C5C56D83839",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n>>\nendobj"),
        ["outline"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "535E0683D7DF790FBA8C85E57A99E3FAFC950801BE9C006C40BC75E11908E1D4",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n/Outlines 8 0 R\n/PageMode /UseOutlines\n>>\nendobj"),
        ["tagged"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "58028600E3892C21E2C8DABD77A30DF0C5716D2344F141E524542DC2676E87A9",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 9 0 R\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 7 0 R\n>>\nendobj"),
        ["pdfa2u"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "011788B3DD9EB9A8EB780EF521EE87ACD1231BB6A9467C9ED36B40E3AAFFAD53",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [8 0 R]\n>>\nendobj"),
        ["pdfua1"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "D5FAA8FF9CC31449684FF78F0CBD5E50D34CB064C4BE36C9D15479012FC85F72",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 9 0 R\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 7 0 R\n/OutputIntents [11 0 R]\n/Lang (\u00FE\u00FF\0e\0n)\n/ViewerPreferences <<\n/DisplayDocTitle true\n>>\n>>\nendobj"),
        ["form"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "9245501158FFC8E27689B3A63464C8EE4F12CDC2675924A7C6C4AD3A7D6675A5",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 10 0 R\n/AcroForm <<\n/Fields [9 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 6 0 R\n/ZaDb 7 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n>>\n>>\nendobj"),
        ["lang"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "8A7AB49F52AA073A239B0AF3E6E328EFD1F664764F35663E3BD2EE0A7098C0B0",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n/Lang (\u00FE\u00FF\0e\0n)\n>>\nendobj"),
        ["everything"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "0AA80155427BBAC0EBCABF906D23B9255BF8E0AACA23A22E66065364A12E416C",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 13 0 R\n/Outlines 17 0 R\n/PageMode /UseOutlines\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 7 0 R\n/AcroForm <<\n/Fields [12 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 9 0 R\n/ZaDb 10 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n>>\n/OutputIntents [15 0 R]\n/Lang (\u00FE\u00FF\0e\0n)\n/ViewerPreferences <<\n/DisplayDocTitle true\n>>\n>>\nendobj"),
        ["outline-pdfa2u"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "EBAA38FC658CF2AA23378CDFDFE4EE6DB5A144F9C6F6B8269EF975A67551C4B9",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n/Outlines 10 0 R\n/PageMode /UseOutlines\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [8 0 R]\n>>\nendobj"),
        ["form-pdfa2u"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "F992180C274D8F7AE0FF04A81129B68BEFF55602C66633E29CB23F063AA7EE97",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 10 0 R\n/MarkInfo <<\n/Marked true\n>>\n/AcroForm <<\n/Fields [9 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 6 0 R\n/ZaDb 7 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n>>\n/OutputIntents [12 0 R]\n>>\nendobj"),
        ["navigation"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "6865555D7F8A6F03CBF8C3BF0E7B3CEB52990556D6DFA11FECB38DDA8BFA72B1",
            "11 0 obj\n<<\n/Type /Catalog\n/Pages 9 0 R\n/Metadata 13 0 R\n/Names <<\n/Dests <<\n/Names [(chap-1) 14 0 R (end) 15 0 R]\n>>\n>>\n/PageLabels <<\n/Nums [0 <<\n/S /r\n>> 2 <<\n/S /D\n>>]\n>>\n>>\nendobj"),
        ["navigation-pdfa2u"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "7B9410C20CF6B6FD2F6EA47605038576FD326F9C9FE530A449AEC7F5968D21C5",
            "11 0 obj\n<<\n/Type /Catalog\n/Pages 9 0 R\n/Metadata 13 0 R\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [15 0 R]\n/Names <<\n/Dests <<\n/Names [(chap-1) 16 0 R (end) 17 0 R]\n>>\n>>\n/PageLabels <<\n/Nums [0 <<\n/S /r\n>> 2 <<\n/S /D\n>>]\n>>\n>>\nendobj"),
        ["linearized"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "021136EBDF73D160637F2A9CC3523CE758C51D78FA3FDE7AC49C639D5E684D60",
            "2 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 5 0 R\n>>\nendobj"),
        ["objstm"] = new(
            // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
            "98954E3BCC8B2AFC3F7FF6EF5FB8AC2C266BC98B59A8A8D4C8080ACF9E1C3BDC",
            null),
    };

    private static readonly Dictionary<string, Golden> SignGoldens = new()
    {
        ["plain"] = new(
            "3B4B3EE0E2F34DB935EF7DAF7E941EA75F719C34CBB7213ACBEC94346CDE4ADA",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 8 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n>>\nendobj"),
        ["outline"] = new(
            "522CD9379961F57A84C168ED90F33876C76F34F0B50D4B9F02C2D235076CE5E9",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 8 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/Outlines 10 0 R\n/PageMode /UseOutlines\n>>\nendobj"),
        ["tagged"] = new(
            "4409C995087CB9F4DBCAE4F32418018211C7FC0E81FA74E2E6FD7E9B9B2362DC",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 11 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 9 0 R\n>>\nendobj"),
        ["pdfa2u"] = new(
            "620094367F8C8CD2851266FB5751339C15022D4DD1757C02E72C2263BFBA36B4",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 8 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [10 0 R]\n>>\nendobj"),
        ["pdfua1"] = new(
            "4389CF58097058AE58E6C06CFE05067A4BBA1D7C86A0FEAF8AE4A46A54AC4E1E",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 11 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 9 0 R\n/OutputIntents [13 0 R]\n/Lang (\u00FE\u00FF\0e\0n)\n/ViewerPreferences <<\n/DisplayDocTitle true\n>>\n>>\nendobj"),
        ["form"] = new(
            "6A221B3B281F3A748B2E5A06193B13C6F1E94CB3A8EE648B169BEEC30864C6C8",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 12 0 R\n/AcroForm <<\n/Fields [11 0 R 7 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 8 0 R\n/ZaDb 9 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n/SigFlags 3\n>>\n>>\nendobj"),
        ["lang"] = new(
            "2D509F050EA6FDB859A4C0CDB00493055FE54520D60376DA13ABFE4EF2668395",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 8 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/Lang (\u00FE\u00FF\0e\0n)\n>>\nendobj"),
        ["everything"] = new(
            "3D7A5B21E762C207E869F11EE40753FF45DA494CB6AA62D4A9429792A7691D40",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 15 0 R\n/AcroForm <<\n/Fields [14 0 R 7 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 11 0 R\n/ZaDb 12 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n/SigFlags 3\n>>\n/Outlines 17 0 R\n/PageMode /UseOutlines\n/MarkInfo <<\n/Marked true\n>>\n/StructTreeRoot 9 0 R\n/OutputIntents [19 0 R]\n/Lang (\u00FE\u00FF\0e\0n)\n/ViewerPreferences <<\n/DisplayDocTitle true\n>>\n>>\nendobj"),
        ["form-pdfa2u"] = new(
            "3F857281769097FE62A640F2ABA0C95BB7DD34DC8B22CD2AC08D859B21A7CCC5",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 12 0 R\n/AcroForm <<\n/Fields [11 0 R 7 0 R]\n/NeedAppearances false\n/DR <<\n/Font <<\n/Helv 8 0 R\n/ZaDb 9 0 R\n>>\n>>\n/DA (/Helv 0 Tf 0 g)\n/SigFlags 3\n>>\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [14 0 R]\n>>\nendobj"),
        ["navigation"] = new(
            "D6018E7EC92F7CFD1D26523C6B9B722EA7D157427E5BA41236A1A5C5B332C704",
            "11 0 obj\n<<\n/Type /Catalog\n/Pages 9 0 R\n/Metadata 15 0 R\n/AcroForm <<\n/Fields [13 0 R]\n/SigFlags 3\n>>\n/Names <<\n/Dests <<\n/Names [(chap-1) 16 0 R (end) 17 0 R]\n>>\n>>\n/PageLabels <<\n/Nums [0 <<\n/S /r\n>> 2 <<\n/S /D\n>>]\n>>\n>>\nendobj"),
        ["navigation-pdfa2u"] = new(
            "6015DE0B7D639A22ACCCFB2FFA326B3B896E6B401D41EB5A2969B6FEA9CE8BDA",
            "11 0 obj\n<<\n/Type /Catalog\n/Pages 9 0 R\n/Metadata 15 0 R\n/AcroForm <<\n/Fields [13 0 R]\n/SigFlags 3\n>>\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [17 0 R]\n/Names <<\n/Dests <<\n/Names [(chap-1) 18 0 R (end) 19 0 R]\n>>\n>>\n/PageLabels <<\n/Nums [0 <<\n/S /r\n>> 2 <<\n/S /D\n>>]\n>>\n>>\nendobj"),
        ["outline-pdfa2u"] = new(
            "B341CCFCF743F98D1D3F28CCE7B04320C86436CC8D31BF6D350A30391E984694",
            "5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 8 0 R\n/AcroForm <<\n/Fields [7 0 R]\n/SigFlags 3\n>>\n/Outlines 10 0 R\n/PageMode /UseOutlines\n/MarkInfo <<\n/Marked true\n>>\n/OutputIntents [12 0 R]\n>>\nendobj"),
    };

    public static TheoryData<string> SaveConfigurations => [.. SaveGoldens.Keys];

    public static TheoryData<string> SaveConfigurationsWithPlainCatalog => [.. SaveGoldens.Where(kv => kv.Value.CatalogText is not null).Select(kv => kv.Key)];

    public static TheoryData<string> SignConfigurations => [.. SignGoldens.Keys];

    private static PdfDocument Build(string configuration)
    {
        var document = new PdfDocument { Timestamp = Pinned };
        document.Info.Title = "T";
        var page = document.AddPage();
        switch (configuration)
        {
            case "plain":
                break;
            case "outline":
                document.AddOutlineEntry(new PdfOutlineEntry { Title = "A", DestPage = page, DestTop = 700 });
                break;
            case "tagged":
                document.Tagged = true;
                break;
            case "pdfa2u":
                document.Conformance = PdfConformance.PdfA2u;
                break;
            case "pdfua1":
                document.Conformance = PdfConformance.PdfUA1;
                document.Tagged = true;
                document.Language = "en";
                break;
            case "form":
                document.AddTextField(page, "f1", new PdfRectangle(10, 10, 100, 30));
                break;
            case "lang":
                // /Lang with no conformance level: written whenever Language is set.
                document.Language = "en";
                break;
            case "everything":
                // Every optional catalog key in one dictionary, so the order of any two shows.
                document.AddOutlineEntry(new PdfOutlineEntry { Title = "A", DestPage = page, DestTop = 700 });
                document.AddTextField(page, "f1", new PdfRectangle(10, 10, 100, 30));
                document.Conformance = PdfConformance.PdfUA1;
                document.Tagged = true;
                document.Language = "en";
                break;
            case "outline-pdfa2u":
                // The one configuration in which the two paths number the output-intent object
                // differently.
                document.AddOutlineEntry(new PdfOutlineEntry { Title = "A", DestPage = page, DestTop = 700 });
                document.Conformance = PdfConformance.PdfA2u;
                break;
            case "form-pdfa2u":
                // A form under an untagged PDF/A level: the output intent is numbered with the
                // form's objects, and /AcroForm sits at a different place on each path.
                document.AddTextField(page, "f1", new PdfRectangle(10, 10, 100, 30));
                document.Conformance = PdfConformance.PdfA2u;
                break;
            case "navigation":
            case "navigation-pdfa2u":
                // Named destinations, a link by name and two label ranges (#262): four pages, so
                // the ranges and the destinations land on different ones.
                var more = Enumerable.Range(0, 3).Select(_ => document.AddPage()).ToArray();
                document.AddPageLabelRange(0, PdfPageLabelStyle.LowerRoman);
                document.AddPageLabelRange(2, PdfPageLabelStyle.Decimal);
                document.AddNamedDestination("chap-1", more[1], 0, 700);
                document.AddNamedDestination("end", more[2], 10, 20);
                document.RegisterLinkAnnotation(page, new PdfLinkAnnotation { Rect = new PdfRectangle(10, 10, 60, 30), DestName = "chap-1" });
                if (configuration == "navigation-pdfa2u")
                    document.Conformance = PdfConformance.PdfA2u;
                break;
            case "linearized":
                document.Linearize = true;
                break;
            case "objstm":
                document.UseObjectStreams = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(configuration), configuration, null);
        }
        return document;
    }

    private static byte[] Save(string configuration)
    {
        using var ms = new MemoryStream();
        Build(configuration).Save(ms);
        return ms.ToArray();
    }

    private static byte[] Sign(string configuration, Action<PdfDocument>? tweak = null)
    {
        var document = Build(configuration);
        tweak?.Invoke(document);
        return document.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    // An object whose dictionary is followed by a stream. The dictionary may not cross an endobj
    // or a stream keyword, so it is always the one dictionary of one object.
    private static readonly Regex StreamObject = new(
        @"(?<head>\d+ 0 obj\n)(?<dict><<(?:(?!\nstream\n|endobj).)*?>>)(?<mid>\nstream\n)(?<data>.*?)(?<tail>\nendstream)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>
    /// The file with everything that depends on the runtime's compressor removed, as the type
    /// remarks describe, as Latin-1 text (one char per byte).
    /// </summary>
    private static string Normalise(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        text = StreamObject.Replace(text, m =>
        {
            var dictionary = m.Groups["dict"].Value;
            if (!dictionary.Contains("/FlateDecode", StringComparison.Ordinal))
                return m.Value;
            string inflated;
            if (Regex.IsMatch(dictionary, @"/S \d+"))
                inflated = "<hint stream>";
            else if (dictionary.Contains("/Type /XRef", StringComparison.Ordinal))
                inflated = "<cross-reference stream>";
            else
                inflated = Inflate(Encoding.Latin1.GetBytes(m.Groups["data"].Value));
            dictionary = Regex.Replace(dictionary, @"/Length \d+", "/Length " + inflated.Length);
            dictionary = dictionary.Replace("/Filter /FlateDecode", "/Filter /FlateDecode (inflated)", StringComparison.Ordinal);
            return m.Groups["head"].Value + dictionary + m.Groups["mid"].Value + inflated + m.Groups["tail"].Value;
        });
        text = Regex.Replace(text, @"\d{10} (\d{5}) ([nf])", "# $1 $2");
        text = Regex.Replace(text, @"startxref\n\d+", "startxref\n#");
        text = Regex.Replace(text, @"/Prev \d+(?!\d| 0 R)", "/Prev #");
        text = Regex.Replace(text, @"/L \d+ /H \[\d+ \d+\] /O (\d+) /E \d+ /N (\d+) /T \d+", "/L # /H [# #] /O $1 /E # /N $2 /T #");
        return text;
    }

    // The library writes the empty zlib stream for an empty body, so a zero-length body is not
    // output of this library; the guard keeps the helper total for hand-built input.
    private static string Inflate(byte[] data)
    {
        if (data.Length == 0)
            return string.Empty;
        using var input = new MemoryStream(data);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return Encoding.Latin1.GetString(output.ToArray());
    }

    internal static string NormalisedSha256(byte[] pdf) => Sha256(Encoding.Latin1.GetBytes(Normalise(pdf)));

    private static string CatalogObject(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var matches = Regex.Matches(text, @"\d+ 0 obj\n<<\n/Type /Catalog\n.*?\nendobj", RegexOptions.Singleline);
        Assert.Single(matches);
        return matches[0].Value;
    }

    private static void AssertMatches(string label, Golden golden, byte[] first, byte[] second)
    {
        var shaFirst = NormalisedSha256(first);
        var shaSecond = NormalisedSha256(second);
        Assert.True(shaFirst == shaSecond, $"{label}: two builds in one process differ after normalising ({shaFirst} vs {shaSecond}); a golden cannot be pinned.");
        Assert.True(golden.Sha == shaFirst, $"{label}: expected normalised sha256 {golden.Sha}, computed {shaFirst}.");
    }

    [Theory]
    [MemberData(nameof(SaveConfigurations))]
    public void Save_matchesTheGoldenBytes(string configuration)
        => AssertMatches("Save " + configuration, SaveGoldens[configuration], Save(configuration), Save(configuration));

    [Theory]
    [MemberData(nameof(SignConfigurations))]
    public void PrepareForSigning_matchesTheGoldenBytes(string configuration)
        => AssertMatches("PrepareForSigning " + configuration, SignGoldens[configuration], Sign(configuration), Sign(configuration));

    [Theory]
    [MemberData(nameof(SaveConfigurationsWithPlainCatalog))]
    public void Save_catalogObjectIsWrittenInTheExpectedKeyOrder(string configuration)
        => Assert.Equal(SaveGoldens[configuration].CatalogText, CatalogObject(Save(configuration)));

    [Theory]
    [MemberData(nameof(SignConfigurations))]
    public void PrepareForSigning_catalogObjectIsWrittenInTheExpectedKeyOrder(string configuration)
        => Assert.Equal(SignGoldens[configuration].CatalogText, CatalogObject(Sign(configuration)));

    [Fact]
    public void PrepareForSigning_ignoresLinearize()
    {
        // The signing path writes one fixed layout; the flag is accepted and has no effect (a
        // shared catalog builder must not make the signing catalog vary with it, #606).
        var plain = Sign("plain");
        var linearized = Sign("plain", d => d.Linearize = true);
        Assert.True(Sha256(plain) == Sha256(linearized), "Linearize changed the signing path's bytes.");
        Assert.True(SignGoldens["plain"].Sha == NormalisedSha256(linearized), $"computed {NormalisedSha256(linearized)}");
    }

    [Fact]
    public void Save_withObjectStreams_keepsTheCatalogKeysInOrder()
    {
        // The catalog is compressed into an object stream, so there is no plain text to compare;
        // read it back and assert key order and every value.
        var pdf = Save("objstm");
        Assert.DoesNotContain("/Type /Catalog", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);

        var catalog = PdfReader.Open(pdf).Catalog;
        Assert.Equal(["Type", "Pages", "Metadata"], catalog.Entries.Select(e => e.Key.Value).ToArray());
        Assert.Equal(new PdfName("Catalog"), catalog.Get(PdfName.Type));
        var pages = Assert.IsType<PdfIndirectReference>(catalog.Get(PdfName.Pages));
        var metadata = Assert.IsType<PdfIndirectReference>(catalog.Get(new PdfName("Metadata")));
        Assert.Equal(3, pages.ObjectNumber);
        Assert.Equal(6, metadata.ObjectNumber);
    }

    // The catalog builder's seam (#606): one entry, appended last, on both paths.
    private static PdfDictionary ExtraEntry() => new PdfDictionary().Set(new PdfName("Extra"), new PdfInteger(7));

    private static string WithoutExtra(string catalogText)
        => catalogText.Replace("/Extra 7\n", string.Empty, StringComparison.Ordinal);

    [Theory]
    [InlineData("plain")]
    [InlineData("everything")]
    [InlineData("outline-pdfa2u")]
    public void Save_catalogBuilderSeam_appendsTheEntryLast(string configuration)
    {
        var document = Build(configuration);
        document.CatalogExtraEntries = ExtraEntry();
        using var ms = new MemoryStream();
        document.Save(ms);
        var text = CatalogObject(ms.ToArray());
        Assert.EndsWith("/Extra 7\n>>\nendobj", text, StringComparison.Ordinal);
        Assert.Equal(SaveGoldens[configuration].CatalogText, WithoutExtra(text));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("everything")]
    [InlineData("outline-pdfa2u")]
    public void PrepareForSigning_catalogBuilderSeam_appendsTheEntryLast(string configuration)
    {
        var text = CatalogObject(Sign(configuration, d => d.CatalogExtraEntries = ExtraEntry()));
        Assert.EndsWith("/Extra 7\n>>\nendobj", text, StringComparison.Ordinal);
        Assert.Equal(SignGoldens[configuration].CatalogText, WithoutExtra(text));
    }

    [Fact]
    public void Save_catalogBuilderSeam_reachesACatalogInAnObjectStream()
    {
        var document = Build("objstm");
        document.CatalogExtraEntries = ExtraEntry();
        using var ms = new MemoryStream();
        document.Save(ms);
        var catalog = PdfReader.Open(ms.ToArray()).Catalog;
        Assert.Equal(["Type", "Pages", "Metadata", "Extra"], catalog.Entries.Select(e => e.Key.Value).ToArray());
        Assert.Equal(7, Assert.IsType<PdfInteger>(catalog.Get(new PdfName("Extra"))).Value);
    }

    [Fact]
    public void Save_afterAPreconditionRefusal_writesOnceAndMatchesTheGolden()
    {
        // A null stream is refused before the document is marked written, so the retry saves.
        var document = Build("outline-pdfa2u");
        Assert.Throws<ArgumentNullException>(() => document.Save(null!));
        using var ms = new MemoryStream();
        document.Save(ms);
        Assert.Equal(SaveGoldens["outline-pdfa2u"].Sha, NormalisedSha256(ms.ToArray()));
    }

    [Fact]
    public void PrepareForSigning_afterAPreconditionRefusal_writesOnceAndMatchesTheGolden()
    {
        var document = Build("outline-pdfa2u");
        Assert.Throws<ArgumentOutOfRangeException>(
            () => document.PrepareForSigning(new SignaturePlaceholderOptions { SignaturePage = -1, SigningTime = Pinned }));
        var pdf = document.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
        Assert.Equal(SignGoldens["outline-pdfa2u"].Sha, NormalisedSha256(pdf));
    }

    [Fact]
    public void Save_withEncryption_keepsTheCatalogObjectAndTrailer()
    {
        // No hash: see the type remarks. The catalog holds no string, so its text is not
        // encrypted and is stable; so are the object count and the /Encrypt reference.
        var document = Build("plain");
        document.Encrypt(new PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
        using var ms = new MemoryStream();
        document.Save(ms);
        var pdf = ms.ToArray();

        Assert.Equal("5 0 obj\n<<\n/Type /Catalog\n/Pages 3 0 R\n/Metadata 6 0 R\n>>\nendobj", CatalogObject(pdf));
        var text = Encoding.Latin1.GetString(pdf);
        var trailer = text[text.LastIndexOf("trailer\n", StringComparison.Ordinal)..];
        Assert.Contains("/Size 8\n/Root 5 0 R\n/Info 4 0 R\n", trailer, StringComparison.Ordinal);
        Assert.Contains("/Encrypt 7 0 R\n", trailer, StringComparison.Ordinal);

        var catalog = PdfReader.Open(pdf, new PdfReaderOptions { Password = "u" }).Catalog;
        Assert.Equal(["Type", "Pages", "Metadata"], catalog.Entries.Select(e => e.Key.Value).ToArray());
        Assert.Equal(3, Assert.IsType<PdfIndirectReference>(catalog.Get(PdfName.Pages)).ObjectNumber);
        Assert.Equal(6, Assert.IsType<PdfIndirectReference>(catalog.Get(new PdfName("Metadata"))).ObjectNumber);
    }

    [Theory]
    [MemberData(nameof(SaveConfigurations))]
    public void Save_passesQpdfCheck(string configuration) => AssertQpdfCheckClean(Save(configuration), password: null);

    [Theory]
    [MemberData(nameof(SignConfigurations))]
    public void PrepareForSigning_passesQpdfCheck(string configuration) => AssertQpdfCheckClean(Sign(configuration), password: null);

    [Fact]
    public void Save_withEncryption_passesQpdfCheck()
    {
        var document = Build("plain");
        document.Encrypt(new PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
        using var ms = new MemoryStream();
        document.Save(ms);
        AssertQpdfCheckClean(ms.ToArray(), password: "u");
    }

    // Asserts the exit code (qpdf exits 2 for an error and 3 for a warning) and qpdf's own
    // verdict line, so a change to either shows here.
    private static void AssertQpdfCheckClean(byte[] pdf, string? password)
    {
        var dir = Path.Combine(Path.GetTempPath(), "vellum_catalog_golden_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "catalog.pdf");
            File.WriteAllBytes(path, pdf);
            List<string> args = password is null ? ["--check", path] : ["--password=" + password, "--check", path];
            ExternalTool.TryRun("qpdf", args, out var exit, out var stdout, out var stderr, out var timedOut);
            Assert.False(timedOut);
            Assert.True(exit == 0, $"qpdf --check exit {exit}\n{stdout}\n{stderr}");
            Assert.Contains("No syntax or stream encoding errors found", stdout);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
