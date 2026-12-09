using NUnit.Framework;
using StatisticsAnalysisTool.Diagnostics;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
[NonParallelizable]
public class DebugConsoleAodpModeTests
{
    [TearDown]
    public void TearDown()
    {
        DebugConsole.Configure(null);
    }

    [TestCase("-aodp", true)]
    [TestCase("-AODP -events 1", true)]
    [TestCase("-events 1 -aodp", true)]
    [TestCase("-events 1", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void Configure_DetectsAodpOnlyMode(string? args, bool expected)
    {
        DebugConsole.Configure(args);

        Assert.That(DebugConsole.IsAodpOnlyMode, Is.EqualTo(expected));
    }

    [TestCase(AodpLogLevel.Debug, "DEBU")]
    [TestCase(AodpLogLevel.Info, "INFO")]
    [TestCase(AodpLogLevel.Warn, "WARN")]
    [TestCase(AodpLogLevel.Error, "ERRO")]
    public void FormatAodpLine_UsesLogrusTextLayout(AodpLogLevel level, string expectedLevel)
    {
        var time = new DateTimeOffset(2026, 12, 7, 10, 30, 5, TimeSpan.FromHours(8));

        var line = DebugConsole.FormatAodpLine(level, "Sending gold prices to ingest (Identifier: abc)", time);

        Assert.That(line, Is.EqualTo($"{expectedLevel}[2026-12-07T10:30:05+08:00] Sending gold prices to ingest (Identifier: abc)"));
    }
}
