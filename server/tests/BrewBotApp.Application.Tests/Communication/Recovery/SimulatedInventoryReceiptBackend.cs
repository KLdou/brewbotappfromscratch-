using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

internal sealed record RecordedReceiptAdapterCall(
    string ScopeId,
    Guid ActorUserId,
    InventoryReceiptArguments Arguments,
    string IdempotencyKey
);

internal enum SimulatedReceiptScriptMode
{
    NormalCommit,
    CommitThenThrowUnknown,
    RollbackThenThrowUnknown,
    ReturnConflict,
}

internal sealed class SimulatedInventoryReceiptBackend
{
    private readonly object gate = new();
    private readonly Dictionary<
        (Guid OwnerUserId, string IdempotencyKey),
        (InventoryReceiptArguments Arguments, RecordInventoryReceiptResult Receipt)
    > committedByKey = new();
    private readonly List<RecordedReceiptAdapterCall> calls = [];
    private readonly List<string> eventLog;
    private readonly Queue<SimulatedReceiptScriptMode> scriptedModes = new();
    private readonly Queue<
        Func<
            RecordedReceiptAdapterCall,
            Func<CommandResult<RecordInventoryReceiptResult>>,
            CancellationToken,
            Task<CommandResult<RecordInventoryReceiptResult>>
        >
    > customHandlers = new();

    public SimulatedInventoryReceiptBackend(List<string>? eventLog = null)
    {
        this.eventLog = eventLog ?? [];
    }

    public int ActualTransactionCount
    {
        get
        {
            lock (this.gate)
            {
                return this.committedByKey.Count;
            }
        }
    }

    public IReadOnlyList<RecordedReceiptAdapterCall> Calls
    {
        get
        {
            lock (this.gate)
            {
                return [.. this.calls];
            }
        }
    }

    public void EnqueueMode(SimulatedReceiptScriptMode mode)
    {
        lock (this.gate)
        {
            this.scriptedModes.Enqueue(mode);
        }
    }

    public void EnqueueCustomHandler(
        Func<
            RecordedReceiptAdapterCall,
            Func<CommandResult<RecordInventoryReceiptResult>>,
            CancellationToken,
            Task<CommandResult<RecordInventoryReceiptResult>>
        > handler
    )
    {
        lock (this.gate)
        {
            this.customHandlers.Enqueue(handler);
        }
    }

    public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        string scopeId,
        IApplicationActorContext actorContext,
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (actorContext.UserId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (!actorContext.CanMutateDomain)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.PermissionDenied)
                )
            );
        }

        var call = new RecordedReceiptAdapterCall(
            scopeId,
            actorContext.UserId,
            arguments,
            idempotencyKey
        );

        Func<
            RecordedReceiptAdapterCall,
            Func<CommandResult<RecordInventoryReceiptResult>>,
            CancellationToken,
            Task<CommandResult<RecordInventoryReceiptResult>>
        >? customHandler;
        SimulatedReceiptScriptMode mode;

        lock (this.gate)
        {
            this.calls.Add(call);
            this.eventLog.Add($"adapter:{scopeId}");
            customHandler = this.customHandlers.Count > 0 ? this.customHandlers.Dequeue() : null;
            mode =
                this.scriptedModes.Count > 0
                    ? this.scriptedModes.Dequeue()
                    : SimulatedReceiptScriptMode.NormalCommit;
        }

        if (customHandler is not null)
        {
            return customHandler(call, () => this.CommitOrReplay(call), cancellationToken);
        }

        switch (mode)
        {
            case SimulatedReceiptScriptMode.CommitThenThrowUnknown:
                _ = this.CommitOrReplay(call);
                throw new CommitOutcomeUnknownException(
                    new InvalidOperationException("simulated network drop after commit")
                );

            case SimulatedReceiptScriptMode.RollbackThenThrowUnknown:
                throw new CommitOutcomeUnknownException(
                    new InvalidOperationException("simulated network drop after rollback")
                );

            case SimulatedReceiptScriptMode.ReturnConflict:
                return Task.FromResult(
                    CommandResult<RecordInventoryReceiptResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                    )
                );

            default:
                return Task.FromResult(this.CommitOrReplay(call));
        }
    }

    private CommandResult<RecordInventoryReceiptResult> CommitOrReplay(
        RecordedReceiptAdapterCall call
    )
    {
        lock (this.gate)
        {
            var key = (call.ActorUserId, call.IdempotencyKey);
            if (this.committedByKey.TryGetValue(key, out var existing))
            {
                if (existing.Arguments != call.Arguments)
                {
                    return CommandResult<RecordInventoryReceiptResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "IdempotencyKey")
                    );
                }

                return CommandResult<RecordInventoryReceiptResult>.Success(
                    existing.Receipt with
                    {
                        WasReplayed = true,
                    }
                );
            }

            var receipt = new RecordInventoryReceiptResult(
                OperationId: Guid.NewGuid(),
                InventoryItemId: Guid.NewGuid(),
                InventoryTransactionId: Guid.NewGuid(),
                ReceivedAmount: call.Arguments.Amount,
                Unit: call.Arguments.Unit,
                CommittedAt: new DateTimeOffset(2026, 12, 30, 6, 0, 0, TimeSpan.Zero),
                WasReplayed: false
            );

            this.committedByKey[key] = (call.Arguments, receipt);
            return CommandResult<RecordInventoryReceiptResult>.Success(receipt);
        }
    }
}

