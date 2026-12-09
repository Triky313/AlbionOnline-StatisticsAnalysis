using System;
using System.Text.RegularExpressions;

namespace StatisticsAnalysisTool.Aodp;

public enum AodpLocationValidity
{
    NotSet,
    Valid,
    Invalid
}

/// <summary>
/// Location handling ported from albiondata-client (client/listener.go normalizeLocationID
/// and client/albion_state.go IsValidLocation).
/// </summary>
public static partial class AodpLocation
{
    private const string IslandMarker = "@island@";

    [GeneratedRegex("@island@[0-9a-f-]{36}", RegexOptions.IgnoreCase)]
    private static partial Regex IslandRegex();

    [GeneratedRegex("^[0-9]{3,6}$")]
    private static partial Regex NumericLocationRegex();

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex OnlyDigitsRegex();

    public static string Normalize(string value)
    {
        var s = (value ?? string.Empty).Trim(',', '.').Trim();
        if (s.Length == 0)
        {
            return string.Empty;
        }

        var islandMatch = IslandRegex().Match(s);
        if (islandMatch.Success)
        {
            return "@ISLAND@" + islandMatch.Value[IslandMarker.Length..];
        }

        if (NumericLocationRegex().IsMatch(s))
        {
            return s;
        }

        var lower = s.ToLowerInvariant();
        if (lower.StartsWith("island-player-", StringComparison.Ordinal)
            || lower.StartsWith("@player-island", StringComparison.Ordinal)
            || lower.StartsWith("@island-", StringComparison.Ordinal)
            || s.StartsWith("BLACKBANK-", StringComparison.Ordinal)
            || s.EndsWith("-HellDen", StringComparison.Ordinal)
            || s.EndsWith("-Auction2", StringComparison.Ordinal))
        {
            return s;
        }

        return string.Empty;
    }

    public static AodpLocationValidity Validate(string locationId)
    {
        if (string.IsNullOrEmpty(locationId))
        {
            return AodpLocationValidity.NotSet;
        }

        if (OnlyDigitsRegex().IsMatch(locationId)
            || locationId.StartsWith("BLACKBANK-", StringComparison.Ordinal)
            || locationId.EndsWith("-HellDen", StringComparison.Ordinal)
            || locationId.EndsWith("-Auction2", StringComparison.Ordinal))
        {
            return AodpLocationValidity.Valid;
        }

        return AodpLocationValidity.Invalid;
    }
}
