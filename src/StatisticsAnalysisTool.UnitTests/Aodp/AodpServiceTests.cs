using NUnit.Framework;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using StatisticsAnalysisTool.Aodp;
using StatisticsAnalysisTool.Enumerations;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpServiceTests
{
    private const short Join = 2;
    private const short GetGameServerByCluster = 17;
    private const short AuctionGetOffers = 81;
    private const short AuctionGetRequests = 82;
    private const short AuctionGetItemAverageStats = 95;
    private const short GoldMarketGetAverageInfo = 250;

    private const string Order = "{\"Id\":1,\"ItemTypeId\":\"T4_BAG\",\"UnitPriceSilver\":10000,\"Amount\":2,\"AuctionType\":\"offer\"}";

    private RecordingUploader _uploader;
    private AodpUploadQueue _queue;
    private ServerLocation _server;
    private bool _enabled;

    [SetUp]
    public void SetUp()
    {
        _uploader = new RecordingUploader();
        _queue = new AodpUploadQueue(_uploader);
        _server = ServerLocation.Europe;
        _enabled = true;
    }

    [TearDown]
    public void TearDown()
    {
        _queue.Dispose();
    }

    private AodpService CreateService()
    {
        return new AodpService(() => _server, _queue, () => _enabled, TimeSpan.Zero);
    }

    private static Dictionary<byte, object> Params(params (byte Key, object Value)[] values)
    {
        return values.ToDictionary(x => x.Key, x => x.Value);
    }

    /// <summary>Enqueues a sentinel and returns every job processed before it.</summary>
    private async Task<List<AodpUploadJob>> FlushAsync()
    {
        var sentinel = new AodpUploadJob("sentinel", "{}", AodpServer.Europe, "sentinel", 0);
        _queue.TryEnqueue(sentinel);
        await _uploader.WaitForAsync(sentinel);
        return _uploader.Jobs.TakeWhile(x => x != sentinel).ToList();
    }

    [Test]
    public async Task MarketOffers_AreUploadedWhenLocationIsKnown()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order, Order })));

        var jobs = await FlushAsync();
        Assert.That(jobs, Has.Count.EqualTo(1));
        Assert.That(jobs[0].Topic, Is.EqualTo("marketorders.ingest"));
        Assert.That(jobs[0].RecordCount, Is.EqualTo(2));
        Assert.That(jobs[0].Server, Is.EqualTo(AodpServer.Europe));
        Assert.That(jobs[0].NatsMessage, Does.Contain("\"LocationId\":\"3005\""));
        Assert.That(Guid.TryParse(jobs[0].Identifier, out _), Is.True);
    }

    [Test]
    public async Task MarketRequests_AreUploadedLikeOffers()
    {
        var service = CreateService();
        service.OnRequest(GetGameServerByCluster, Params((0, "3005-Auction2")));

        service.OnResponse(AuctionGetRequests, 0, Params((0, new List<string> { Order })));

        var jobs = await FlushAsync();
        Assert.That(jobs.Single().NatsMessage, Does.Contain("\"LocationId\":\"3005-Auction2\""));
    }

    [Test]
    public async Task MarketOrders_AreNotUploadedWithoutLocation()
    {
        var service = CreateService();

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));

        Assert.That(await FlushAsync(), Is.Empty);
        Assert.That(service.LocationValidity, Is.EqualTo(AodpLocationValidity.NotSet));
    }

    [Test]
    public async Task MarketOrders_AreNotUploadedOnIslands()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "@island@0a1b2c3d-4e5f-6071-8293-a4b5c6d7e8f9")));

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));

        Assert.That(await FlushAsync(), Is.Empty);
        Assert.That(service.LocationValidity, Is.EqualTo(AodpLocationValidity.Invalid));
    }

    [Test]
    public async Task NothingIsUploadedWhenDisabled_ButLocationIsTracked()
    {
        _enabled = false;
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));
        service.OnResponse(GoldMarketGetAverageInfo, 0, Params((0, new[] { 5000 }), (1, new long[] { 1 })));

        Assert.That(await FlushAsync(), Is.Empty);
        Assert.That(service.LocationId, Is.EqualTo("3005"));
    }

    [Test]
    public async Task NothingIsUploadedWhileServerIsUnknown()
    {
        _server = ServerLocation.Unknown;
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));

        Assert.That(await FlushAsync(), Is.Empty);
    }

    [Test]
    public async Task UnrecognizedJoinLocation_ClearsKnownLocation()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(Join, 0, Params((8, "@HIDEOUT@2306@29c344b3-2138-421d-a97c-06e29d4759ec")));
        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));

        Assert.That(await FlushAsync(), Is.Empty);
        Assert.That(service.LocationValidity, Is.EqualTo(AodpLocationValidity.NotSet));
    }

    [Test]
    public void JoinWithoutLocation_KeepsKnownLocation()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(Join, 0, Params((0, 1)));

        Assert.That(service.LocationId, Is.EqualTo("3005"));
    }

    [Test]
    public void UnrecognizedClusterLocation_DoesNotOverwriteKnownLocation()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnRequest(GetGameServerByCluster, Params((0, "garbage")));

        Assert.That(service.LocationId, Is.EqualTo("3005"));
    }

    [Test]
    public async Task MarketHistory_UsesCachedRequest()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, -121), (2, (byte) 2), (3, (byte) 1), (255, 7)));

        await service.ProcessHistoryResponseAsync(Params((0, new long[] { 3 }), (1, new long[] { 90000 }), (2, new long[] { 638000000000000000 }), (255, 7)));

        var jobs = await FlushAsync();
        Assert.That(jobs.Single().Topic, Is.EqualTo("markethistories.ingest"));
        Assert.That(jobs[0].NatsMessage, Does.StartWith("{\"AlbionId\":135,\"LocationId\":\"3005\",\"QualityLevel\":2,\"Timescale\":1,"));
    }

    [Test]
    public async Task MarketHistory_WithoutMatchingRequestIsDropped()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, 50), (2, (byte) 1), (3, (byte) 0), (255, 8)));

        await service.ProcessHistoryResponseAsync(Params((0, new long[] { 3 }), (1, new long[] { 90000 }), (2, new long[] { 1 }), (255, 9)));

        Assert.That(await FlushAsync(), Is.Empty);
    }

    [Test]
    public async Task MarketHistory_ResponseSharingCacheSlotDoesNotConsumeOtherRequest()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, 50), (2, (byte) 1), (3, (byte) 0), (255, 7)));

        await service.ProcessHistoryResponseAsync(Params((0, new long[] { 3 }), (1, new long[] { 11111 }), (2, new long[] { 1 }), (255, 8199)));
        await service.ProcessHistoryResponseAsync(Params((0, new long[] { 3 }), (1, new long[] { 90000 }), (2, new long[] { 1 }), (255, 7)));

        var jobs = await FlushAsync();
        Assert.That(jobs.Single().Topic, Is.EqualTo("markethistories.ingest"));
        Assert.That(jobs[0].NatsMessage, Does.Contain("90000").And.Not.Contain("11111"));
    }

    [Test]
    public async Task MarketHistory_ResponseWaitsForDelayedRequestSharingCacheSlot()
    {
        var service = new AodpService(() => _server, _queue, () => _enabled, TimeSpan.FromSeconds(5));
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, 50), (2, (byte) 1), (3, (byte) 0), (255, 7)));

        var pendingResponse = service.ProcessHistoryResponseAsync(Params((0, new long[] { 3 }), (1, new long[] { 22222 }), (2, new long[] { 1 }), (255, 8199)));
        await Task.Delay(100);
        Assert.That(pendingResponse.IsCompleted, Is.False);

        service.OnRequest(AuctionGetItemAverageStats, Params((1, 60), (2, (byte) 2), (3, (byte) 1), (255, 8199)));
        await pendingResponse.WaitAsync(TimeSpan.FromSeconds(5));

        var jobs = await FlushAsync();
        Assert.That(jobs.Single().NatsMessage, Does.StartWith("{\"AlbionId\":60,\"LocationId\":\"3005\",\"QualityLevel\":2,\"Timescale\":1,"));
        Assert.That(jobs[0].NatsMessage, Does.Contain("22222"));
    }

    [Test]
    public async Task MarketHistory_RequestIsConsumedOnce()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, 50), (2, (byte) 1), (3, (byte) 0), (255, 8)));
        var response = Params((0, new long[] { 3 }), (1, new long[] { 90000 }), (2, new long[] { 1 }), (255, 8));

        await service.ProcessHistoryResponseAsync(response);
        await service.ProcessHistoryResponseAsync(response);

        Assert.That(await FlushAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task GoldPrices_AreUploadedWithoutLocation()
    {
        var service = CreateService();

        service.OnResponse(GoldMarketGetAverageInfo, 0, Params((0, new[] { 5000, 5100 }), (1, new long[] { 1, 2 })));

        var jobs = await FlushAsync();
        Assert.That(jobs.Single().Topic, Is.EqualTo("goldprices.ingest"));
        Assert.That(jobs[0].NatsMessage, Is.EqualTo("{\"Prices\":[5000,5100],\"Timestamps\":[1,2]}"));
    }

    [Test]
    public async Task SuccessfulUploads_IncreaseCounters()
    {
        var service = CreateService();
        service.OnResponse(Join, 0, Params((8, "3005")));

        service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order, Order })));
        await FlushAsync();

        Assert.That(SpinWait.SpinUntil(() => service.OrdersUploaded == 2, TimeSpan.FromSeconds(5)), Is.True);
    }

    [Test]
    public async Task FailedUploads_SetLastError()
    {
        _uploader.FailWith = "HTTP Error while proving pow. returned: 500 (boom)";
        var service = CreateService();

        service.OnResponse(GoldMarketGetAverageInfo, 0, Params((0, new[] { 5000 }), (1, new long[] { 1 })));
        await FlushAsync();

        Assert.That(SpinWait.SpinUntil(() => service.LastError == _uploader.FailWith, TimeSpan.FromSeconds(5)), Is.True);
        Assert.That(service.GoldUploaded, Is.EqualTo(0));
    }

    [Test]
    public async Task HistoryResponseWhileDisabled_DoesNotConsumeCachedRequest()
    {
        var service = new AodpService(() => _server, _queue, () => _enabled, TimeSpan.FromSeconds(30));
        service.OnResponse(Join, 0, Params((8, "3005")));
        service.OnRequest(AuctionGetItemAverageStats, Params((1, 50), (2, (byte) 1), (3, (byte) 0), (255, 11)));
        var response = Params((0, new long[] { 3 }), (1, new long[] { 90000 }), (2, new long[] { 1 }), (255, 11));

        _enabled = false;
        service.OnResponse(AuctionGetItemAverageStats, 0, response);
        await Task.Delay(100);
        _enabled = true;
        await service.ProcessHistoryResponseAsync(response);

        Assert.That((await FlushAsync()).Single().Topic, Is.EqualTo("markethistories.ingest"));
    }

    [Test]
    [NonParallelizable]
    public async Task SkippedUploads_AreWrittenToLogFileOncePerReason()
    {
        var sink = new CollectingSink();
        var previousLogger = Log.Logger;
        Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        try
        {
            var service = CreateService();
            for (var i = 0; i < 3; i++)
            {
                service.OnResponse(AuctionGetOffers, 0, Params((0, new[] { Order })));
            }

            _server = ServerLocation.Unknown;
            for (var i = 0; i < 3; i++)
            {
                service.OnResponse(GoldMarketGetAverageInfo, 0, Params((0, new[] { 5000 }), (1, new long[] { 1 })));
            }

            await FlushAsync();
            Assert.That(sink.Events.Count(x => x.Level == LogEventLevel.Error), Is.EqualTo(1));
            Assert.That(sink.Events.Count(x => x.Level == LogEventLevel.Warning), Is.EqualTo(1));
        }
        finally
        {
            Log.Logger = previousLogger;
        }
    }

    [Test]
    [NonParallelizable]
    public async Task FailingUploads_AreWrittenToLogFileOncePerOutage()
    {
        var sink = new CollectingSink();
        var previousLogger = Log.Logger;
        Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        try
        {
            _uploader.FailWith = "HTTP Error while proving pow. returned: 502 (bad gateway)";
            var service = CreateService();
            for (var i = 0; i < 3; i++)
            {
                service.OnResponse(GoldMarketGetAverageInfo, 0, Params((0, new[] { 5000 }), (1, new long[] { 1 })));
            }

            await FlushAsync();
            Assert.That(SpinWait.SpinUntil(() => service.LastError != null, TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(sink.Events.Count(x => x.Level == LogEventLevel.Error), Is.EqualTo(1));
        }
        finally
        {
            Log.Logger = previousLogger;
        }
    }

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly List<LogEvent> _events = [];

        public IReadOnlyList<LogEvent> Events
        {
            get
            {
                lock (_events)
                {
                    return _events.ToList();
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (_events)
            {
                _events.Add(logEvent);
            }
        }
    }

    private sealed class RecordingUploader : IAodpUploader
    {
        private readonly object _lock = new();
        private readonly Dictionary<AodpUploadJob, TaskCompletionSource> _waiters = [];

        public List<AodpUploadJob> Jobs { get; } = [];
        public string? FailWith { get; set; }

        public Task WaitForAsync(AodpUploadJob job)
        {
            lock (_lock)
            {
                if (Jobs.Contains(job))
                {
                    return Task.CompletedTask;
                }

                var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters[job] = tcs;
                return tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }

        public Task<AodpUploadResult> UploadAsync(AodpUploadJob job, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                Jobs.Add(job);
                if (_waiters.Remove(job, out var tcs))
                {
                    tcs.SetResult();
                }
            }

            return Task.FromResult(FailWith == null || job.Topic == "sentinel"
                ? new AodpUploadResult(true, null)
                : new AodpUploadResult(false, FailWith));
        }
    }
}
