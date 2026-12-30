using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// No-model guard passed to <see cref="InventoryTextTurnHandler"/> for deterministic slash reads.
/// </summary>
internal sealed class TelegramSlashDisabledTurnModel : IInventoryTextTurnModel
{
    private static readonly IInventoryTextTurnModel instance = new TelegramSlashDisabledTurnModel();

    private TelegramSlashDisabledTurnModel() { }

    public static IInventoryTextTurnModel Instance => TelegramSlashDisabledTurnModel.instance;

    public Task<InventoryTurnModelStepResult> StepAsync(
        InventoryTurnModelRequest request,
        CancellationToken cancellationToken = default
    ) =>
        throw new InvalidOperationException(
            "Model invocation is disabled for Telegram slash read execution."
        );
}
