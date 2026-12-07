using StatisticsAnalysisTool.Enumerations;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// Albion Data Project ingest server; ids and urls as resolved by albiondata-client (albion_state.go GetServer).
/// </summary>
public sealed record AodpServer(int Id, string Name, string IngestBaseUrl)
{
    public static readonly AodpServer West = new(1, "West (Americas)", "https://pow.west.albion-online-data.com");
    public static readonly AodpServer East = new(2, "East (Asia)", "https://pow.east.albion-online-data.com");
    public static readonly AodpServer Europe = new(3, "Europe", "https://pow.europe.albion-online-data.com");

    public static AodpServer FromLocation(ServerLocation location)
    {
        return location switch
        {
            ServerLocation.America => West,
            ServerLocation.Asia => East,
            ServerLocation.Europe => Europe,
            _ => null
        };
    }
}
