namespace StatisticsAnalysisTool.Network;

/// <summary>
/// Read-only tap on every decoded operation request and response, invoked before the regular handlers.
/// Implementations must not modify the parameters and should return quickly.
/// </summary>
public interface IPacketObserver
{
    void OnRequest(short operationCode, IReadOnlyDictionary<byte, object> parameters);

    void OnResponse(short operationCode, short returnCode, IReadOnlyDictionary<byte, object> parameters);
}
