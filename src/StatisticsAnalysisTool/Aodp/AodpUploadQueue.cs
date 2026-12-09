using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Uploads jobs one after another on a background task, so proof-of-work never runs in parallel.
/// When the queue is full the oldest pending job is dropped. Like albiondata-client, which checks
/// DisableUpload right before sending, every job checks whether the upload is still enabled before it starts.
/// </summary>
public sealed class AodpUploadQueue : IDisposable
{
    private readonly IAodpUploader _uploader;
    private readonly Func<bool> _isEnabled;
    private readonly Channel<AodpUploadJob> _channel;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _lock = new();
    private CancellationTokenSource _activeUploadCts;

    public AodpUploadQueue(IAodpUploader uploader, Func<bool> isEnabled = null, int capacity = 256)
    {
        _uploader = uploader ?? throw new ArgumentNullException(nameof(uploader));
        _isEnabled = isEnabled ?? (() => true);
        _channel = Channel.CreateBounded<AodpUploadJob>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = false,
            SingleWriter = false
        }, dropped => AodpLog.Warn($"Upload queue is full, dropping upload (Identifier: {dropped.Identifier})"));

        _ = Task.Run(ConsumeAsync);
    }

    public event Action<AodpUploadJob, AodpUploadResult> Completed;

    public bool TryEnqueue(AodpUploadJob job)
    {
        return job != null && _channel.Writer.TryWrite(job);
    }

    /// <summary>
    /// Removes all pending jobs and cancels the running upload. Call it after the upload got disabled.
    /// </summary>
    /// <returns>The number of pending jobs that were removed.</returns>
    public int Clear()
    {
        lock (_lock)
        {
            _activeUploadCts?.Cancel();
        }

        var removed = 0;
        while (_channel.Reader.TryRead(out _))
        {
            removed++;
        }

        return removed;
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
                CancellationTokenSource uploadCts;
                lock (_lock)
                {
                    // Checked under the lock, so a job is either skipped here or registered in time to be cancelled by Clear.
                    if (!_isEnabled())
                    {
                        AodpLog.Info($"Upload is disabled, skipping upload (Identifier: {job.Identifier})");
                        continue;
                    }

                    uploadCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    _activeUploadCts = uploadCts;
                }

                AodpUploadResult result;
                bool cancelled;
                try
                {
                    result = await _uploader.UploadAsync(job, uploadCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return;
                }
                catch (OperationCanceledException) when (uploadCts.IsCancellationRequested)
                {
                    result = null;
                }
                catch (Exception e)
                {
                    AodpLog.Error($"Unexpected upload error: {e.Message}");
                    result = new AodpUploadResult(false, e.Message);
                }
                finally
                {
                    lock (_lock)
                    {
                        _activeUploadCts = null;
                    }

                    cancelled = uploadCts.IsCancellationRequested;
                    uploadCts.Dispose();
                }

                if (cancelled)
                {
                    AodpLog.Info($"Upload cancelled (Identifier: {job.Identifier})");
                    continue;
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
