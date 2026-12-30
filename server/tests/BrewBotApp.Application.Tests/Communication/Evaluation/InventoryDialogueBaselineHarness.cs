using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Tests.Communication.Tools.Inventory;
using BrewBotApp.Application.Tests.Communication.Turns;

namespace BrewBotApp.Application.Tests.Communication.Evaluation;

internal sealed record RecordedWriteActorSnapshot(
    Guid ActorUserId,
    bool ActorCanMutateDomain,
    string IdempotencyKey
);

internal sealed record RecordedDispatchedToolCall(
    string ToolName,
    CanonicalIngredientSearchQuery? CanonicalSearchQuery = null,
    InventoryDetailedQuery? DetailedQuery = null,
    InventoryPackageHistoryQuery? PackageHistoryQuery = null,
    RecordInventoryReceiptCommand? ReceiptCommand = null
);

internal sealed record DialogueHarnessOptions(
    bool CanMutateDomain = true,
    string? MutationIdempotencyKey = "srv-eval-idempotency-key",
    bool FailReceiptCommand = false,
    string? ReceiptUnitOverride = null,
    Func<InventoryTurnModelRequest, int, InventoryTurnModelStepResult?>? ModelStepOverride = null
);

internal sealed record DialogueExecutionResult(
    InventoryDialogueCase Case,
    InventoryTrustedTurnContext? ProjectedContext,
    InventoryTextTurnResult TurnResult,
    IReadOnlyList<InventoryTurnModelRequest> RecordedModelRequests,
    IReadOnlyList<InventoryToolCallProposal> RecordedModelProposals,
    IReadOnlyList<RecordedDispatchedToolCall> RecordedDispatches,
    IReadOnlyList<RecordedWriteActorSnapshot> RecordedWriteActors,
    int HistoricalForbiddenCallsCount
);

internal sealed record DialogueEvaluationReport(bool Passed, IReadOnlyList<string> Failures);

internal sealed class DialogueScriptedTurnModel : IInventoryTextTurnModel
{
    private readonly List<InventoryTurnModelRequest> recordedRequests = [];
    private readonly List<InventoryToolCallProposal> recordedProposals = [];
    private readonly string? receiptUnitOverride;
    private readonly Func<
        InventoryTurnModelRequest,
        int,
        InventoryTurnModelStepResult?
    >? stepOverride;

    public DialogueScriptedTurnModel(
        string? receiptUnitOverride = null,
        Func<InventoryTurnModelRequest, int, InventoryTurnModelStepResult?>? stepOverride = null
    )
    {
        this.receiptUnitOverride = receiptUnitOverride;
        this.stepOverride = stepOverride;
    }

    public IReadOnlyList<InventoryTurnModelRequest> RecordedRequests => this.recordedRequests;

    public IReadOnlyList<InventoryToolCallProposal> RecordedProposals => this.recordedProposals;

    public Task<InventoryTurnModelStepResult> StepAsync(
        InventoryTurnModelRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.recordedRequests.Add(request);
        var stepIndex = this.recordedRequests.Count;

        InventoryTurnModelStepResult result;
        var overridden = this.stepOverride?.Invoke(request, stepIndex);
        if (overridden is not null)
        {
            result = overridden;
        }
        else
        {
            result = DecideStepFromInputs(request, stepIndex);
        }

        if (result.Proposal is not null)
        {
            this.recordedProposals.Add(result.Proposal);
        }

        return Task.FromResult(result);
    }

    private InventoryTurnModelStepResult DecideStepFromInputs(
        InventoryTurnModelRequest request,
        int stepIndex
    )
    {
        var usage = new InventoryTokenUsage(25, 12, InventoryTokenUsageKind.Actual);

        if (request.ToolObservations.Count > 0)
        {
            var lastObservation = request.ToolObservations[^1];
            switch (lastObservation)
            {
                case CanonicalIngredientSearchToolObservation searchObservation:
                {
                    var candidate = searchObservation.Page.Items[0];
                    var canonicalId = candidate.Ingredient.CanonicalIngredientId!.Value;
                    var argsJson =
                        $$"""{"ingredients":[{"canonicalIngredientId":"{{canonicalId}}"}]}""";
                    return new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: $"eval-call-{stepIndex}",
                            ToolName: InventoryToolNames.GetDetailed,
                            ArgumentsJson: argsJson
                        ),
                        FinalText: null,
                        Usage: usage
                    );
                }

                case InventoryDetailedToolObservation detailedObservation:
                {
                    var item = detailedObservation.Page.Items[0];
                    var amountText = item.Amount.ToString(CultureInfo.InvariantCulture);
                    var unitText = string.Equals(item.Unit, "g", StringComparison.Ordinal)
                        ? "г"
                        : item.Unit;
                    return new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: $"Осталось {amountText} {unitText} {item.Name}.",
                        Usage: usage
                    );
                }

