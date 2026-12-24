// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>A rectangle is judged by its numbers as the file holds them, to five decimals.</summary>
public sealed class IsOffPageTests
{
    [Theory]
    [InlineData(99.9999999, true)]
    [InlineData(100, true)]
    [InlineData(99.9999, false)]
    public void ARectangleThatIsWrittenOnTheEdgeIsOffThePage(double left, bool off) =>
        Assert.Equal(off, PdfDocument.IsOffPage(new PdfRectangle(left, 10, 120, 20), new PdfRectangle(0, 0, 100, 100)));
}
