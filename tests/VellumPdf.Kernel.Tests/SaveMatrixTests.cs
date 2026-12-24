// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.TestSupport.Matrix;

namespace VellumPdf.Kernel.Tests;

/// <summary>Every cell of the save matrix on a plain Kernel document.</summary>
public sealed class SaveMatrixTests
{
    private static PdfDocument Plain(PdfConformance claim)
    {
        var doc = new PdfDocument { Conformance = claim, Language = "en-US" };
        doc.Info.Title = "Save matrix";
        var font = doc.UseTrueTypeFont(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf")));
        var glyphs = new ushort[4];
        var count = font.GetGlyphIds("page", glyphs);
        for (var i = 0; i < 2; i++)
        {
            var canvas = new PdfCanvas(doc.AddPage());
            canvas.BeginText().SetFontByName(font.ResourceName, 12).SetTextMatrix(1, 0, 0, 1, 72, 720)
                .ShowGlyphs(glyphs.AsSpan(0, count)).EndText();
            canvas.Finish();
        }

        return doc;
    }

    // The counts are written out so that a list that lost an entry, or all of them, fails here.
    [Fact]
    public void TheMatrixListsEveryCallAndEveryCell()
    {
        Assert.Equal(405, SaveMatrix.KernelCells().Count);
        Assert.Equal(
            Enum.GetValues<SaveCall>().Order(),
            SaveMatrix.KernelCalls.Concat(SaveMatrix.KernelCallsNotAvailable.Keys).Order());
        Assert.Equal(SaveMatrix.KernelSettings.Count, SaveMatrix.KernelSettings.Distinct().Count());
        Assert.Equal(Enum.GetValues<PdfConformance>().Order(), SaveMatrix.Claims.Order());
    }

    // Fails when a member appears that the matrix says is missing, so that it gets cells.
    [Fact]
    public void WhatTheMatrixCallsNotAvailableIsNotOnPdfDocument()
    {
        var saves = typeof(PdfDocument).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name is "Save" or "SaveAsync")
            .ToList();

        Assert.Equal(2, saves.Count);
        Assert.All(saves, m => Assert.Equal(typeof(Stream), m.GetParameters()[0].ParameterType));
    }

    [Theory]
    [MemberData(nameof(SaveMatrix.KernelCells), MemberType = typeof(SaveMatrix))]
    public Task APlainDocument_savesOrIsRefused(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(
            Plain,
            claim,
            call,
            settings,
            outcome => Assert.Equal(SaveMatrix.ExpectedRefusal(claim, call, settings), outcome.Refusal?.GetType()),
            compareSigningWithPlain: true);

    [Theory]
    [InlineData(PdfConformance.None, SaveCall.Save, SaveSettings.None)]
    [InlineData(PdfConformance.None, SaveCall.Save, SaveSettings.Linearize)]
    [InlineData(PdfConformance.None, SaveCall.Save, SaveSettings.ObjectStreams)]
    [InlineData(PdfConformance.None, SaveCall.Save, SaveSettings.Encrypt)]
    [InlineData(PdfConformance.None, SaveCall.Sign, SaveSettings.None)]
    [InlineData(PdfConformance.None, SaveCall.SignLta, SaveSettings.None)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.Save, SaveSettings.None)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.Save, SaveSettings.Linearize)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.Save, SaveSettings.ObjectStreams)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.Save, SaveSettings.Encrypt)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.Sign, SaveSettings.None)]
    [InlineData(PdfConformance.PdfUA1, SaveCall.SignLta, SaveSettings.None)]
    public Task APlainDocument_passesQpdfCheck(PdfConformance claim, SaveCall call, SaveSettings settings) =>
        SaveMatrix.RunKernel(Plain, claim, call, settings, outcome =>
        {
            // Assert on the text: qpdf exits 0 with a warning.
            var output = outcome.QpdfCheck();
            Assert.Contains("No syntax or stream encoding errors found", output);
            Assert.DoesNotContain("WARNING", output);
        });
}