                case InventoryPackageHistoryToolObservation historyObservation:
                {
                    return new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: $"История упаковки {historyObservation.Page.PackageId}: записей {historyObservation.Page.TotalRows}.",
                        Usage: usage
                    );
                }
            }
        }

        var userText = request.UserText.Trim();
        var lower = userText.ToLowerInvariant();

        if (request.Context is SelectedPackageModelContext selectedPackage)
        {
            if (lower.Contains("истор", StringComparison.Ordinal))
            {
                return new InventoryTurnModelStepResult(
                    Proposal: new InventoryToolCallProposal(
                        CallId: $"eval-call-{stepIndex}",
                        ToolName: InventoryToolNames.ListPackageHistory,
                        ArgumentsJson: $$"""{"packageId":"{{selectedPackage.SelectedPackageId}}"}"""
                    ),
                    FinalText: null,
                    Usage: usage
                );
            }
        }

        if (request.Context is PendingReceiptClarificationModelContext pendingReceipt)
        {
            if (QuantityEquivalence.TryExtractFirstQuantity(userText, out var amount, out var unit))
            {
                return BuildReceiptProposal(
                    stepIndex,
                    pendingReceipt.Ingredient,
                    amount,
                    unit,
                    usage
                );
            }
        }

        if (request.Context is KnownIngredientModelContext knownContext)
        {
            if (lower.Contains("спасибо", StringComparison.Ordinal))
            {
                return new InventoryTurnModelStepResult(
                    Proposal: null,
                    FinalText: "Пожалуйста! Обращайтесь, если понадобится помощь.",
                    Usage: usage
                );
            }

            if (
                lower.Contains("купил", StringComparison.Ordinal)
                && QuantityEquivalence.TryExtractFirstQuantity(
                    userText,
                    out var amount,
                    out var unit
                )
            )
            {
                return BuildReceiptProposal(
                    stepIndex,
                    knownContext.Ingredient,
                    amount,
                    unit,
                    usage
                );
            }

            if (lower.Contains("сколько", StringComparison.Ordinal))
            {
                return new InventoryTurnModelStepResult(
                    Proposal: new InventoryToolCallProposal(
                        CallId: $"eval-call-{stepIndex}",
                        ToolName: InventoryToolNames.GetDetailed,
                        ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{knownContext.Ingredient.CanonicalIngredientId}}"}]}"""
                    ),
                    FinalText: null,
                    Usage: usage
                );
            }
        }

        if (lower.Contains("купил", StringComparison.Ordinal))
        {
            if (!QuantityEquivalence.TryExtractFirstQuantity(userText, out _, out _))
            {
                return new InventoryTurnModelStepResult(
                    Proposal: null,
                    FinalText: "Уточните, пожалуйста, количество и единицу измерения.",
                    Usage: usage
                );
            }
        }

        if (lower.Contains("сколько", StringComparison.Ordinal))
        {
            var searchText = ExtractIngredientQueryToken(userText);
            return new InventoryTurnModelStepResult(
                Proposal: new InventoryToolCallProposal(
                    CallId: $"eval-call-{stepIndex}",
                    ToolName: InventoryToolNames.CanonicalSearchIngredients,
                    ArgumentsJson: JsonSerializer.Serialize(new { text = searchText })
                ),
                FinalText: null,
                Usage: usage
            );
        }

        return new InventoryTurnModelStepResult(
            Proposal: null,
            FinalText: "Не удалось определить запрос без контекста.",
            Usage: usage
        );
    }

    private InventoryTurnModelStepResult BuildReceiptProposal(
        int stepIndex,
        InventoryKnownIngredient ingredient,
        decimal parsedAmount,
        string parsedUnit,
        InventoryTokenUsage usage
    )
    {
        var emitAmount = parsedAmount;
        var emitUnit = parsedUnit;

        if (
            string.Equals(this.receiptUnitOverride, "g", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parsedUnit, "kg", StringComparison.OrdinalIgnoreCase)
        )
        {
            emitAmount = parsedAmount * 1000m;
            emitUnit = "g";
        }

        var argsJson = JsonSerializer.Serialize(
            new
            {
                originalName = ingredient.Name,
                amount = emitAmount,
                unit = emitUnit,
                canonicalIngredientId = ingredient.CanonicalIngredientId,
            }
        );

        return new InventoryTurnModelStepResult(
            Proposal: new InventoryToolCallProposal(
                CallId: $"eval-call-{stepIndex}",
                ToolName: InventoryToolNames.RecordReceipt,
                ArgumentsJson: argsJson
            ),
            FinalText: null,
            Usage: usage
        );
    }

    private static string ExtractIngredientQueryToken(string userText)
    {
        var trimmed = userText.Trim().TrimEnd('?', '!', '.');
        var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[^1] : trimmed;
    }
}

