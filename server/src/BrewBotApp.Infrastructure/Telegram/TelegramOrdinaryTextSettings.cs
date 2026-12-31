namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Explicit immutable trusted positive budgets for opt-in metered ordinary private Telegram text
/// recovery. Contains no bot tokens, webhook secrets, or model provider credentials.
/// </summary>
public sealed record TelegramOrdinaryTextSettings
{
    public TelegramOrdinaryTextSettings(
        int maxModelSteps,
        int maxToolCalls,
        int turnTokenBudget,
        int dailyTokenLimit
    )
    {
        if (maxModelSteps <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxModelSteps),
                "MaxModelSteps must be positive."
            );
        }

        if (maxToolCalls <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxToolCalls),
                "MaxToolCalls must be positive."
            );
        }

        if (turnTokenBudget <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(turnTokenBudget),
                "TurnTokenBudget must be positive."
            );
        }

        if (dailyTokenLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(dailyTokenLimit),
                "DailyTokenLimit must be positive."
            );
        }

        this.MaxModelSteps = maxModelSteps;
        this.MaxToolCalls = maxToolCalls;
        this.TurnTokenBudget = turnTokenBudget;
        this.DailyTokenLimit = dailyTokenLimit;
    }

    public int MaxModelSteps { get; }

    public int MaxToolCalls { get; }

    public int TurnTokenBudget { get; }

    public int DailyTokenLimit { get; }

    public override string ToString() =>
        $"{nameof(TelegramOrdinaryTextSettings)} {{ MaxModelSteps = {this.MaxModelSteps}, MaxToolCalls = {this.MaxToolCalls}, TurnTokenBudget = {this.TurnTokenBudget}, DailyTokenLimit = {this.DailyTokenLimit} }}";
}
