using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpStateTests
{
    [Test]
    public void TryTakeHistoryRequest_IdSharingSlotDoesNotConsumeCachedRequest()
    {
        var state = new AodpState();
        var request = new AodpHistoryRequest(135, 2, 1);
        Assert.That(AodpState.GetCacheIndex(8199), Is.EqualTo(AodpState.GetCacheIndex(7)));

        state.RecordHistoryRequest(7, request);

        Assert.That(state.TryTakeHistoryRequest(8199, out _), Is.False);
        Assert.That(state.TryTakeHistoryRequest(7, out var taken), Is.True);
        Assert.That(taken, Is.EqualTo(request));
        Assert.That(state.TryTakeHistoryRequest(7, out _), Is.False);
    }

    [Test]
    public void TryTakeHistoryRequest_NewerRequestReplacesMissedOneInSameSlot()
    {
        var state = new AodpState();
        var newer = new AodpHistoryRequest(200, 1, 0);

        state.RecordHistoryRequest(7, new AodpHistoryRequest(135, 2, 1));
        state.RecordHistoryRequest(8199, newer);

        Assert.That(state.TryTakeHistoryRequest(7, out _), Is.False);
        Assert.That(state.TryTakeHistoryRequest(8199, out var taken), Is.True);
        Assert.That(taken, Is.EqualTo(newer));
    }
}