internal sealed class ScopedRecordingInventoryToolAdapter : IInventoryToolAdapter
{
    private readonly string scopeId;
    private readonly IApplicationActorContext actorContext;
    private readonly SimulatedInventoryReceiptBackend backend;

    public ScopedRecordingInventoryToolAdapter(
        string scopeId,
        IApplicationActorContext actorContext,
        SimulatedInventoryReceiptBackend backend
    )
    {
        this.scopeId = scopeId;
        this.actorContext = actorContext;
        this.backend = backend;
    }

    public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    )
    {
        throw new NotSupportedException("Read queries are not used in receipt recovery tests.");
    }

    public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        throw new NotSupportedException("Read queries are not used in receipt recovery tests.");
    }

    public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    )
    {
        return this.backend.RecordReceiptAsync(
            this.scopeId,
            this.actorContext,
            arguments,
            idempotencyKey,
            cancellationToken
        );
    }
}

internal sealed class ReceiptRecoveryToolAdapter : IInventoryToolAdapter
{
    private readonly IInventoryReceiptRecoveryCoordinator coordinator;
    private readonly InventoryReceiptActor actor;
    private readonly InventoryReceiptIdentity identity;

    public ReceiptRecoveryToolAdapter(
        IInventoryReceiptRecoveryCoordinator coordinator,
        InventoryReceiptActor actor,
        InventoryReceiptIdentity identity
    )
    {
        this.coordinator = coordinator;
        this.actor = actor;
        this.identity = identity;
    }

    public InventoryReceiptRecoveryResult? LastRecoveryResult { get; private set; }

    public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    )
    {
        throw new NotSupportedException();
    }

    public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        throw new NotSupportedException();
    }

    public async Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    )
    {
        var result = await this.coordinator.ExecutePreparedAsync(
            new InventoryReceiptPrepareRequest(
                this.actor,
                this.identity,
                arguments,
                idempotencyKey
            ),
            cancellationToken
        );

        this.LastRecoveryResult = result;

        if (result.Receipt is not null)
        {
            return CommandResult<RecordInventoryReceiptResult>.Success(result.Receipt);
        }

        if (result.CommandError is not null)
        {
            return CommandResult<RecordInventoryReceiptResult>.Failure(result.CommandError);
        }

        var failureKind = result.Outcome switch
        {
            InventoryReceiptRecoveryOutcome.AuthenticationRequired =>
                CommandFailureKind.AuthenticationRequired,
            InventoryReceiptRecoveryOutcome.PermissionDenied => CommandFailureKind.PermissionDenied,
            InventoryReceiptRecoveryOutcome.InvalidRequest => CommandFailureKind.InvalidRequest,
            _ => CommandFailureKind.Conflict,
        };

        return CommandResult<RecordInventoryReceiptResult>.Failure(new CommandError(failureKind));
    }
}

internal sealed class MutableTestActorContext : IApplicationActorContext
{
    public MutableTestActorContext(Guid userId, bool canMutateDomain)
    {
        this.UserId = userId;
        this.CanMutateDomain = canMutateDomain;
    }

    public Guid UserId { get; set; }

    public bool CanMutateDomain { get; set; }
}
