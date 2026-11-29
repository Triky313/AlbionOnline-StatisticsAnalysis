using NUnit.Framework;
using StatisticsAnalysisTool.Enumerations;
using StatisticsAnalysisTool.Network;

namespace StatisticsAnalysisTool.UnitTests.Network;

[TestFixture]
public class AlbionServerRegistryTests
{
    [TestCase("5.188.125.56", ServerLocation.America)]
    [TestCase("85.234.70.0", ServerLocation.America)]
    [TestCase("85.234.70.71", ServerLocation.America)]
    [TestCase("85.234.70.255", ServerLocation.America)]
    [TestCase("85.234.69.255", ServerLocation.Unknown)]
    [TestCase("85.234.71.0", ServerLocation.Unknown)]
    [TestCase("193.169.238.81", ServerLocation.Europe)]
    [TestCase("5.45.187.1", ServerLocation.Asia)]
    public void GetBySourceIp_ReturnsExpectedRegion(string sourceIp, ServerLocation expectedRegion)
    {
        Assert.That(AlbionServerRegistry.GetBySourceIp(sourceIp).ServerLocation, Is.EqualTo(expectedRegion));
    }
}