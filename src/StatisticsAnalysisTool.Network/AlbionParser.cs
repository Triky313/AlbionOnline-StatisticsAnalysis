using StatisticsAnalysisTool.Diagnostics;
using StatisticsAnalysisTool.PhotonPackageParser;
using System.Globalization;

namespace StatisticsAnalysisTool.Network;

internal sealed class AlbionParser : PhotonParser
{
    private readonly HandlersCollection _handlers = new();
    private readonly List<IPacketObserver> _observers = [];

    public void AddHandler<TPacket>(PacketHandler<TPacket> handler)
    {
        _handlers.Add(handler);
    }

    public void AddObserver(IPacketObserver observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        _observers.Add(observer);
    }

    protected override void OnEvent(byte code, Dictionary<byte, object> parameters)
    {
        short eventCode = ParseEventCode(parameters);

        if (eventCode <= -1)
        {
            return;
        }

        var eventPacket = new EventPacket(eventCode, parameters);

        _ = _handlers.HandleAsync(eventPacket);
    }

    protected override void OnRequest(byte operationCodeByte, Dictionary<byte, object> parameters)
    {
        short operationCode = ParseOperationCode(parameters);

        if (operationCode <= -1)
        {
            return;
        }

        foreach (var observer in _observers)
        {
            try
            {
                observer.OnRequest(operationCode, parameters);
            }
            catch (Exception e)
            {
                DebugConsole.WriteError(observer.GetType(), e);
            }
        }

        var requestPacket = new RequestPacket(operationCode, parameters);

        _ = _handlers.HandleAsync(requestPacket);
    }

    protected override void OnResponse(byte operationCodeByte, short returnCode, string debugMessage, Dictionary<byte, object> parameters)
    {
        short operationCode = ParseOperationCode(parameters);

        if (operationCode <= -1)
        {
            return;
        }

        foreach (var observer in _observers)
        {
            try
            {
                observer.OnResponse(operationCode, returnCode, parameters);
            }
            catch (Exception e)
            {
                DebugConsole.WriteError(observer.GetType(), e);
            }
        }

        var responsePacket = new ResponsePacket(operationCode, parameters);

        _ = _handlers.HandleAsync(responsePacket);
    }

    private static short ParseOperationCode(Dictionary<byte, object> parameters)
    {
        return ParsePhotonCode(parameters, 253);
    }

    private static short ParseEventCode(Dictionary<byte, object> parameters)
    {
        return ParsePhotonCode(parameters, 252);
    }

    private static short ParsePhotonCode(Dictionary<byte, object> parameters, byte parameterKey)
    {
        if (!parameters.TryGetValue(parameterKey, out object value))
        {
            return -1;
        }

        try
        {
            return checked((short) Convert.ToInt32(value, CultureInfo.InvariantCulture));
        }
        catch
        {
            return -1;
        }
    }
}
