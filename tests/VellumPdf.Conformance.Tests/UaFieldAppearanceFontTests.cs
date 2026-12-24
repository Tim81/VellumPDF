// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Forms;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// The fonts of form field appearances under ISO 14289-1:2014, 7.21.4.1 and 7.21.7, and under
/// ISO 19005-2:2011, 6.2.11.4.1 (#882):
/// <see cref="PdfPreflight"/> and veraPDF are both asked about each file.
/// </summary>
[Collection("veraPDF")]
public sealed class UaFieldAppearanceFontTests
{
    private const string Embedding = "ISO14289-1:7.21.4.1-1";
    private const string Mapping = "ISO14289-1:7.21.7-1";

    [Theory]
    [InlineData("text", true, false)]
    [InlineData("multiline text", true, false)]
    [InlineData("hidden text", true, false)]
    [InlineData("empty text", false, false)]
    [InlineData("check box on", true, true)]
    [InlineData("check box off", true, true)]
    [InlineData("radio group", true, true)]
    [InlineData("combo box", true, false)]
    [InlineData("list box", true, false)]
    [InlineData("push button", true, false)]
    public void AFieldAppearanceIsAskedForItsFonts(string field, bool unembedded, bool unmapped)
    {
        var bytes = Saved(field);

        var found = PdfPreflight.Validate(bytes, PdfConformance.PdfUA1).Assertions.Select(a => a.RuleId).ToList();

        Assert.Equal(unembedded, found.Contains(Embedding));
        Assert.Equal(unmapped, found.Contains(Mapping));

        VeraPdf.EnsureAvailable();
        // veraPDF's CLI shim on CI mounts /tmp into its container, so the file must be there.
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-882-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, "ua1");
            Assert.Contains("profileName=\"PDF/UA-1 validation profile\"", report, StringComparison.Ordinal);
            Assert.Equal(
                unembedded,
                report.Contains("clause=\"7.21.4.1\" testNumber=\"1\" status=\"failed\"", StringComparison.Ordinal));
            Assert.Equal(
                unmapped,
                report.Contains("clause=\"7.21.7\" testNumber=\"1\" status=\"failed\"", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("text", true)]
    [InlineData("multiline text", true)]
    [InlineData("hidden text", true)]
    [InlineData("empty text", false)]
    [InlineData("check box on", true)]
    [InlineData("check box off", true)]
    [InlineData("radio group", true)]
    [InlineData("combo box", true)]
    [InlineData("list box", true)]
    [InlineData("push button", true)]
    public void UnderPdfA2AFieldAppearanceIsAskedForItsFontPrograms(string field, bool unembedded)
    {
        var bytes = Saved(field);

        var found = PdfPreflight.Validate(bytes, PdfConformance.PdfA2B).Assertions
            .Where(a => a.RuleId == "ISO19005-2:6.2.11.4.1-font-embedding");

        Assert.Equal(unembedded, found.Any());

        VeraPdf.EnsureAvailable();
        var dir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(dir, $"vellum-oracle-882a-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        try
        {
            var report = VeraPdf.Report(path, "2b");
            Assert.Contains("profileName=\"PDF/A-2b validation profile\"", report, StringComparison.Ordinal);
            Assert.Equal(
                unembedded,
                report.Contains("clause=\"6.2.11.4.1\" testNumber=\"1\" status=\"failed\"", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Tagged and with no claim: the rules are asked for by name, whatever the file claims.
    private static byte[] Saved(string field)
    {
        using var d = new PdfDocument { Tagged = true, Language = "en-US" };
        d.Info.Title = "Field fonts";
        var page = d.AddPage();
        var box = new PdfRectangle(100, 600, 300, 620);
        switch (field)
        {
            case "text" or "hidden text":
                d.AddTextField(page, "f", box, "v");
                break;
            case "multiline text":
                d.AddTextField(page, "f", box, "v\nw", new FormFieldOptions { Multiline = true });
                break;
            case "empty text":
                d.AddTextField(page, "f", box);
                break;
            case "check box on":
                d.AddCheckBox(page, "f", box, checkedState: true);
                break;
            case "check box off":
                d.AddCheckBox(page, "f", box);
                break;
            case "radio group":
                d.AddRadioButtonGroup(
                    "f", [new RadioOption(page, box, "a"), new RadioOption(page, new(100, 540, 300, 560), "b")], "a");
                break;
            case "combo box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a");
                break;
            case "list box":
                d.AddChoiceField(page, "f", box, ["a", "b"], "a", combo: false);
                break;
            default:
                d.AddPushButton(page, "f", box, "Go");
                break;
        }

        using var ms = new MemoryStream();
        d.Save(ms);
        var bytes = ms.ToArray();
        return field == "hidden text" ? Hidden(bytes) : bytes;
    }

    // The widget's /F 4 (Print) replaced by /F 2 (Hidden), in place, so that no offset moves.
    private static byte[] Hidden(byte[] bytes)
    {
        var at = Encoding.Latin1.GetString(bytes).IndexOf("/F 4", StringComparison.Ordinal);
        Assert.True(at >= 0, "the widget has no /F 4");
        bytes[at + 3] = (byte)'2';
        return bytes;
    }
}
