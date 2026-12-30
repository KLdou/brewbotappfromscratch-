namespace BrewBotApp.Application.Communication.Recovery;

public interface IInventoryReceiptRecoveryCoordinator
{
    Task<InventoryReceiptRecoveryResult> ExecutePreparedAsync(
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken = default
    );

    Task<InventoryReceiptRecoveryResult> RecoverAsync(
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken = default
    );
}
