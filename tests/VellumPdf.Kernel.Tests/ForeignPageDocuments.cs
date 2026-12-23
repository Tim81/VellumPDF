// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Forms;

namespace VellumPdf.Kernel.Tests;

/// <summary>The documents <see cref="ForeignPageTests"/> builds: one that is saved, and another that lends it a page.</summary>
internal static class ForeignPageDocuments
{
    internal static readonly DateTimeOffset Pinned = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    internal static readonly string[] Paths = ["Save", "SaveAsync", "PrepareForSigning", "Linearize", "ObjectStreams"];

    internal static readonly string[] FieldKinds =
        ["text", "check", "choice", "button", "radioForeignFirst", "radioForeignLast", "radioAllForeign"];

    internal static PdfDocument New(PdfConformance claim = PdfConformance.None, bool tagged = false)
    {
        var d = new PdfDocument
        {
            Timestamp = Pinned,
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            Conformance = claim,
            Language = "en",
        };
        d.Info.Title = "t";
        if (tagged || claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1)
            d.Tagged = true;
        return TestFormFont.WhenClaimed(d);
    }

    /// <summary>The lending document. It has six pages, so that another document's object numbers name objects in it.</summary>
    internal static (PdfDocument Document, PdfPage Page) Lender(PdfConformance claim = PdfConformance.None, bool tagged = false)
    {
        var d = New(claim, tagged);
        var page = d.AddPage();
        for (var i = 0; i < 5; i++)
            d.AddPage();
        return (d, page);
    }

    /// <summary>
    /// Adds the field of <paramref name="kind"/> named after it. A radio group's "foreign" buttons go on
    /// <paramref name="other"/> and the rest on <paramref name="own"/>.
    /// </summary>
    internal static void AddField(PdfDocument d, string kind, PdfPage own, PdfPage other, string? name = null)
    {
        name ??= kind;
        var rect = new PdfRectangle(10, 10, 110, 30);
        var second = new PdfRectangle(10, 50, 30, 70);
        var third = new PdfRectangle(10, 90, 30, 110);
        switch (kind)
        {
            case "text":
                d.AddTextField(other, name, rect, "v");
                break;
            case "check":
                d.AddCheckBox(other, name, rect, checkedState: true);
                break;
            case "choice":
                d.AddChoiceField(other, name, rect, ["x", "y"]);
                break;
            case "button":
                d.AddPushButton(other, name, rect, "go");
                break;
            case "radioForeignFirst":
                d.AddRadioButtonGroup(name, [new RadioOption(other, second, "1"), new RadioOption(own, third, "2")]);
                break;
            case "radioForeignLast":
                d.AddRadioButtonGroup(name, [new RadioOption(own, second, "1"), new RadioOption(other, third, "2")]);
                break;
            case "radioAllForeign":
                d.AddRadioButtonGroup(name, [new RadioOption(other, second, "1"), new RadioOption(other, third, "2")]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    /// <summary>One document with one field of <paramref name="kind"/> on a page that is "own", "foreign" or "detached".</summary>
    internal static PdfDocument WithField(string kind, string where)
    {
        var d = New();
        var own = d.AddPage();
        var other = where switch
        {
            "own" => own,
            "foreign" => Lender().Page,
            _ => new PdfPage(PageSize.A4),
        };
        AddField(d, kind, own, other);
        return d;
    }

    /// <summary>A tagged document whose structure tree holds a "leaf" or a "group" element on an own page or on none.</summary>
    internal static PdfDocument WithOwnElement(string kind)
    {
        var d = New(tagged: true);
        var own = d.AddPage();
        d.RegisterStructElem(kind == "leaf"
            ? new PdfStructElem("P") { Page = own, Mcid = 0 }
            : new PdfStructElem("Sect") { Page = own });
        return d;
    }

    internal static byte[] Write(PdfDocument d, string path, MemoryStream destination)
    {
        switch (path)
        {
            case "Save":
                d.Save(destination);
                break;
            case "SaveAsync":
                d.SaveAsync(destination).GetAwaiter().GetResult();
                break;
            case "PrepareForSigning":
                return d.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
            case "Linearize":
                d.Linearize = true;
                d.Save(destination);
                break;
            case "ObjectStreams":
                d.UseObjectStreams = true;
                d.Save(destination);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(path));
        }

        return destination.ToArray();
    }

    internal static byte[] Write(PdfDocument d, string path = "Save") => Write(d, path, new MemoryStream());
}
