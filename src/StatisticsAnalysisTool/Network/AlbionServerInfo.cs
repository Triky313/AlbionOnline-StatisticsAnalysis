using StatisticsAnalysisTool.Enumerations;
using System.Collections.Generic;

namespace StatisticsAnalysisTool.Network;

public class AlbionServerInfo
{
    public required ServerLocation ServerLocation { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> IpPrefixes { get; init; }
}