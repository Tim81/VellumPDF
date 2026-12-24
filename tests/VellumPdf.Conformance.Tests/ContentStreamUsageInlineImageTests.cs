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

    // The page's resources name two property lists: /MC0 with /MCID 3 and /MC1 with /MCID 4.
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

    // The sequence after the point shows that the scan went on and that the point used up its list.
    [Theory]
    [InlineData("/Tag /MC0 DP", new[] { "MC0", "MC1" })]
    [InlineData("/Tag << /MCID 0 >> DP", new[] { "MC1" })]
    public void APointAfterTheImageKeepsItsList(string point, string[] named)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(Image + point + " /P /MC1 BDC EMC");

        var read = Assert.Single(usage.MarkedContentSequences);
        Assert.Equal(("P", 4), (read.Tag, read.Mcid));
        Assert.Equal(named, usage.UsedPropertiesNames.Order(StringComparer.Ordinal));
    }

    // {I} is the image. A dictionary is used up by the operator it precedes, whatever that is.
    [Theory]
    [InlineData("/P << /MCID 0 >> BDC EMC /Artifact /MC0 BDC EMC", "P 0, Artifact 3")]
    [InlineData("/P BMC EMC {I}/Artifact BMC EMC /P /MC0 BDC EMC", "P , Artifact , P 3")]
    [InlineData("/X << /MCID 5 >> n /P /MC0 BDC EMC", "P 3")]
    public void SequencesEachReadTheirOwnList(string content, string read)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(content.Replace("{I}", Image, StringComparison.Ordinal));

        Assert.Equal(read, string.Join(", ", usage.MarkedContentSequences.Select(s => $"{s.Tag} {s.Mcid}")));
    }
}
