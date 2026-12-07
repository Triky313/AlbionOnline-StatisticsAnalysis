using Serilog;
using StatisticsAnalysisTool.Diagnostics;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// AODP log output. Console output only appears when the debug console runs with "-aodp";
/// warnings and errors are additionally written to the regular log file.
/// </summary>
public static class AodpLog
{
    public static void Debug(string message)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Debug, message);
    }

    public static void Info(string message)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Info, message);
    }

    public static void Warn(string message)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Warn, message);
        Log.Warning("AODP: {Message}", message);
    }

    public static void Error(string message)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Error, message);
        Log.Error("AODP: {Message}", message);
    }
}
