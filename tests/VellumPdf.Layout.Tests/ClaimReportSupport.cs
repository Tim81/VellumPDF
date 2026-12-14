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
}
