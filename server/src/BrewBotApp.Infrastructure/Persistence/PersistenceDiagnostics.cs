using System.Diagnostics;

namespace BrewBotApp.Infrastructure.Persistence;

internal static class PersistenceDiagnostics
{
    internal static void ReportCleanupFailure(string operation, Exception failure)
    {
        if (failure is null)
        {
            return;
        }

        try
        {
            var op = string.IsNullOrWhiteSpace(operation) ? "cleanup" : operation.Trim();
            var failureType = failure.GetType().Name;
            Trace.TraceError("Persistence cleanup failed during {0}: {1}", op, failureType);
        }
        catch
        {
            // Diagnostic delivery/formatting failure must never escape or disrupt execution.
        }
    }
}
