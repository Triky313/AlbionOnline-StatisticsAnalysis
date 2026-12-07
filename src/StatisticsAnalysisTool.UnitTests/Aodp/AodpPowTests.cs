using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpPowTests
{
    // Vector produced by the albiondata-client Go implementation of solvePow.
    private const string GoKey = "f3b1c2d4e5a6978812345678";
    private const string GoWanted = "011000110011";
    private const string GoSolution = "85bed7e276377e9540f92f26b80abd3a";

    [TestCase("0011")]
    [TestCase("0110")]
    [TestCase("00110011")]
    public void Solve_ReturnsSolutionAcceptedByIsSolution(string wanted)
    {
        var solution = AodpPow.Solve("some-key", wanted, CancellationToken.None);

        Assert.That(solution, Has.Length.EqualTo(32));
        Assert.That(AodpPow.IsSolution("some-key", wanted, solution), Is.True);
    }

    [Test]
    public void IsSolution_AcceptsGoReferenceVector()
    {
        Assert.That(AodpPow.IsSolution(GoKey, GoWanted, GoSolution), Is.True);
    }

    [Test]
    public void IsSolution_RejectsTamperedGoReferenceVector()
    {
        var tampered = "95bed7e276377e9540f92f26b80abd3a";

        Assert.That(AodpPow.IsSolution(GoKey, GoWanted, tampered), Is.False);
    }

    [Test]
    public void Solve_HonorsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // "0101" can never match: every hex character's ASCII code starts with 0011 or 0110.
        Assert.Throws<OperationCanceledException>(() => AodpPow.Solve("k", "0101", cts.Token));
    }
}
