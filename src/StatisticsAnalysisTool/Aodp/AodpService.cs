using StatisticsAnalysisTool.Diagnostics;
using StatisticsAnalysisTool.Enumerations;
using StatisticsAnalysisTool.Network;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Observes market related operations and uploads them to the Albion Data Project, applying the same
/// rules as albiondata-client before anything is sent.
/// </summary>
public sealed class AodpService : IPacketObserver, INotifyPropertyChanged
{
    public const string MarketOrdersTopic = "marketorders.ingest";
    public const string MarketHistoriesTopic = "markethistories.ingest";
    public const string GoldPricesTopic = "goldprices.ingest";

    // Operation codes, identical in OperationCodes.cs and albiondata-client operations.go.
    private const short OpJoin = 2;
    private const short OpGetGameServerByCluster = 17;
    private const short OpAuctionGetOffers = 81;
    private const short OpAuctionGetRequests = 82;
    private const short OpAuctionBuyOffer = 83;
    private const short OpAuctionGetItemAverageStats = 95;
    private const short OpGoldMarketGetAverageInfo = 250;

    private static readonly TimeSpan HistoryPollInterval = TimeSpan.FromSeconds(1);

    private readonly Func<ServerLocation> _serverProvider;
    private readonly AodpUploadQueue _queue;
    private readonly Func<bool> _isEnabled;
    private readonly TimeSpan _historyWait;
    private readonly AodpState _state = new();

    private long _ordersUploaded;
    private long _historiesUploaded;
    private long _goldUploaded;
    private string _lastError;
    private AodpServer _currentServer;
    private string _lastFileLoggedSkipReason;
    private int _uploadFailing;

    public AodpService(Func<ServerLocation> serverProvider, AodpUploadQueue queue, Func<bool> isEnabled, TimeSpan? historyWait = null)
    {
        _serverProvider = serverProvider ?? throw new ArgumentNullException(nameof(serverProvider));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _isEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
        _historyWait = historyWait ?? TimeSpan.FromSeconds(30);
        _queue.Completed += OnUploadCompleted;
    }

    public event PropertyChangedEventHandler PropertyChanged;

    public string LocationId => _state.LocationId;

    public AodpLocationValidity LocationValidity => AodpLocation.Validate(_state.LocationId);

    public AodpServer CurrentServer => _currentServer;

    public long OrdersUploaded => Interlocked.Read(ref _ordersUploaded);

    public long HistoriesUploaded => Interlocked.Read(ref _historiesUploaded);

    public long GoldUploaded => Interlocked.Read(ref _goldUploaded);

    public string LastError => _lastError;

    public string GetStatusText()
    {
        var state = _isEnabled()
            ? "enabled"
            : "disabled (turn it on in Settings > AODP market data upload and click Save)";
        var server = AodpServer.FromLocation(_serverProvider())?.Name ?? "not detected";
        var location = _state.LocationId;
        var locationText = AodpLocation.Validate(location) switch
        {
            AodpLocationValidity.NotSet => "not set (change zones once)",
            AodpLocationValidity.Invalid => $"{location} (not a market location)",
            _ => location
        };

        return $"AODP upload {state}, server: {server}, location: {locationText}";
    }

    public void WriteStatusToConsole()
    {
        try
        {
            AodpLog.Info(GetStatusText());
        }
        catch (Exception e)
        {
            AodpLog.Error($"Could not read AODP status: {e.Message}");
        }
    }

    /// <summary>
    /// Called when the upload gets disabled: drops every pending upload and cancels the running one.
    /// </summary>
    public void CancelPendingUploads()
    {
        var removed = _queue.Clear();
        AodpLog.Info($"AODP upload disabled, removed {removed} pending upload(s) and cancelled the running upload if any.");
    }

    public void OnRequest(short operationCode, IReadOnlyDictionary<byte, object> parameters)
    {
        try
        {
            RefreshServer();
            switch (operationCode)
            {
                case OpGetGameServerByCluster:
                    UpdateLocationFromCluster(parameters);
                    break;
                case OpAuctionGetItemAverageStats:
                    RecordHistoryRequest(parameters);
                    break;
            }
        }
        catch (Exception e)
        {
            AodpLog.Error($"Processing operation request {operationCode} failed: {e.Message}");
        }
    }

    public void OnResponse(short operationCode, short returnCode, IReadOnlyDictionary<byte, object> parameters)
    {
        try
        {
            HandleResponse(operationCode, parameters);
        }
        catch (Exception e)
        {
            AodpLog.Error($"Processing operation response {operationCode} failed: {e.Message}");
        }
    }

