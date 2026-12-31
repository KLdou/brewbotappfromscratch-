namespace BrewBotApp.Api;

internal sealed record TelegramHostAiSettings(
    string OpenAiApiKey,
    string OpenAiModel,
    int TurnTokenBudget,
    int DailyTokenLimit
)
{
    public override string ToString() =>
        $"{nameof(TelegramHostAiSettings)} {{ OpenAiApiKey = [redacted], OpenAiModel = [redacted], TurnTokenBudget = [redacted], DailyTokenLimit = [redacted] }}";
}
