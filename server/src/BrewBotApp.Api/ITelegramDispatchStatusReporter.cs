namespace BrewBotApp.Api;

internal enum TelegramDispatchFailureKind
{
    Degraded = 0,
    Busy = 1,
    UnknownOutcome = 2,
    Error = 3,
}

internal interface ITelegramDispatchStatusReporter
{
    void ReportFailure(TelegramDispatchFailureKind kind);
}