    private void HandleResponse(short operationCode, IReadOnlyDictionary<byte, object> parameters)
    {
        RefreshServer();
        switch (operationCode)
        {
            case OpJoin:
                UpdateLocationFromJoin(parameters);
                break;
            case OpGetGameServerByCluster:
                UpdateLocationFromCluster(parameters);
                break;
            case OpAuctionGetOffers:
                ProcessMarketOrders(parameters, "sell");
                break;
            case OpAuctionGetRequests:
            case OpAuctionBuyOffer:
                ProcessMarketOrders(parameters, "buy");
                break;
            case OpAuctionGetItemAverageStats:
                if (_isEnabled())
                {
                    _ = ProcessHistoryResponseSafeAsync(parameters);
                }

                break;
            case OpGoldMarketGetAverageInfo:
                ProcessGoldPrices(parameters);
                break;
        }
    }

    public async Task ProcessHistoryResponseAsync(IReadOnlyDictionary<byte, object> parameters)
    {
        if (parameters == null || !TryGetInt(parameters, 255, out var messageId))
        {
            return;
        }

        var index = AodpState.GetCacheIndex(messageId);
        var deadline = DateTime.UtcNow + _historyWait;
        AodpHistoryRequest request;

        // The matching request may not have been processed yet; wait for it like albiondata-client.
        while (!_state.TryTakeHistoryRequest(messageId, out request))
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                if (_isEnabled())
                {
                    AodpLog.Warn($"Market History - Market history at index {index} is invalid. Has albionId: 0 ");
                }

                return;
            }