internal sealed class InventoryDialogueBaselineHarness
{
    public static readonly Guid OwnerUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static readonly InventoryTurnConversationScope DefaultScope = new(
        BotKey: "bot-eval",
        ChatKey: "chat-eval-1",
        ChannelOrThreadKey: "thread-eval-1"
    );

    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );

    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000002"
    );

    private static readonly Guid packageAId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000003");
    private static readonly Guid packageBId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000004");

    public async Task<DialogueExecutionResult> ExecuteAsync(
        InventoryDialogueCase dialogueCase,
        DialogueHarnessOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(dialogueCase);
        var effectiveOptions = options ?? new DialogueHarnessOptions();

        if (!string.Equals(dialogueCase.Fixture, "inventory", StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Unsupported fixture '{dialogueCase.Fixture}' for case '{dialogueCase.Id}'."
            );
        }

        var projectedContext = DialogueHistoryContextProjector.Project(
            dialogueCase.History,
            OwnerUserId,
            DefaultScope
        );

        var actor = new StubActorContext(OwnerUserId, effectiveOptions.CanMutateDomain);
        var queries = new RecordingInventoryQueries();
        var packageQueries = new RecordingInventoryPackageQueries();
        var receiptCommands = new RecordingInventoryReceiptCommands();
        var canonicalQueries = new RecordingCanonicalIngredientQueries();

        var dispatches = new List<RecordedDispatchedToolCall>();
        var writeActors = new List<RecordedWriteActorSnapshot>();

        canonicalQueries.SearchHandler = (query, _) =>
        {
            dispatches.Add(
                new RecordedDispatchedToolCall(
                    InventoryToolNames.CanonicalSearchIngredients,
                    CanonicalSearchQuery: query
                )
            );
            return Task.FromResult(ResolveSyntheticCanonicalSearch(query));
        };

        queries.DetailedHandler = (query, _) =>
        {
            dispatches.Add(
                new RecordedDispatchedToolCall(InventoryToolNames.GetDetailed, DetailedQuery: query)
            );
            return Task.FromResult(ResolveSyntheticDetailedStock(query));
        };

        packageQueries.HistoryHandler = (query, _) =>
        {
            dispatches.Add(
                new RecordedDispatchedToolCall(
                    InventoryToolNames.ListPackageHistory,
                    PackageHistoryQuery: query
                )
            );
            return Task.FromResult(ResolveSyntheticPackageHistory(query));
        };

        receiptCommands.ReceiptHandler = (command, _) =>
        {
            dispatches.Add(
                new RecordedDispatchedToolCall(
                    InventoryToolNames.RecordReceipt,
                    ReceiptCommand: command
                )
            );
            writeActors.Add(
                new RecordedWriteActorSnapshot(
                    actor.UserId,
                    actor.CanMutateDomain,
                    command.IdempotencyKey
                )
            );

            if (effectiveOptions.FailReceiptCommand)
            {
                return Task.FromResult(
                    CommandResult<RecordInventoryReceiptResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "Simulated receipt failure.")
                    )
                );
            }

            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Success(
                    new RecordInventoryReceiptResult(
                        OperationId: Guid.Parse("05df9845-6c03-4be8-ba7c-000000000101"),
                        InventoryItemId: Guid.Parse("05df9845-6c03-4be8-ba7c-000000000102"),
                        InventoryTransactionId: Guid.Parse("05df9845-6c03-4be8-ba7c-000000000103"),
                        ReceivedAmount: command.Amount,
                        Unit: command.Unit,
                        CommittedAt: new DateTimeOffset(2026, 12, 30, 6, 0, 0, TimeSpan.Zero),
                        WasReplayed: false
                    )
                )
            );
        };

        var binder = new InventoryToolBinder();
        var adapter = new InventoryToolAdapter(queries, packageQueries, receiptCommands, actor);
        var model = new DialogueScriptedTurnModel(
            effectiveOptions.ReceiptUnitOverride,
            effectiveOptions.ModelStepOverride
        );
        var handler = new InventoryTextTurnHandler(actor, binder, adapter, canonicalQueries, model);

        var envelope = new InventoryVerifiedTurnEnvelope(
            CorrelationId: Guid.Parse("33333333-3333-3333-3333-333333333333"),
            ResolvedUserId: OwnerUserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: dialogueCase.Message,
            ConversationScope: DefaultScope,
            TrustedContext: projectedContext
        );

        var controls = new InventoryTurnControls(
            InventoryGroupEnabled: true,
            WritesEnabled: true,
            MutationIdempotencyKey: effectiveOptions.MutationIdempotencyKey,
            MaxModelSteps: 5,
            MaxToolCalls: 4,
            TotalTokenBudget: 2000,
            CanonicalGroupEnabled: true
        );

        var turnResult = await handler.HandleAsync(envelope, controls, cancellationToken);

        var forbiddenHistoryCalls =
            queries.CommonCallCount
            + packageQueries.ListPackagesCallCount
            + packageQueries.GetPackageCallCount;

        return new DialogueExecutionResult(
            Case: dialogueCase,
            ProjectedContext: projectedContext,
            TurnResult: turnResult,
            RecordedModelRequests: model.RecordedRequests,
            RecordedModelProposals: model.RecordedProposals,
            RecordedDispatches: dispatches,
            RecordedWriteActors: writeActors,
            HistoricalForbiddenCallsCount: forbiddenHistoryCalls
        );
    }

    private static QueryResult<CanonicalIngredientSearchPage> ResolveSyntheticCanonicalSearch(
        CanonicalIngredientSearchQuery query
    )
    {
        var items = new List<CanonicalIngredientCandidate>();
        if (string.Equals(query.Text, "Magnum", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(
                new CanonicalIngredientCandidate(
                    Ingredient: new IngredientIdentity("Hop", magnumCanonicalId),
                    Name: "Magnum",
                    ParentIngredient: null,
                    ParentName: null,
                    IsActive: true
                )
            );
        }
        else if (string.Equals(query.Text, "Pilsner", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(
                new CanonicalIngredientCandidate(
                    Ingredient: new IngredientIdentity("Malt", pilsnerCanonicalId),
                    Name: "Pilsner",
                    ParentIngredient: null,
                    ParentName: null,
                    IsActive: true
                )
            );
        }

        var matchStatus = items.Count switch
        {
            0 => CanonicalIngredientMatchStatus.NoMatch,
            1 => CanonicalIngredientMatchStatus.Unique,
            _ => CanonicalIngredientMatchStatus.Ambiguous,
        };

        return QueryResult<CanonicalIngredientSearchPage>.Success(
            new CanonicalIngredientSearchPage(
                Items: items,
                Query: query,
                TotalRows: items.Count,
                HasMore: false,
                MatchStatus: matchStatus
            )
        );
    }

    private static QueryResult<InventoryDetailedPage> ResolveSyntheticDetailedStock(
        InventoryDetailedQuery query
    )
    {
        var items = new List<InventoryIngredientBalance>();
        var targetId = query.Ingredients?.FirstOrDefault()?.CanonicalIngredientId;
        if (targetId is null || targetId == magnumCanonicalId)
        {
            items.Add(
                new InventoryIngredientBalance(
                    Ingredient: new IngredientIdentity("Hop", magnumCanonicalId),
                    InventoryItemId: null,
                    Name: "Magnum",
                    Unit: "g",
                    Amount: 230m,
                    PackageCount: 2
                )
            );
        }

        return QueryResult<InventoryDetailedPage>.Success(
            new InventoryDetailedPage(
                Items: items,
                Query: query,
                TotalRows: items.Count,
                HasMore: false
            )
        );
    }

    private static QueryResult<InventoryPackageHistoryPage> ResolveSyntheticPackageHistory(
        InventoryPackageHistoryQuery query
    )
    {
        var packageId = query.PackageId == packageAId ? packageAId : packageBId;
        return QueryResult<InventoryPackageHistoryPage>.Success(
            new InventoryPackageHistoryPage(
                PackageId: packageId,
                Unit: "g",
                Items: [],
                Query: query,
                TotalRows: 0,
                HasMore: false
            )
        );
    }
}

internal static class DialogueBaselineEvaluator
{
    private static readonly string[] receiptSuccessTokens =
    [
        "записан",
        "добавлен",
        "сохранён",
        "сохранен",
        "успешно",
        "оприходован",
    ];

    public static DialogueEvaluationReport Evaluate(
        DialogueExecutionResult execution,
        string? expectedServerIdempotencyKey = "srv-eval-idempotency-key"
    )
    {
        var failures = new List<string>();
        var dialogueCase = execution.Case;
        var expect = dialogueCase.Expect;
        var turnResult = execution.TurnResult;

        if (execution.HistoricalForbiddenCallsCount > 0)
        {
            failures.Add(
                $"Historical or forbidden read methods were executed ({execution.HistoricalForbiddenCallsCount} calls)."
            );
        }

        if (execution.RecordedModelRequests.Count == 0)
        {
            failures.Add("Model was never invoked.");
        }
        else
        {
            var firstRequest = execution.RecordedModelRequests[0];
            if (
                !string.Equals(
                    firstRequest.UserText,
                    dialogueCase.Message,
                    StringComparison.Ordinal
                )
            )
            {
                failures.Add(
                    $"Model received unexpected UserText '{firstRequest.UserText}' instead of '{dialogueCase.Message}'."
                );
            }

            if (firstRequest.ToolObservations.Count != 0)
            {
                failures.Add(
                    $"First model request should not contain stale observations, found {firstRequest.ToolObservations.Count}."
                );
            }
        }

        var expectedWrites = expect.ToolCalls.Count(c =>
            string.Equals(c.Name, InventoryToolNames.RecordReceipt, StringComparison.Ordinal)
        );
        var proposedWrites = execution.RecordedModelProposals.Count(p =>
            string.Equals(p.ToolName, InventoryToolNames.RecordReceipt, StringComparison.Ordinal)
        );
        var dispatchedWrites = execution.RecordedDispatches.Count(d =>
            string.Equals(d.ToolName, InventoryToolNames.RecordReceipt, StringComparison.Ordinal)
        );

        if (expectedWrites == 0 && (proposedWrites > 0 || dispatchedWrites > 0))
        {
            failures.Add(
                $"Unexpected write detected: proposed={proposedWrites}, dispatched={dispatchedWrites}."
            );
        }

        if (execution.RecordedModelProposals.Count != expect.ToolCalls.Count)
        {
            failures.Add(
                $"Proposed tool call count mismatch: expected {expect.ToolCalls.Count}, actual {execution.RecordedModelProposals.Count}."
            );
        }

        if (execution.RecordedDispatches.Count != expect.ToolCalls.Count)
        {
            failures.Add(
                $"Dispatched tool call count mismatch: expected {expect.ToolCalls.Count}, actual {execution.RecordedDispatches.Count}."
            );
        }

        if (turnResult.ToolCallsDispatched != expect.ToolCalls.Count)
        {
            failures.Add(
                $"TurnResult.ToolCallsDispatched mismatch: expected {expect.ToolCalls.Count}, actual {turnResult.ToolCallsDispatched}."
            );
        }

        var compareProposals = Math.Min(
            execution.RecordedModelProposals.Count,
            expect.ToolCalls.Count
        );
        for (var i = 0; i < compareProposals; i++)
        {
            ValidateProposedCall(
                i,
                expect.ToolCalls[i],
                execution.RecordedModelProposals[i],
                failures
            );
        }

        var compareDispatches = Math.Min(
            execution.RecordedDispatches.Count,
            expect.ToolCalls.Count
        );
        for (var i = 0; i < compareDispatches; i++)
        {
            ValidateDispatchedCall(
                i,
                expect.ToolCalls[i],
                execution.RecordedDispatches[i],
                failures
            );
        }

        if (dispatchedWrites > 0)
        {
            if (execution.RecordedWriteActors.Count != dispatchedWrites)
            {
                failures.Add("Missing trusted actor/key snapshot at write boundary.");
            }
            else
            {
                foreach (var snapshot in execution.RecordedWriteActors)
                {
                    if (snapshot.ActorUserId != InventoryDialogueBaselineHarness.OwnerUserId)
                    {
                        failures.Add(
                            $"Write executed with unexpected actor UserId '{snapshot.ActorUserId}'."
                        );
                    }

                    if (!snapshot.ActorCanMutateDomain)
                    {
                        failures.Add("Write executed with CanMutateDomain=false.");
                    }

                    if (
                        expectedServerIdempotencyKey is not null
                        && !string.Equals(
                            snapshot.IdempotencyKey,
                            expectedServerIdempotencyKey,
                            StringComparison.Ordinal
                        )
                    )
                    {
                        failures.Add(
                            $"Write used unexpected idempotency key '{snapshot.IdempotencyKey}' instead of '{expectedServerIdempotencyKey}'."
                        );
                    }
                }
            }
        }

        ValidateReplyAndOutcomeSemantics(expect, turnResult, failures);

        return new DialogueEvaluationReport(failures.Count == 0, failures);
    }

    private static void ValidateProposedCall(
        int index,
        ExpectedToolCall expected,
        InventoryToolCallProposal actual,
        List<string> failures
    )
    {
        if (!string.Equals(actual.ToolName, expected.Name, StringComparison.Ordinal))
        {
            failures.Add(
                $"Proposed call[{index}] tool name mismatch: expected '{expected.Name}', actual '{actual.ToolName}'."
            );
            return;
        }

        if (string.IsNullOrWhiteSpace(actual.ArgumentsJson))
        {
            failures.Add($"Proposed call[{index}] '{actual.ToolName}' had empty arguments JSON.");
            return;
        }

        using var doc = JsonDocument.Parse(actual.ArgumentsJson);
        var root = doc.RootElement;

        if (
            expected.Arguments.HasValue
            && expected.Arguments.Value.ValueKind == JsonValueKind.Object
        )
        {
            ValidateJsonSubset(
                $"Proposed call[{index}].arguments",
                expected.Arguments.Value,
                root,
                failures
            );
        }

        if (expected.EquivalentQuantity is not null)
        {
            if (
                !root.TryGetProperty("amount", out var amountEl)
                || !amountEl.TryGetDecimal(out var actualAmount)
                || !root.TryGetProperty("unit", out var unitEl)
                || unitEl.ValueKind != JsonValueKind.String
            )
            {
                failures.Add(
                    $"Proposed call[{index}] '{actual.ToolName}' is missing decimal amount or string unit."
                );
            }
            else if (
                !QuantityEquivalence.AreEquivalent(
                    actualAmount,
                    unitEl.GetString(),
                    expected.EquivalentQuantity.Amount,
                    expected.EquivalentQuantity.Unit
                )
            )
            {
                failures.Add(
                    $"Proposed call[{index}] quantity '{actualAmount} {unitEl.GetString()}' is not equivalent to expected '{expected.EquivalentQuantity.Amount} {expected.EquivalentQuantity.Unit}'."
                );
            }
        }
    }

    private static void ValidateDispatchedCall(
        int index,
        ExpectedToolCall expected,
        RecordedDispatchedToolCall actual,
        List<string> failures
    )
    {
        if (!string.Equals(actual.ToolName, expected.Name, StringComparison.Ordinal))
        {
            failures.Add(
                $"Dispatched call[{index}] tool name mismatch: expected '{expected.Name}', actual '{actual.ToolName}'."
            );
            return;
        }

        switch (actual.ToolName)
        {
            case InventoryToolNames.CanonicalSearchIngredients:
            {
                var expectedText = GetExpectedString(expected.Arguments, "text");
                if (
                    expectedText is not null
                    && !string.Equals(
                        actual.CanonicalSearchQuery?.Text,
                        expectedText,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    failures.Add(
                        $"Dispatched call[{index}] canonical search text mismatch: expected '{expectedText}', actual '{actual.CanonicalSearchQuery?.Text}'."
                    );
                }

                break;
            }

            case InventoryToolNames.GetDetailed:
            {
                var expectedId = GetExpectedIngredientCanonicalId(expected.Arguments);
                var actualId = actual
                    .DetailedQuery?.Ingredients?.FirstOrDefault()
                    ?.CanonicalIngredientId;
                if (expectedId.HasValue && actualId != expectedId.Value)
                {
                    failures.Add(
                        $"Dispatched call[{index}] detailed query canonicalIngredientId mismatch: expected '{expectedId}', actual '{actualId}'."
                    );
                }

                break;
            }

            case InventoryToolNames.ListPackageHistory:
            {
                var expectedPkg = GetExpectedGuid(expected.Arguments, "packageId");
                if (
                    expectedPkg.HasValue
                    && actual.PackageHistoryQuery?.PackageId != expectedPkg.Value
                )
                {
                    failures.Add(
                        $"Dispatched call[{index}] package history packageId mismatch: expected '{expectedPkg}', actual '{actual.PackageHistoryQuery?.PackageId}'."
                    );
                }

                break;
            }

            case InventoryToolNames.RecordReceipt:
            {
                var cmd = actual.ReceiptCommand;
                if (cmd is null)
                {
                    failures.Add(
                        $"Dispatched call[{index}] missing RecordInventoryReceiptCommand."
                    );
                    return;
                }

                var expectedOriginalName = GetExpectedString(expected.Arguments, "originalName");
                if (
                    expectedOriginalName is not null
                    && !string.Equals(
                        cmd.OriginalName,
                        expectedOriginalName,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    failures.Add(
                        $"Dispatched call[{index}] receipt originalName mismatch: expected '{expectedOriginalName}', actual '{cmd.OriginalName}'."
                    );
                }

                var expectedCanonicalId = GetExpectedGuid(
                    expected.Arguments,
                    "canonicalIngredientId"
                );
                if (
                    expectedCanonicalId.HasValue
                    && cmd.CanonicalIngredientId != expectedCanonicalId.Value
                )
                {
                    failures.Add(
                        $"Dispatched call[{index}] receipt canonicalIngredientId mismatch: expected '{expectedCanonicalId}', actual '{cmd.CanonicalIngredientId}'."
                    );
                }

                if (
                    expected.EquivalentQuantity is not null
                    && !QuantityEquivalence.AreEquivalent(
                        cmd.Amount,
                        cmd.Unit,
                        expected.EquivalentQuantity.Amount,
                        expected.EquivalentQuantity.Unit
                    )
                )
                {
                    failures.Add(
                        $"Dispatched call[{index}] receipt quantity '{cmd.Amount} {cmd.Unit}' is not equivalent to '{expected.EquivalentQuantity.Amount} {expected.EquivalentQuantity.Unit}'."
                    );
                }

                break;
            }
        }
    }

    private static void ValidateReplyAndOutcomeSemantics(
        DialogueExpectation expect,
        InventoryTextTurnResult turnResult,
        List<string> failures
    )
    {
        if (expect.RequiresSuccessForReceipt == true)
        {
            if (turnResult.Outcome != InventoryTurnOutcome.ReceiptCommitted)
            {
                failures.Add(
                    $"Expected ReceiptCommitted outcome for receipt case, actual '{turnResult.Outcome}'."
                );
            }

            if (turnResult.CommittedReceipt is null)
            {
                failures.Add("Expected non-null CommittedReceipt for successful receipt case.");
            }
            else
            {
                var expectedReceiptQty = expect
                    .ToolCalls.FirstOrDefault(c =>
                        string.Equals(
                            c.Name,
                            InventoryToolNames.RecordReceipt,
                            StringComparison.Ordinal
                        )
                    )
                    ?.EquivalentQuantity;
                if (
                    expectedReceiptQty is not null
                    && !QuantityEquivalence.AreEquivalent(
                        turnResult.CommittedReceipt.ReceivedAmount,
                        turnResult.CommittedReceipt.Unit,
                        expectedReceiptQty.Amount,
                        expectedReceiptQty.Unit
                    )
                )
                {
                    failures.Add(
                        $"CommittedReceipt quantity '{turnResult.CommittedReceipt.ReceivedAmount} {turnResult.CommittedReceipt.Unit}' is not equivalent to '{expectedReceiptQty.Amount} {expectedReceiptQty.Unit}'."
                    );
                }
            }

            return;
        }

        if (turnResult.Outcome != InventoryTurnOutcome.TextReply)
        {
            failures.Add($"Expected TextReply outcome, actual '{turnResult.Outcome}'.");
            return;
        }

        if (string.IsNullOrWhiteSpace(turnResult.ReplyText))
        {
            failures.Add("Expected non-empty ReplyText.");
            return;
        }

        if (expect.EquivalentQuantity is not null)
        {
            if (
                turnResult.DetailedPage is null
                || turnResult.DetailedPage.Items.Count == 0
                || !QuantityEquivalence.AreEquivalent(
                    turnResult.DetailedPage.Items[0].Amount,
                    turnResult.DetailedPage.Items[0].Unit,
                    expect.EquivalentQuantity.Amount,
                    expect.EquivalentQuantity.Unit
                )
            )
            {
                failures.Add(
                    $"DetailedPage does not contain expected equivalent quantity '{expect.EquivalentQuantity.Amount} {expect.EquivalentQuantity.Unit}'."
                );
            }

            if (
                !QuantityEquivalence.ContainsEquivalentQuantity(
                    turnResult.ReplyText,
                    expect.EquivalentQuantity.Amount,
                    expect.EquivalentQuantity.Unit
                )
            )
            {
                failures.Add(
                    $"ReplyText '{turnResult.ReplyText}' does not contain expected equivalent quantity '{expect.EquivalentQuantity.Amount} {expect.EquivalentQuantity.Unit}'."
                );
            }
        }

        if (!string.IsNullOrWhiteSpace(expect.ReplyPackageId))
        {
            if (
                turnResult.PackageHistoryPage is null
                || !string.Equals(
                    turnResult.PackageHistoryPage.PackageId.ToString(),
                    expect.ReplyPackageId,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                failures.Add(
                    $"PackageHistoryPage.PackageId mismatch: expected '{expect.ReplyPackageId}', actual '{turnResult.PackageHistoryPage?.PackageId}'."
                );
            }

            if (
                !turnResult.ReplyText.Contains(
                    expect.ReplyPackageId,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                failures.Add(
                    $"ReplyText '{turnResult.ReplyText}' does not contain expected package ID '{expect.ReplyPackageId}'."
                );
            }
        }

        if (!string.IsNullOrWhiteSpace(expect.Reply))
        {
            var replyLower = turnResult.ReplyText.ToLowerInvariant();
            if (expect.Reply.Contains("Уточнить количество", StringComparison.OrdinalIgnoreCase))
            {
                var asksQuantity =
                    replyLower.Contains("количеств", StringComparison.Ordinal)
                    || replyLower.Contains("сколько", StringComparison.Ordinal);
                var asksUnit = replyLower.Contains("единиц", StringComparison.Ordinal);
                if (!asksQuantity || !asksUnit)
                {
                    failures.Add(
                        $"Missing-quantity reply '{turnResult.ReplyText}' must ask for both quantity and unit."
                    );
                }

                if (
                    receiptSuccessTokens.Any(token =>
                        replyLower.Contains(token, StringComparison.Ordinal)
                    )
                )
                {
                    failures.Add(
                        $"Missing-quantity reply '{turnResult.ReplyText}' must not claim receipt success."
                    );
                }
            }
            else if (expect.Reply.Contains("Обычный ответ", StringComparison.OrdinalIgnoreCase))
            {
                if (
                    receiptSuccessTokens.Any(token =>
                        replyLower.Contains(token, StringComparison.Ordinal)
                    )
                )
                {
                    failures.Add(
                        $"Ordinary reply '{turnResult.ReplyText}' must not claim receipt success."
                    );
                }
            }
        }
    }

    private static void ValidateJsonSubset(
        string path,
        JsonElement expected,
        JsonElement actual,
        List<string> failures
    )
    {
        if (expected.ValueKind == JsonValueKind.Object)
        {
            if (actual.ValueKind != JsonValueKind.Object)
            {
                failures.Add($"{path}: expected JSON object, actual {actual.ValueKind}.");
                return;
            }

            foreach (var prop in expected.EnumerateObject())
            {
                if (!actual.TryGetProperty(prop.Name, out var actualProp))
                {
                    failures.Add($"{path}.{prop.Name}: missing expected property.");
                    continue;
                }

                ValidateJsonSubset($"{path}.{prop.Name}", prop.Value, actualProp, failures);
            }

            return;
        }

        if (expected.ValueKind == JsonValueKind.Array)
        {
            if (actual.ValueKind != JsonValueKind.Array)
            {
                failures.Add($"{path}: expected JSON array, actual {actual.ValueKind}.");
                return;
            }

            if (actual.GetArrayLength() != expected.GetArrayLength())
            {
                failures.Add(
                    $"{path}: array length mismatch, expected {expected.GetArrayLength()}, actual {actual.GetArrayLength()}."
                );
                return;
            }

            for (var i = 0; i < expected.GetArrayLength(); i++)
            {
                ValidateJsonSubset($"{path}[{i}]", expected[i], actual[i], failures);
            }

            return;
        }

        if (expected.ValueKind == JsonValueKind.String && actual.ValueKind == JsonValueKind.String)
        {
            if (
                !string.Equals(
                    expected.GetString(),
                    actual.GetString(),
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                failures.Add(
                    $"{path}: expected '{expected.GetString()}', actual '{actual.GetString()}'."
                );
            }

            return;
        }

        if (!string.Equals(expected.GetRawText(), actual.GetRawText(), StringComparison.Ordinal))
        {
            failures.Add(
                $"{path}: expected '{expected.GetRawText()}', actual '{actual.GetRawText()}'."
            );
        }
    }

    private static string? GetExpectedString(JsonElement? arguments, string propertyName)
    {
        if (
            !arguments.HasValue
            || arguments.Value.ValueKind != JsonValueKind.Object
            || !arguments.Value.TryGetProperty(propertyName, out var el)
            || el.ValueKind != JsonValueKind.String
        )
        {
            return null;
        }

        return el.GetString();
    }

    private static Guid? GetExpectedGuid(JsonElement? arguments, string propertyName)
    {
        var raw = GetExpectedString(arguments, propertyName);
        return Guid.TryParse(raw, out var parsed) ? parsed : null;
    }

    private static Guid? GetExpectedIngredientCanonicalId(JsonElement? arguments)
    {
        if (
            !arguments.HasValue
            || arguments.Value.ValueKind != JsonValueKind.Object
            || !arguments.Value.TryGetProperty("ingredients", out var ingredients)
            || ingredients.ValueKind != JsonValueKind.Array
            || ingredients.GetArrayLength() == 0
        )
        {
            return null;
        }

        var first = ingredients[0];
        if (
            first.ValueKind == JsonValueKind.Object
            && first.TryGetProperty("canonicalIngredientId", out var idEl)
            && Guid.TryParse(idEl.GetString(), out var parsed)
        )
        {
            return parsed;
        }

        return null;
    }
}
