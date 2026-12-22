// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The documents the claim-report tests (#767, #748, #749) build, and the two ways they read a
/// saved file: a SHA-256 of its bytes, and the Hn structure types in the order they are written.
/// </summary>
internal static class ClaimReportSupport
{
    internal static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    internal static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>
    /// A document with the claim, the title and the language a PDF/UA-1 save needs, and one embedded
    /// style, so the only thing to report is what a test adds.
    /// </summary>
    internal static (Document Doc, TextStyle Style) Headings(PdfConformance claim, bool strict = false)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.Language ??= "en-US";
        doc.Info.Title ??= "Claim report";
        doc.StrictDiagnostics = strict;
        return (doc, new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 });
    }

    /// <summary>One heading per level, text "h0", "h1" and so on in the order given.</summary>
    internal static Document WithLevels(PdfConformance claim, int[] levels, bool strict = false)
    {
        var (doc, style) = Headings(claim, strict);
        for (var i = 0; i < levels.Length; i++)
            doc.Add(new Heading("h" + i, style) { Level = levels[i] });
        return doc;
    }

    /// <summary>The structure types <c>H1</c> to <c>H6</c> of the saved file, in file order.</summary>
    internal static string[] HeadingTypes(byte[] pdf) =>
        [.. Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/S\s*/(H\d)\b").Select(m => m.Groups[1].Value)];

    /// <summary>
    /// A PDF/UA-1 document with exactly the title and language given, which may be null, and the
    /// elements <paramref name="add"/> puts in it.
    /// </summary>
    internal static Document TitleAndLanguage(
        string? title, string? language, Action<Document, TextStyle> add, bool strict = false)
    {
        var doc = FontReportSupport.NewDocument(PdfConformance.PdfUA1);
        doc.Info.Title = title;
        doc.Language = language;
        doc.StrictDiagnostics = strict;
        add(doc, new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 });
        return doc;
    }

    /// <summary>Whether the saved file holds a <c>dc:title</c> element, which is what 7.1 asks for.</summary>
    internal static bool HasDcTitle(byte[] pdf) => System.Text.Encoding.Latin1.GetString(pdf).Contains("<dc:title>", StringComparison.Ordinal);

    /// <summary>Whether the saved file holds a <c>/Lang</c> key anywhere. A document whose elements
    /// declare no language has one only in its catalog.</summary>
    internal static bool HasLangKey(byte[] pdf) => Regex.IsMatch(System.Text.Encoding.Latin1.GetString(pdf), @"/Lang\s*[(<]");

    /// <summary>A document with the claim, a title, and one paragraph; the languages are the ones given.</summary>
    internal static Document WithLanguages(PdfConformance claim, string? documentLanguage, string? paragraphLanguage)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.Info.Title = "Language";
        doc.Language = documentLanguage;
        doc.Add(new Paragraph("text", new TextStyle { FontRef = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes), FontSize = 12 })
        {
            Language = paragraphLanguage,
        });
        return doc;
    }
}