            await Task.Delay(remaining < HistoryPollInterval ? remaining : HistoryPollInterval).ConfigureAwait(false);
        }

        if (!_isEnabled() || !IsValidLocation())
        {
            return;
        }

        parameters.TryGetValue(0, out var itemAmounts);
        parameters.TryGetValue(1, out var silverAmounts);
        parameters.TryGetValue(2, out var timestamps);
        var histories = AodpPayloadBuilder.BuildHistories(itemAmounts, silverAmounts, timestamps);
        if (histories.Count < 1)
        {
            AodpLog.Info("Auction Stats Response - no history");
            return;
        }

        var upload = new AodpMarketHistoriesUpload
        {
            AlbionId = request.AlbionId,
            LocationId = _state.LocationId,
            QualityLevel = request.QualityLevel,
            Timescale = request.Timescale,
            MarketHistories = histories
        };

        Enqueue(MarketHistoriesTopic, upload, histories.Count,
            id => $"Sending {histories.Count} market history item average stats to ingest for albionID {request.AlbionId} (Identifier: {id})");
    }

    private async Task ProcessHistoryResponseSafeAsync(IReadOnlyDictionary<byte, object> parameters)
    {
        try
        {
            await ProcessHistoryResponseAsync(parameters).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            AodpLog.Error($"Market History - processing failed: {e.Message}");
        }
    }

    private void ProcessMarketOrders(IReadOnlyDictionary<byte, object> parameters, string orderKind)
    {
        if (!parameters.TryGetValue(0, out var value) || value is not IEnumerable<string> rawOrders)
        {
            return;
        }

        if (!_isEnabled() || !IsValidLocation())
        {
            return;
        }

        var orders = AodpPayloadBuilder.BuildOrders(rawOrders, _state.LocationId);
        if (orders.Count < 1)
        {
            return;
        }

        Enqueue(MarketOrdersTopic, new AodpMarketUpload { Orders = orders }, orders.Count,
            id => $"Sending {orders.Count} live market {orderKind} orders to ingest (Identifier: {id})");
    }

    private void ProcessGoldPrices(IReadOnlyDictionary<byte, object> parameters)
    {
        if (!_isEnabled())
        {
            return;
        }

        parameters.TryGetValue(0, out var prices);
        parameters.TryGetValue(1, out var timestamps);
        var upload = AodpPayloadBuilder.BuildGold(prices, timestamps);

        Enqueue(GoldPricesTopic, upload, upload.Prices.Count, id => $"Sending gold prices to ingest (Identifier: {id})");
    }

    private void Enqueue<T>(string topic, T upload, int recordCount, Func<string, string> logMessage)
    {
        var server = AodpServer.FromLocation(_serverProvider());
        if (server == null)
        {
            ReportSkip("server-unknown", AodpLogLevel.Warn, "Albion server not detected yet, skipping upload.");
            return;
        }

        Interlocked.Exchange(ref _lastFileLoggedSkipReason, null);
        var identifier = Guid.NewGuid().ToString();
        AodpLog.Info(logMessage(identifier));
        _queue.TryEnqueue(new AodpUploadJob(topic, AodpPayloadBuilder.Serialize(upload), server, identifier, recordCount));
    }

    private bool IsValidLocation()
    {
        switch (AodpLocation.Validate(_state.LocationId))
        {
            case AodpLocationValidity.Valid:
                return true;
            case AodpLocationValidity.NotSet:
                ReportSkip("location-not-set", AodpLogLevel.Error, "The players location has not yet been set. Please transition zones so the location can be identified.");
                return false;
            default:
                ReportSkip("location-invalid", AodpLogLevel.Error, "The players location is not valid. Please transition zones so the location can be fixed.");
                return false;
        }
    }

    /// <summary>
    /// Writes a skip reason to the console every time, but to the log file only when the reason changes.
    /// </summary>
    private void ReportSkip(string reason, AodpLogLevel level, string message)
    {
        var writeToLogFile = Interlocked.Exchange(ref _lastFileLoggedSkipReason, reason) != reason;
        if (level == AodpLogLevel.Warn)
        {
            AodpLog.Warn(message, writeToLogFile);
        }
        else
        {
            AodpLog.Error(message, writeToLogFile);
        }
    }

    private void UpdateLocationFromJoin(IReadOnlyDictionary<byte, object> parameters)
    {
        var rawLocation = GetString(parameters, 8);
        if (string.IsNullOrWhiteSpace(rawLocation))
        {
            return;
        }

        // A join response confirms the zone change, so an unrecognized location (e.g. a hideout)
        // must not leave the previous market location in place.
        var location = AodpLocation.Normalize(rawLocation);
        if (location.Length == 0)
        {
            if (_state.LocationId.Length > 0 && _isEnabled())
            {
                AodpLog.Info($"Clearing player location, {rawLocation} is not a market location.");
            }

            SetLocation(string.Empty);
            return;
        }

        if (_isEnabled())
        {
            AodpLog.Info($"Updating player location to {location}.");
        }

        SetLocation(location);
    }

    private void UpdateLocationFromCluster(IReadOnlyDictionary<byte, object> parameters)
    {
        var location = AodpLocation.Normalize(GetString(parameters, 0));
        if (location.Length == 0 || location == _state.LocationId)
        {
            return;
        }

        if (_isEnabled())
        {
            AodpLog.Info($"(operationGetGameServerByCluster) Updating player location to {location}.");
        }

        SetLocation(location);
    }

    private void SetLocation(string location)
    {
        if (location == _state.LocationId)
        {
            return;
        }

        _state.LocationId = location;
        OnPropertyChanged(nameof(LocationId));
        OnPropertyChanged(nameof(LocationValidity));
    }

    private void RecordHistoryRequest(IReadOnlyDictionary<byte, object> parameters)
    {
        if (!TryGetInt(parameters, 255, out var messageId) || !TryGetInt(parameters, 1, out var itemIndex))
        {
            return;
        }

        TryGetInt(parameters, 2, out var quality);
        TryGetInt(parameters, 3, out var timescale);

        _state.RecordHistoryRequest(messageId, new AodpHistoryRequest(
            AodpPayloadBuilder.NormalizeItemIndex(itemIndex),
            unchecked((byte) quality),
            unchecked((byte) timescale)));
    }

    private void RefreshServer()
    {
        var server = AodpServer.FromLocation(_serverProvider());
        if (server == _currentServer)
        {
            return;
        }

        _currentServer = server;
        OnPropertyChanged(nameof(CurrentServer));
    }

    private void OnUploadCompleted(AodpUploadJob job, AodpUploadResult result)
    {
        if (!result.Success)
        {
            if (Interlocked.Exchange(ref _uploadFailing, 1) == 0)
            {
                AodpLog.FileError($"upload failed: {result.Error}");
            }

            _lastError = result.Error;
            OnPropertyChanged(nameof(LastError));
            return;
        }

        Interlocked.Exchange(ref _uploadFailing, 0);

        switch (job.Topic)
        {
            case MarketOrdersTopic:
                Interlocked.Add(ref _ordersUploaded, job.RecordCount);
                OnPropertyChanged(nameof(OrdersUploaded));
                break;
            case MarketHistoriesTopic:
                Interlocked.Add(ref _historiesUploaded, job.RecordCount);
                OnPropertyChanged(nameof(HistoriesUploaded));
                break;
            case GoldPricesTopic:
                Interlocked.Add(ref _goldUploaded, job.RecordCount);
                OnPropertyChanged(nameof(GoldUploaded));
                break;
        }
    }

    private static string GetString(IReadOnlyDictionary<byte, object> parameters, byte key)
    {
        return parameters != null && parameters.TryGetValue(key, out var value) && value is string text ? text : null;
    }

    private static bool TryGetInt(IReadOnlyDictionary<byte, object> parameters, byte key, out int result)
    {
        result = 0;
        if (parameters == null || !parameters.TryGetValue(key, out var value) || value is not IConvertible convertible || value is string)
        {
            return false;
        }

        try
        {
            result = convertible.ToInt32(CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception e) when (e is OverflowException or InvalidCastException or FormatException)
        {
            return false;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
