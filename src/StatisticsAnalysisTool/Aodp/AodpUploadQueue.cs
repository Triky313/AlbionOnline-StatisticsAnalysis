using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Uploads jobs one after another on a background task, so proof-of-work never runs in parallel.
/// When the queue is full the oldest pending job is dropped.
/// </summary>
public sealed class AodpUploadQueue : IDisposable
{
    private readonly IAodpUploader _uploader;
    private readonly Channel<AodpUploadJob> _channel;
    private readonly CancellationTokenSource _cts = new();

    public AodpUploadQueue(IAodpUploader uploader, int capacity = 256)
    {
        _uploader = uploader ?? throw new ArgumentNullException(nameof(uploader));
        _channel = Channel.CreateBounded<AodpUploadJob>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        }, dropped => AodpLog.Warn($"Upload queue is full, dropping upload (Identifier: {dropped.Identifier})"));

        _ = Task.Run(ConsumeAsync);
    }

    public event Action<AodpUploadJob, AodpUploadResult> Completed;

    public bool TryEnqueue(AodpUploadJob job)
    {
        return job != null && _channel.Writer.TryWrite(job);
    }

    public void Dispose()
    {
        _channel.Writer.TryComplete();
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task ConsumeAsync()
    {
        var token = _cts.Token;
        try
        {
            await foreach (var job in _channel.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                AodpUploadResult result;
                try
                {
                    result = await _uploader.UploadAsync(job, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception e)
                {
                    AodpLog.Error($"Unexpected upload error: {e.Message}");
                    result = new AodpUploadResult(false, e.Message);
                }

                try
                {
                    Completed?.Invoke(job, result);
                }
                catch (Exception e)
                {
                    AodpLog.Error($"Upload completion handler failed: {e.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Disposed.
        }
    }
}
