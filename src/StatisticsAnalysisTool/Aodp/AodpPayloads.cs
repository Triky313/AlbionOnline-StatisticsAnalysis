using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace StatisticsAnalysisTool.Aodp;

// Field names and order mirror albiondata-client lib/market.go, lib/marketHistory.go and lib/gold.go.

public sealed class AodpMarketOrder
{
    [JsonPropertyName("Id")] public long Id { get; set; }
    [JsonPropertyName("ItemTypeId")] public string ItemTypeId { get; set; }
    [JsonPropertyName("ItemGroupTypeId")] public string ItemGroupTypeId { get; set; }
    [JsonPropertyName("LocationId")] public string LocationId { get; set; }
    [JsonPropertyName("QualityLevel")] public long QualityLevel { get; set; }
    [JsonPropertyName("EnchantmentLevel")] public long EnchantmentLevel { get; set; }
    [JsonPropertyName("UnitPriceSilver")] public long UnitPriceSilver { get; set; }
    [JsonPropertyName("Amount")] public long Amount { get; set; }
    [JsonPropertyName("AuctionType")] public string AuctionType { get; set; }
    [JsonPropertyName("Expires")] public string Expires { get; set; }
}

public sealed class AodpMarketUpload
{
    [JsonPropertyName("Orders")] public List<AodpMarketOrder> Orders { get; set; } = [];
}

public sealed class AodpMarketHistory
{
    [JsonPropertyName("ItemAmount")] public long ItemAmount { get; set; }
    [JsonPropertyName("SilverAmount")] public ulong SilverAmount { get; set; }
    [JsonPropertyName("Timestamp")] public ulong Timestamp { get; set; }
}

public sealed class AodpMarketHistoriesUpload
{
    [JsonPropertyName("AlbionId")] public int AlbionId { get; set; }
    [JsonPropertyName("LocationId")] public string LocationId { get; set; }
    [JsonPropertyName("QualityLevel")] public byte QualityLevel { get; set; }
    [JsonPropertyName("Timescale")] public byte Timescale { get; set; }
    [JsonPropertyName("MarketHistories")] public List<AodpMarketHistory> MarketHistories { get; set; } = [];
}

public sealed class AodpGoldPricesUpload
{
    [JsonPropertyName("Prices")] public List<long> Prices { get; set; } = [];
    [JsonPropertyName("Timestamps")] public List<long> Timestamps { get; set; } = [];
}
