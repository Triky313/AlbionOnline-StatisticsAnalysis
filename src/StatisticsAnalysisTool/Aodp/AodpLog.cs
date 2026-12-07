using Serilog;
using Serilog.Events;
using StatisticsAnalysisTool.Diagnostics;

namespace StatisticsAnalysisTool.Aodp;

/// <summary>
/// AODP log output. Console output only appears when the debug console runs with "-aodp";
/// warnings and errors can additionally be written to the regular log file.
/// </summary>
public static class AodpLog
{
    private const string AodpPropertyName = "Aodp";

    private static ILogger FileLogger => Log.ForContext(AodpPropertyName, true);

    public static bool IsAodpEvent(LogEvent logEvent)
    {
        return logEvent.Properties.ContainsKey(AodpPropertyName);
    }

    /// <summary>
    /// Filter for the Serilog console sink, which writes into the debug console window:
    /// in "-aodp" mode only AODP output belongs there, and AODP file log entries never do.
    /// </summary>
    public static bool ShouldWriteToConsoleSink(LogEvent logEvent)
    {
        return !DebugConsole.IsAodpOnlyMode && !IsAodpEvent(logEvent);
    }

    public static void FileError(string message)
    {
        FileLogger.Error("AODP: {Message}", message);
    }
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
            FileLogger.Warning("AODP: {Message}", message);
        }
    }

    public static void Error(string message, bool writeToLogFile = true)
    {
        DebugConsole.WriteAodp(AodpLogLevel.Error, message);
        if (writeToLogFile)
        {
            FileLogger.Error("AODP: {Message}", message);
        }
    }
}
