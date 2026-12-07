using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpLocationTests
{
    private const string IslandGuid = "0a1b2c3d-4e5f-6071-8293-a4b5c6d7e8f9";

    [TestCase("3005", "3005")]
    [TestCase(" 3005 ", "3005")]
    [TestCase("3005,", "3005")]
    [TestCase(" 3005, ", "")]
    [TestCase("3005.", "3005")]
    [TestCase("12", "")]
    [TestCase("1234567", "")]
    [TestCase("BLACKBANK-2311", "BLACKBANK-2311")]
    [TestCase("3003-HellDen", "3003-HellDen")]
    [TestCase("3005-Auction2", "3005-Auction2")]
    [TestCase("island-player-abc", "island-player-abc")]
    [TestCase("@PLAYER-ISLAND-abc", "@PLAYER-ISLAND-abc")]
    [TestCase("PortalCity", "")]
    [TestCase("", "")]
    [TestCase(null, "")]
    public void Normalize_ReturnsExpectedLocation(string? input, string expected)
    {
        Assert.That(AodpLocation.Normalize(input), Is.EqualTo(expected));
    }

    [Test]
    public void Normalize_IslandGuid_IsCanonicalized()
    {
        Assert.That(AodpLocation.Normalize($"0000-xyz@island@{IslandGuid}"), Is.EqualTo($"@ISLAND@{IslandGuid}"));
    }

    [TestCase("", AodpLocationValidity.NotSet)]
    [TestCase(null, AodpLocationValidity.NotSet)]
    [TestCase("3005", AodpLocationValidity.Valid)]
    [TestCase("BLACKBANK-2311", AodpLocationValidity.Valid)]
    [TestCase("1006-HellDen", AodpLocationValidity.Valid)]
    [TestCase("3005-Auction2", AodpLocationValidity.Valid)]
    [TestCase("@ISLAND@" + IslandGuid, AodpLocationValidity.Invalid)]
    [TestCase("island-player-abc", AodpLocationValidity.Invalid)]
    public void Validate_ReturnsExpectedValidity(string? locationId, AodpLocationValidity expected)
    {
        Assert.That(AodpLocation.Validate(locationId), Is.EqualTo(expected));
    }
}
