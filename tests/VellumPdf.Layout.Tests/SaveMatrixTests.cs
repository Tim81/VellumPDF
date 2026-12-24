// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport.Matrix;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>Every cell of the save matrix on a plain Layout document.</summary>
public sealed class SaveMatrixTests
{
    private static Document Plain(PdfConformance claim)
    {
        var doc = NewDocument(claim);
        doc.Info.Title = "Save matrix";
        doc.Language = "en-US";
        doc.Add(new Paragraph("page", new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes) }));
        return doc;
    }

    // The counts are written out so that a list that lost an entry, or all of them, fails here.
    [Fact]
    public void TheMatrixListsEveryCallAndEveryCell()
    {
        Assert.Equal(250, SaveMatrix.LayoutCells().Count);
        Assert.Equal(
            Enum.GetValues<SaveCall>().Order(),
            SaveMatrix.LayoutCalls.Concat(SaveMatrix.LayoutCallsNotAvailable.Keys).Order());
        Assert.Equal(SaveMatrix.LayoutSettings.Count, SaveMatrix.LayoutSettings.Distinct().Count());
    }

    // Fails when a member appears that the matrix says is missing, so that it gets cells.
    [Fact]
    public void WhatTheMatrixCallsNotAvailableIsNotOnDocument()
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance;

        Assert.Null(typeof(Document).GetProperty("Linearize", Public));
        Assert.DoesNotContain(typeof(Document).GetMethods(Public), m => m.Name == "PrepareForSigning");
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task APlainDocument_savesOrIsRefused(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(
            Plain,
            claim,
            call,
            settings,
            outcome => Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType()),
            compareSigningWithPlain: true);

    private static Document Linking(PdfConformance claim)
    {
        var doc = Plain(claim);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), LinkUri = "https://example.com/a" };
        doc.Add(new Paragraph("linked words", style));
        var table = new TableElement();
        table.SetColumnWidths(200);
        table.AddRow().AddCell(new Cell("linked cell") { Style = style });
        table.AddRow().AddCell(new Cell([new("linked run", style)]));
        doc.Add(table);
        return doc;
    }

    // Whichever call writes the file, a UA-1 one holds the Link elements of its links and no other
    // claim does. The objects of an encrypted file are not read here.
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task ALinkingDocument_tagsItsLinkUnderPdfUa1Only(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(Linking, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            // The objects stand in the file or, with object streams, in a compressed one.
            var objects = Encoding.Latin1.GetString(outcome.Bytes) + PdfTestUtil.DecompressAllFlatStreams(outcome.Bytes);
            Assert.Equal(3, Regex.Count(objects, @"/Subtype /Link\b"));
            Assert.Equal(claim == PdfConformance.PdfUA1 ? 3 : 0, Regex.Count(objects, @"/S /Link\b"));
        }, compareSigningWithPlain: true);

    private static Document Banded(PdfConformance claim)
    {
        var doc = Plain(claim);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 9 };
        doc.Header = new RunningBand("head", style) { Rule = new BandRule(BandRulePosition.Below) };
        doc.Footer = new RunningBand("foot", style);
        return doc;
    }

    // A UA-1 file types its band artifacts whichever call writes it (ISO 14289-1, 7.8); no other claim does.
    // The content of an encrypted file is not read here: it is built before it is encrypted.
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task ABandedDocument_typesItsBandsUnderPdfUa1Only(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(Banded, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            var content = PdfTestUtil.DecompressAllFlatStreams(outcome.Bytes);
            var ua = claim == PdfConformance.PdfUA1;
            Assert.Equal(ua ? 2 : 0, Regex.Count(content, "/Artifact <</Type /Pagination /Subtype /Header>> BDC\n"));
            Assert.Equal(ua ? 1 : 0, Regex.Count(content, "/Artifact <</Type /Pagination /Subtype /Footer>> BDC\n"));
        }, compareSigningWithPlain: true);

    private static Document Splitting(PdfConformance claim)
    {
        var doc = Plain(claim);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes) };
        doc.Add(new Paragraph(string.Join('\n', Enumerable.Range(1, 80).Select(i => "line" + i)), style));
        return doc;
    }

    // Whichever call writes the file, a tagged one holds one P for the paragraph that splits, beside
    // the P of the paragraph before it (#285). The objects of an encrypted file are not read here.
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task ASplitParagraph_isOneElement(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(Splitting, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            var objects = Encoding.Latin1.GetString(outcome.Bytes) + PdfTestUtil.DecompressAllFlatStreams(outcome.Bytes);
            var tagged = claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1;
            Assert.Equal(tagged ? 2 : 0, Regex.Count(objects, @"/S /P\b"));
        });

    private static Document SplittingTable(PdfConformance claim)
    {
        var doc = Plain(claim);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes) };
        var table = new VellumPdf.Layout.Elements.Table.TableElement { DefaultCellStyle = style };
        for (var i = 0; i < 80; i++)
            table.AddRow().AddCell("row" + i);
        doc.Add(table);
        return doc;
    }

    // Whichever call writes the file, a tagged one holds one Table for a table that splits (#285).
    [Theory]
    [MemberData(nameof(SaveMatrix.LayoutCells), MemberType = typeof(SaveMatrix))]
    public Task ASplitTable_isOneElement(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunLayout(SplittingTable, claim, call, settings, outcome =>
        {
            Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType());
            if (outcome.Refusal is not null
                || (settings & (SaveSettings.Encrypt | SaveSettings.EncryptWithoutExtract)) != 0)
            {
                return;
            }

            var objects = Encoding.Latin1.GetString(outcome.Bytes) + PdfTestUtil.DecompressAllFlatStreams(outcome.Bytes);
            var tagged = claim is PdfConformance.PdfA2a or PdfConformance.PdfUA1;
            Assert.Equal(tagged ? 1 : 0, Regex.Count(objects, @"/S /Table\b"));
            Assert.Equal(tagged ? 80 : 0, Regex.Count(objects, @"/S /TR\b"));
        });
}
