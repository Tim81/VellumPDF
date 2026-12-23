// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The oracle tests name the rules a file fails through <see cref="FontReportSupport.FailedRules"/>.
/// This holds it to a file that does fail: a pattern that matched nothing would leave their lists
/// empty, and a failure would not say which rule it was.
/// </summary>
public sealed class VeraPdfFailedRulesTests
{
    [Fact]
    public void AFileThatFailsNamesTheRuleByClauseAndTestNumber()
    {
        using var doc = new Document();
        doc.Add(new Paragraph("text", new TextStyle { Font = Standard14.Helvetica, FontSize = 10 }));

        var report = FontReportSupport.VeraPdf("ua1", FontReportSupport.Save(doc));

        // ISO 14289-1, 7.21.4.1: the font is not embedded.
        Assert.Contains("7.21.4.1-1", FontReportSupport.FailedRules(report));
    }
}
