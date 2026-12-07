using NUnit.Framework;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using StatisticsAnalysisTool.Aodp;
using StatisticsAnalysisTool.Diagnostics;
using StatisticsAnalysisTool.Enumerations;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
[NonParallelizable]
public class AodpConsoleDiagnosticsTests
{
    private CollectingSink _sink = null!;
    private ILogger _previousLogger = null!;

    [SetUp]
    public void SetUp()
    {
        _sink = new CollectingSink();
        _previousLogger = Log.Logger;
        Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(_sink).CreateLogger();
    }

    [TearDown]
    public void TearDown()
    {
        Log.Logger = _previousLogger;
        DebugConsole.Configure(null);
    }

    [Test]
    public void ConsoleLogFilter_HidesRegularLogsInAodpOnlyMode()
    {
        Log.Debug("Cluster change started; combat mob cache reset");

        DebugConsole.Configure("-aodp");
        Assert.That(AodpLog.ShouldWriteToConsoleSink(_sink.Events.Single()), Is.False);

        DebugConsole.Configure("-events 1");
        Assert.That(AodpLog.ShouldWriteToConsoleSink(_sink.Events.Single()), Is.True);
    }

    [Test]
    public void ConsoleLogFilter_HidesAodpFileLogsWithoutAodpMode()
    {
        AodpLog.Error("Error in Pow Get request: boom");

        DebugConsole.Configure(null);

        Assert.That(AodpLog.ShouldWriteToConsoleSink(_sink.Events.Single()), Is.False);
    }

    [Test]
    public void StatusText_ExplainsThatUploadIsDisabled()
    {
        using var queue = new AodpUploadQueue(new NoopUploader());
        var service = new AodpService(() => ServerLocation.Asia, queue, () => false);
        service.OnResponse(2, 0, new Dictionary<byte, object> { [8] = "1002" });

        var status = service.GetStatusText();

        Assert.That(status, Does.Contain("disabled"));
        Assert.That(status, Does.Contain("Save"));
        Assert.That(status, Does.Contain("East (Asia)"));
        Assert.That(status, Does.Contain("1002"));
    }

    [Test]
    public void StatusText_ReportsEnabledStateAndMissingLocation()
    {
        using var queue = new AodpUploadQueue(new NoopUploader());
        var service = new AodpService(() => ServerLocation.Unknown, queue, () => true);

        var status = service.GetStatusText();

        Assert.That(status, Does.Contain("enabled"));
        Assert.That(status, Does.Contain("server: not detected"));
        Assert.That(status, Does.Contain("location: not set"));
    }

    [Test]
    public void ProcessingErrors_AreReportedAsAodpErrors()
    {
        using var queue = new AodpUploadQueue(new NoopUploader());
        var service = new AodpService(() => throw new InvalidOperationException("broken provider"), queue, () => true);

        Assert.DoesNotThrow(() => service.OnResponse(250, 0, new Dictionary<byte, object> { [0] = new[] { 1 }, [1] = new long[] { 1 } }));

        var error = _sink.Events.Single(x => x.Level == LogEventLevel.Error);
        Assert.That(error.RenderMessage(), Does.Contain("broken provider"));
        Assert.That(AodpLog.IsAodpEvent(error), Is.True);
    }

    private sealed class NoopUploader : IAodpUploader
    {
        public Task<AodpUploadResult> UploadAsync(AodpUploadJob job, CancellationToken cancellationToken)
        {
            return Task.FromResult(new AodpUploadResult(true, null));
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
}
