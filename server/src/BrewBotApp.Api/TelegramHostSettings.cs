namespace BrewBotApp.Api;

internal sealed record TelegramHostSettings(
    string BotToken,
    string WebhookSecret,
    string RuntimeConnectionString,
    int Port
)
{
    public override string ToString() =>
        $"{nameof(TelegramHostSettings)} {{ BotToken = [redacted], WebhookSecret = [redacted], RuntimeConnectionString = [redacted], Port = {this.Port} }}";
}
