namespace BrewBotApp.Api;

internal sealed record TelegramHostConfigParseResult(
    bool IsSuccess,
    TelegramHostSettings? Settings,
    int ExitCode,
    string? Diagnostic
)
{
    public override string ToString() =>
        $"{nameof(TelegramHostConfigParseResult)} {{ IsSuccess = {this.IsSuccess}, HasSettings = {this.Settings is not null}, ExitCode = {this.ExitCode}, Diagnostic = {this.Diagnostic ?? "<none>"} }}";
}
