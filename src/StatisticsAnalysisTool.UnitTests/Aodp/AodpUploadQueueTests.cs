using NUnit.Framework;
using StatisticsAnalysisTool.Aodp;
using StatisticsAnalysisTool.Enumerations;

namespace StatisticsAnalysisTool.UnitTests.Aodp;

[TestFixture]
public class AodpUploadQueueTests
{
    private static AodpUploadJob Job(string id)
    {
        return new AodpUploadJob("goldprices.ingest", "{}", AodpServer.FromLocation(ServerLocation.Europe), id, 1);
    }

    [Test]
    public async Task Queue_ContinuesAfterFailedUpload()
    {
        var uploader = new ScriptedUploader(failIdentifiers: ["a"]);
        using var queue = new AodpUploadQueue(uploader);
        var completed = new List<(string, bool)>();
        var done = new TaskCompletionSource();
        queue.Completed += (job, result) =>
        {
            lock (completed)
            {
                completed.Add((job.Identifier, result.Success));
                if (completed.Count == 2)
                {
                    done.TrySetResult();
                }
            }
        };

        queue.TryEnqueue(Job("a"));
        queue.TryEnqueue(Job("b"));

        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(completed, Is.EqualTo(new[] { ("a", false), ("b", true) }));
    }

    [Test]
    public async Task Queue_DropsOldestPendingJobWhenFull()
    {
        var uploader = new ScriptedUploader(failIdentifiers: []);
        uploader.Gate = new TaskCompletionSource();
        using var queue = new AodpUploadQueue(uploader, capacity: 2);
        var done = new TaskCompletionSource();
        queue.Completed += (_, _) =>
        {
            if (uploader.Processed.Count == 3)
            {
                done.TrySetResult();
            }
        };

        queue.TryEnqueue(Job("1"));
        await uploader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(queue.TryEnqueue(Job("2")), Is.True);
        Assert.That(queue.TryEnqueue(Job("3")), Is.True);
        Assert.That(queue.TryEnqueue(Job("4")), Is.True);
        uploader.Gate!.SetResult();

        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(uploader.Processed, Is.EqualTo(new[] { "1", "3", "4" }));
    }

    [Test]
    public async Task DisablingUpload_ClearsPendingJobsAndCancelsRunningUpload()
    {
        var enabled = true;
        var uploader = new ScriptedUploader(failIdentifiers: []);
        uploader.Gate = new TaskCompletionSource();
        using var queue = new AodpUploadQueue(uploader, () => enabled);
        var completed = new List<string>();
        var done = new TaskCompletionSource();
        queue.Completed += (job, _) =>
        {
            lock (completed)
            {
                completed.Add(job.Identifier);
            }

            if (job.Identifier == "4")
            {
                done.TrySetResult();
            }
        };

        queue.TryEnqueue(Job("1"));
        await uploader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        queue.TryEnqueue(Job("2"));
        queue.TryEnqueue(Job("3"));

        enabled = false;
        Assert.That(queue.Clear(), Is.EqualTo(2));

        uploader.Gate = null;
        enabled = true;
        queue.TryEnqueue(Job("4"));

        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(completed, Is.EqualTo(new[] { "4" }));
        Assert.That(uploader.Processed, Is.EqualTo(new[] { "4" }));
    }

    [Test]
    public async Task QueuedJob_IsSkippedWhenUploadIsDisabled()
    {
        var enabled = false;
        var checks = 0;
        var uploader = new ScriptedUploader(failIdentifiers: []);
        using var queue = new AodpUploadQueue(uploader, () =>
        {
            Interlocked.Increment(ref checks);
            return enabled;
        });
        var done = new TaskCompletionSource();
        queue.Completed += (_, _) => done.TrySetResult();

        queue.TryEnqueue(Job("1"));
        Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref checks) == 1, TimeSpan.FromSeconds(5)), Is.True);

        enabled = true;
        queue.TryEnqueue(Job("2"));

        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(uploader.Processed, Is.EqualTo(new[] { "2" }));
    }

    private sealed class ScriptedUploader(IReadOnlyCollection<string> failIdentifiers) : IAodpUploader
    {
        public TaskCompletionSource? Gate { get; set; }
        public TaskCompletionSource Started { get; } = new();
        public List<string> Processed { get; } = [];

        public async Task<AodpUploadResult> UploadAsync(AodpUploadJob job, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            if (Gate != null)
            {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            lock (Processed)
            {
                Processed.Add(job.Identifier);
            }

            return failIdentifiers.Contains(job.Identifier)
                ? new AodpUploadResult(false, "failed")
                : new AodpUploadResult(true, null);
        }
    }
}
