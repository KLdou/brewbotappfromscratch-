namespace BrewBotApp.Application.Communication.Recovery;

public interface IInventoryReceiptExecutionCoordinator
{
    Task<InventoryReceiptRecoveryResult> ExecuteForOutboxAsync(
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken = default
    );

    Task<InventoryReceiptRecoveryResult> RecoverForOutboxAsync(
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken = default
    );
}
