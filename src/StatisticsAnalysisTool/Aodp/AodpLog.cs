using Serilog;
using StatisticsAnalysisTool.Diagnostics;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// AODP log output. Console output only appears when the debug console runs with "-aodp";
/// warnings and errors can additionally be written to the regular log file.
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

    public static void Warn(string message, bool writeToLogFile = true)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Warn, message);
        if (writeToLogFile)
        {
            Log.Warning("AODP: {Message}", message);
        }
    }

    public static void Error(string message, bool writeToLogFile = true)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Error, message);
        if (writeToLogFile)
        {
            Log.Error("AODP: {Message}", message);
        }
    }
}
