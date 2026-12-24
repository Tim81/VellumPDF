// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// A dictionary among the entries of an inline image is no operand of the marked-content operator
/// that follows the image (ISO 32000-2, 8.9.7 and 14.6.2).
/// </summary>
public sealed class ContentStreamUsageInlineImageTests
{
    private const string Image = "BI /W 1 /H 1 /CS /G /BPC 8 /DecodeParms << /K -1 >> ID x EI ";

    // The page's resources name one property list, /MC0, with /MCID 3.
    [Theory]
    [InlineData("/Artifact /MC0 BDC EMC", "Artifact", 3, "MC0")]
    [InlineData("/P << /MCID 0 >> BDC EMC", "P", 0, null)]
    [InlineData("/Artifact BMC EMC", "Artifact", null, null)]
    public void ASequenceAfterTheImageKeepsItsTagAndList(string sequence, string tag, int? mcid, string? named)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(Image + sequence);

        var read = Assert.Single(usage.MarkedContentSequences);
        Assert.Equal((tag, mcid), (read.Tag, read.Mcid));
        Assert.Equal(named, usage.UsedPropertiesNames.SingleOrDefault());
    }

    [Theory]
    [InlineData("/Tag /MC0 DP", "MC0")]
    [InlineData("/Tag << /MCID 0 >> DP", null)]
    public void APointAfterTheImageKeepsItsList(string point, string? named)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(Image + point);

        Assert.Empty(usage.MarkedContentSequences);
        Assert.Equal(named, usage.UsedPropertiesNames.SingleOrDefault());
    }
}
