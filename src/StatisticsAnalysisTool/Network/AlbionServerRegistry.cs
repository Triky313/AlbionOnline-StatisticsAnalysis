using StatisticsAnalysisTool.Enumerations;
using System;
using System.Collections.Generic;

namespace StatisticsAnalysisTool.Network;

public static class AlbionServerRegistry
{
    public static AlbionServerInfo Unknown { get; } = new()
    {
        ServerLocation = ServerLocation.Unknown,
        Name = "Unknown",
        IpPrefixes = []
    };

    public static IReadOnlyCollection<AlbionServerInfo> Servers { get; } =
    [
        new()
        {
            ServerLocation = ServerLocation.America,
            Name = "Americas",
            IpPrefixes = ["5.188.125.", "85.234.70."]
        },
        new()
        {
            ServerLocation = ServerLocation.Asia,
            Name = "Asia",
            IpPrefixes = ["5.45.187."]
        },
        new()
        {
            ServerLocation = ServerLocation.Europe,
            Name = "Europe",
            IpPrefixes = ["193.169.238."]
        }
    ];

    public static AlbionServerInfo GetBySourceIp(string sourceIp)
    {
        if (string.IsNullOrWhiteSpace(sourceIp))
        {
            return Unknown;
        }

        foreach (var server in Servers)
        {
            foreach (var prefix in server.IpPrefixes)
            {
                if (sourceIp.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return server;
                }
            }
        }

        return Unknown;
    }
}