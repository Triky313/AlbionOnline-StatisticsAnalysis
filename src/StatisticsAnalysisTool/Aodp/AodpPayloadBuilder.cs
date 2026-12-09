using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Builds upload payloads from raw Photon parameters the same way albiondata-client does
/// (client/operation_auction_get_offers.go, operation_auction_get_item_average_stats.go,
/// operation_gold_market_get_average_info.go).
/// </summary>
public static class AodpPayloadBuilder
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    public static string Serialize<T>(T upload)
    {
        return JsonSerializer.Serialize(upload, SerializerOptions);
    }

    public static List<AodpMarketOrder> BuildOrders(IEnumerable<string> rawOrders, string stateLocationId)
    {
        var orders = new List<AodpMarketOrder>();
        if (rawOrders == null)
        {
            return orders;
        }

        foreach (var raw in rawOrders)
        {
            var order = ParseOrder(raw);
            if (order == null)
            {
                continue;
            }

            // Smugglers dens carry their location in the order itself; city markets send none
            // and use the location of the player.
            if (string.IsNullOrEmpty(order.LocationId))
            {
                order.LocationId = stateLocationId;
            }

            orders.Add(order);
        }

        return orders;
    }

    public static int NormalizeItemIndex(int itemIndex)
    {
        return itemIndex is < 0 and > -129 ? itemIndex + 256 : itemIndex;
    }

    public static List<AodpMarketHistory> BuildHistories(object itemAmounts, object silverAmounts, object timestamps)
    {
        var amounts = ToLongList(itemAmounts);
        var silver = ToLongList(silverAmounts);
        var times = ToLongList(timestamps);
        var count = Math.Min(amounts.Count, Math.Min(silver.Count, times.Count));

        var histories = new List<AodpMarketHistory>(count);
        for (var i = 0; i < count; i++)
        {
            var amount = amounts[i];
            if (amount < 0)
            {
                if (amount < -124)
                {
                    AodpLog.Debug($"Market History - Ignoring negative item amount {amount} for {silver[i]} silver on {times[i]}");
                    continue;
                }

                AodpLog.Debug($"Market History - Interpreting negative item amount {amount} as {256 + amount} for {silver[i]} silver on {times[i]}");
                amount += 256;
            }

            if (silver[i] < 0 || times[i] < 0)
            {
                continue;
            }

            histories.Add(new AodpMarketHistory
            {
                ItemAmount = amount,
                SilverAmount = (ulong) silver[i],
                Timestamp = (ulong) times[i]
            });
        }

        // Newest first, stable for equal timestamps.
        return histories.OrderByDescending(x => x.Timestamp).ToList();
    }

    public static AodpGoldPricesUpload BuildGold(object prices, object timestamps)
    {
        return new AodpGoldPricesUpload
        {
            Prices = ToLongList(prices),
            Timestamps = ToLongList(timestamps)
        };
    }

    private static AodpMarketOrder ParseOrder(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var order = new AodpMarketOrder();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                ApplyProperty(order, property);
            }

            return order;
        }
        catch (JsonException e)
        {
            AodpLog.Error($"Problem converting market order to internal struct: {e.Message}");
            return null;
        }
    }

    private static void ApplyProperty(AodpMarketOrder order, JsonProperty property)
    {
        var value = property.Value;
        switch (property.Name.ToLowerInvariant())
        {
            case "id": order.Id = ReadLong(value, order.Id); break;
            case "itemtypeid": order.ItemTypeId = ReadString(value, order.ItemTypeId); break;
            case "itemgrouptypeid": order.ItemGroupTypeId = ReadString(value, order.ItemGroupTypeId); break;
            case "locationid": order.LocationId = ReadString(value, order.LocationId); break;
            case "qualitylevel": order.QualityLevel = ReadLong(value, order.QualityLevel); break;
            case "enchantmentlevel": order.EnchantmentLevel = ReadLong(value, order.EnchantmentLevel); break;
            case "unitpricesilver": order.UnitPriceSilver = ReadLong(value, order.UnitPriceSilver); break;
            case "amount": order.Amount = ReadLong(value, order.Amount); break;
            case "auctiontype": order.AuctionType = ReadString(value, order.AuctionType); break;
            case "expires": order.Expires = ReadString(value, order.Expires); break;
        }
    }

    private static string ReadString(JsonElement value, string fallback)
    {
        return value.ValueKind == JsonValueKind.String ? value.GetString() : fallback;
    }

    private static long ReadLong(JsonElement value, long fallback)
    {
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var result) ? result : fallback;
    }

    private static List<long> ToLongList(object value)
    {
        var result = new List<long>();
        switch (value)
        {
            case null:
                return result;
            case byte[] bytes:
                result.AddRange(bytes.Select(x => (long) x));
                return result;
            case string:
                return result;
            case IEnumerable enumerable:
                foreach (var item in enumerable)
                {
                    if (TryToLong(item, out var number))
                    {
                        result.Add(number);
                    }
                }

                return result;
            default:
                if (TryToLong(value, out var single))
                {
                    result.Add(single);
                }

                return result;
        }
    }

    private static bool TryToLong(object value, out long result)
    {
        try
        {
            result = value switch
            {
                ulong u when u > long.MaxValue => long.MaxValue,
                IConvertible convertible => convertible.ToInt64(CultureInfo.InvariantCulture),
                _ => 0
            };
            return value is IConvertible;
        }
        catch (Exception)
        {
            result = 0;
            return false;
        }
    }
}
