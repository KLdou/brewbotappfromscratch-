using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Tests.Communication.Turns;

internal sealed class ScriptedInventoryTurnModel : IInventoryTextTurnModel
{
    private readonly Queue<
        Func<InventoryTurnModelRequest, CancellationToken, Task<InventoryTurnModelStepResult>>
    > steps = new();

    private readonly List<(
        InventoryTurnModelRequest Request,
        CancellationToken Token
    )> recordedCalls = [];

    public IReadOnlyList<(
        InventoryTurnModelRequest Request,
        CancellationToken Token
    )> RecordedCalls => this.recordedCalls;

    public Func<
        InventoryTurnModelRequest,
        CancellationToken,
        Task<InventoryTurnModelStepResult>
    >? FallbackHandler { get; set; }

    public void EnqueueResult(InventoryTurnModelStepResult result)
    {
        this.steps.Enqueue((_, _) => Task.FromResult(result));
    }

    public void EnqueueStep(
        Func<InventoryTurnModelRequest, CancellationToken, Task<InventoryTurnModelStepResult>> step
    )
    {
        this.steps.Enqueue(step);
    }

    public Task<InventoryTurnModelStepResult> StepAsync(
        InventoryTurnModelRequest request,
        CancellationToken cancellationToken = default
    )
    {
        this.recordedCalls.Add((request, cancellationToken));

        if (this.steps.Count > 0)
        {
            var next = this.steps.Dequeue();
            return next(request, cancellationToken);
        }

        if (this.FallbackHandler is not null)
        {
            return this.FallbackHandler(request, cancellationToken);
        }

        throw new InvalidOperationException("No scripted model step was configured.");
    }
}
