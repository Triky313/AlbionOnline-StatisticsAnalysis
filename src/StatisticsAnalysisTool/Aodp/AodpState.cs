namespace StatisticsAnalysisTool.Aodp;

public readonly record struct AodpHistoryRequest(int AlbionId, byte QualityLevel, byte Timescale);

/// <summary>
/// Client state needed for uploads, equivalent to albiondata-client albionState.
/// </summary>
public sealed class AodpState
{
    public const int CacheSize = 8192;

    private readonly object _lock = new();
    private readonly CachedHistoryRequest[] _historyRequests = new CachedHistoryRequest[CacheSize];
    private string _locationId = string.Empty;

    public string LocationId
    {
        get
        {
            lock (_lock)
            {
                return _locationId;
            }
        }
        set
        {
            lock (_lock)
            {
                _locationId = value ?? string.Empty;
            }
        }
    }

    public static int GetCacheIndex(int messageId)
    {
        return ((messageId % CacheSize) + CacheSize) % CacheSize;
    }

    public void RecordHistoryRequest(int messageId, AodpHistoryRequest request)
    {
        lock (_lock)
        {
            _historyRequests[GetCacheIndex(messageId)] = new CachedHistoryRequest(messageId, request);
        }
    }

    public bool TryTakeHistoryRequest(int messageId, out AodpHistoryRequest request)
    {
        lock (_lock)
        {
            var index = GetCacheIndex(messageId);
            var cached = _historyRequests[index];
            request = default;

            // Like albiondata-client, an albion id below 1 means "no request cached".
            // The slot is shared by every message id with the same index, so a cached request
            // for another message id must stay for its own response.
            if (cached.Request.AlbionId < 1 || cached.MessageId != messageId)
            {
                return false;
            }

            request = cached.Request;
            _historyRequests[index] = default;
            return true;
        }
    }

    private readonly record struct CachedHistoryRequest(int MessageId, AodpHistoryRequest Request);
}
