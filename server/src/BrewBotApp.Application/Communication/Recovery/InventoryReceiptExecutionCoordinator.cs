using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Tools.Inventory;

namespace BrewBotApp.Application.Communication.Recovery;

public sealed class InventoryReceiptExecutionCoordinator : IInventoryReceiptExecutionCoordinator
{
    private readonly IApplicationActorContext actorContext;
    private readonly IInventoryReceiptRecoveryStore store;
    private readonly IInventoryToolAdapter toolAdapter;

    public InventoryReceiptExecutionCoordinator(
        IApplicationActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        IInventoryToolAdapter toolAdapter
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.toolAdapter = toolAdapter ?? throw new ArgumentNullException(nameof(toolAdapter));
    }

    public Task<InventoryReceiptRecoveryResult> ExecuteForOutboxAsync(
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken = default
    ) =>
        InventoryReceiptRecoveryCoordinator.ExecutePreparedCoreAsync(
            this.actorContext,
            this.store,
            this.toolAdapter,
            deliveryPort: null,
            request,
            cancellationToken
        );

    public Task<InventoryReceiptRecoveryResult> RecoverForOutboxAsync(
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken = default
    ) =>
        InventoryReceiptRecoveryCoordinator.RecoverCoreAsync(
            this.actorContext,
            this.store,
            this.toolAdapter,
            deliveryPort: null,
            request,
            cancellationToken
        );
}
