namespace BrewBotApp.Api;

internal sealed class SanitizedConsoleDispatchStatusReporter : ITelegramDispatchStatusReporter
{
    private const string degradedMessage = "Telegram dispatch pass status: degraded.";
    private const string busyMessage = "Telegram dispatch pass status: busy.";
    private const string unknownMessage = "Telegram dispatch pass status: unknown.";
    private const string errorMessage = "Telegram dispatch pass status: error.";

    private readonly TextWriter writer;

    internal SanitizedConsoleDispatchStatusReporter(TextWriter writer)
    {
        this.writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    public void ReportFailure(TelegramDispatchFailureKind kind)
    {
        var message = kind switch
        {
            TelegramDispatchFailureKind.Degraded =>
                SanitizedConsoleDispatchStatusReporter.degradedMessage,
            TelegramDispatchFailureKind.Busy => SanitizedConsoleDispatchStatusReporter.busyMessage,
            TelegramDispatchFailureKind.UnknownOutcome =>
                SanitizedConsoleDispatchStatusReporter.unknownMessage,
            _ => SanitizedConsoleDispatchStatusReporter.errorMessage,
        };

        this.writer.WriteLine(message);
    }
}
