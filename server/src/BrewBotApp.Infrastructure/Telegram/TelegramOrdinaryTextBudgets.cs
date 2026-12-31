namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Explicit immutable trusted positive budgets for metered ordinary private Telegram text turns.
/// </summary>
internal sealed record TelegramOrdinaryTextBudgets
{
    public TelegramOrdinaryTextBudgets(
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
}
