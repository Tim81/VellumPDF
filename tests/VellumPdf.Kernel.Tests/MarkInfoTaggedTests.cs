// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Reader;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// <c>/MarkInfo</c> says that a file conforms to Tagged PDF conventions (ISO 32000-1, Table 321),
/// so the writer adds it to a tagged document only (#766).
/// </summary>
public sealed class MarkInfoTaggedTests
{
    public enum WritePath
    {
        Save,
        SaveAsync,
        Linearized,
        ObjectStreams,
        PrepareForSigning,
    }

    public static TheoryData<PdfConformance, bool, bool, WritePath> Cells()
    {
        var data = new TheoryData<PdfConformance, bool, bool, WritePath>();
        foreach (var claim in Enum.GetValues<PdfConformance>())
            foreach (var tagged in (bool[])[false, true])
                foreach (var registered in (bool[])[false, true])
                    foreach (var path in Enum.GetValues<WritePath>())
                        data.Add(claim, tagged, registered, path);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public async Task MarkInfoAndTheStructureTreeAreWrittenForATaggedDocumentOnly(
        PdfConformance claim, bool tagged, bool registered, WritePath path)
    {
        var isTagged = tagged || claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1;
        using var doc = NewDocument(claim);
        doc.Tagged = tagged;
        if (registered)
            RegisterParagraph(doc);

        AssertCatalog(await Write(doc, path), isTagged);
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    public async Task TaggedClearedBeforeTheSaveWritesNeither(PdfConformance claim)
    {
        using var doc = NewDocument(claim);
        doc.Tagged = true;
        RegisterParagraph(doc);
        doc.Tagged = false;

        AssertCatalog(await Write(doc, WritePath.Save), tagged: false);
    }

    // The claim at the save decides, not the claim the element was registered under.
    [Theory]
    [InlineData(PdfConformance.PdfA2a, PdfConformance.PdfA2b, false)]
    [InlineData(PdfConformance.PdfUA1, PdfConformance.PdfA2b, false)]
    [InlineData(PdfConformance.None, PdfConformance.PdfA2a, true)]
    [InlineData(PdfConformance.PdfA2b, PdfConformance.PdfA2a, true)]
    public async Task AClaimChangedBeforeTheSaveDecides(PdfConformance before, PdfConformance after, bool isTagged)
    {
        using var doc = NewDocument(before);
        RegisterParagraph(doc);
        doc.Conformance = after;

        AssertCatalog(await Write(doc, WritePath.Save), isTagged);
    }

    // A file from elsewhere may say Marked true without a structure tree. SaveDecrypted keeps the
    // catalog it reads.
    [Fact]
    public async Task SaveDecryptedKeepsTheMarkInfoItReads()
    {
        using var source = NewDocument(PdfConformance.None);
        source.CatalogExtraEntries = new PdfDictionary().Set(
            new PdfName("MarkInfo"), new PdfDictionary().Set(new PdfName("Marked"), PdfBoolean.True));
        source.Encrypt(new PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
        var encrypted = await Write(source, WritePath.Save);

        using var reader = PdfReader.Open(encrypted, new PdfReaderOptions { Password = "u" });
        using var ms = new MemoryStream();
        reader.SaveDecrypted(ms);

        using var saved = PdfReader.Open(ms.ToArray());
        var markInfo = Assert.IsType<PdfDictionary>(saved.ResolveValue(saved.Catalog.Get(new PdfName("MarkInfo"))!));
        Assert.Equal(PdfBoolean.True, markInfo.Get(new PdfName("Marked")));
        Assert.Null(saved.Catalog.Get(new PdfName("StructTreeRoot")));
    }

    private static PdfDocument NewDocument(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "MarkInfo";
        return doc;
    }

    // Adds the page too when the document is not tagged, where RegisterStructElem ignores the element.
    private static void RegisterParagraph(PdfDocument doc)
    {
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        canvas.Finish();
        doc.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = mcid });
    }

    private static async Task<byte[]> Write(PdfDocument doc, WritePath path)
    {
        if (doc.Pages.Count == 0)
            doc.AddPage();
        if (path == WritePath.PrepareForSigning)
            return doc.PrepareForSigning(new SignaturePlaceholderOptions());

        doc.Linearize = path == WritePath.Linearized;
        doc.UseObjectStreams = path == WritePath.ObjectStreams;
        using var ms = new MemoryStream();
        if (path == WritePath.SaveAsync)
            await doc.SaveAsync(ms, TestContext.Current.CancellationToken);
        else
            doc.Save(ms);
        return ms.ToArray();
    }

    private static void AssertCatalog(byte[] pdf, bool tagged)
    {
        using var reader = PdfReader.Open(pdf);
        var markInfo = reader.Catalog.Get(new PdfName("MarkInfo"));
        var tree = reader.Catalog.Get(new PdfName("StructTreeRoot"));
        if (!tagged)
        {
            Assert.Null(markInfo);
            Assert.Null(tree);
            return;
        }

        Assert.NotNull(tree);
        var dictionary = Assert.IsType<PdfDictionary>(reader.ResolveValue(markInfo!));
        Assert.Equal(["Marked"], dictionary.Entries.Select(e => e.Key.Value));
        Assert.Equal(PdfBoolean.True, dictionary.Get(new PdfName("Marked")));
    }
}
