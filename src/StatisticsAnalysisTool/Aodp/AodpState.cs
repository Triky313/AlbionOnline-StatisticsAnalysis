namespace StatisticsAnalysisTool.Aodp;

public readonly record struct AodpHistoryRequest(int AlbionId, byte QualityLevel, byte Timescale);

/// <summary>
/// Client state needed for uploads, equivalent to albiondata-client albionState.
/// </summary>
public sealed class AodpState
{
    public const int CacheSize = 8192;

    private readonly object _lock = new();
    private readonly AodpHistoryRequest[] _historyRequests = new AodpHistoryRequest[CacheSize];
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
            _historyRequests[GetCacheIndex(messageId)] = request;
        }
    }

    public bool TryTakeHistoryRequest(int messageId, out AodpHistoryRequest request)
    {
        lock (_lock)
        {
            var index = GetCacheIndex(messageId);
            request = _historyRequests[index];

            // Like albiondata-client, an albion id below 1 means "no request cached".
            if (request.AlbionId < 1)
            {
                return false;
            }

            _historyRequests[index] = default;
            return true;
        }
    }
}
