using System.Text;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Turns;

public sealed class InventoryTextTurnHandler : IInventoryTextTurnHandler
{
    private const int maxIdempotencyKeyUtf8Bytes = 256;
    private const string stockCommand = "/stock";

    private readonly IApplicationActorContext actorContext;
    private readonly IInventoryToolBinder toolBinder;
    private readonly IInventoryToolAdapter toolAdapter;
    private readonly ICanonicalIngredientQueries canonicalIngredientQueries;
    private readonly IInventoryTextTurnModel model;

    public InventoryTextTurnHandler(
        IApplicationActorContext actorContext,
        IInventoryToolBinder toolBinder,
        IInventoryToolAdapter toolAdapter,
        ICanonicalIngredientQueries canonicalIngredientQueries,
        IInventoryTextTurnModel model
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.toolBinder = toolBinder ?? throw new ArgumentNullException(nameof(toolBinder));
        this.toolAdapter = toolAdapter ?? throw new ArgumentNullException(nameof(toolAdapter));
        this.canonicalIngredientQueries =
            canonicalIngredientQueries
            ?? throw new ArgumentNullException(nameof(canonicalIngredientQueries));
        this.model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public async Task<InventoryTextTurnResult> HandleAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryTurnControls controls,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(controls);

        var correlationId = envelope.CorrelationId;
        if (correlationId == Guid.Empty)
        {
            return CreateSimpleFailure(InventoryTurnOutcome.InvalidRequest, correlationId);
        }

        if (this.actorContext.UserId == Guid.Empty)
        {
            return CreateSimpleFailure(InventoryTurnOutcome.AuthenticationRequired, correlationId);
        }

        if (
            !envelope.IsIdentityAllowed
            || !envelope.IsIdentityActive
            || envelope.ResolvedUserId == Guid.Empty
            || envelope.ResolvedUserId != this.actorContext.UserId
        )
        {
            return CreateSimpleFailure(InventoryTurnOutcome.PermissionDenied, correlationId);
        }

        if (envelope.UpdateKind != InventoryTurnUpdateKind.TextMessage)
        {
            return CreateSimpleFailure(InventoryTurnOutcome.UnsupportedUpdateKind, correlationId);
        }

        if (string.IsNullOrWhiteSpace(envelope.Text))
        {
            return CreateSimpleFailure(InventoryTurnOutcome.InvalidRequest, correlationId);
        }

        var trimmedText = envelope.Text.Trim();
        if (trimmedText.StartsWith('/'))
        {
            return await HandleSlashCommandAsync(
                correlationId,
                trimmedText,
                controls,
                cancellationToken
            );
        }

        if (
            controls.MaxModelSteps <= 0
            || controls.MaxToolCalls <= 0
            || controls.TotalTokenBudget <= 0
        )
        {
            return CreateSimpleFailure(InventoryTurnOutcome.InvalidRequest, correlationId);
        }

        InventoryTurnModelContext? modelContext = null;
        if (envelope.TrustedContext is not null)
        {
            var context = envelope.TrustedContext;
            if (
                context.OwnerUserId == Guid.Empty
                || context.OwnerUserId != this.actorContext.UserId
            )
            {
                return CreateSimpleFailure(InventoryTurnOutcome.PermissionDenied, correlationId);
            }

            if (
                !IsCompleteScope(envelope.ConversationScope)
                || !IsCompleteScope(context.ConversationScope)
            )
            {
                return CreateSimpleFailure(InventoryTurnOutcome.InvalidRequest, correlationId);
            }

            if (!ScopesMatchOrdinal(envelope.ConversationScope!, context.ConversationScope!))
            {
                return CreateSimpleFailure(InventoryTurnOutcome.PermissionDenied, correlationId);
            }

            if (
                !TryProjectContextSelection(
                    context.Selection,
                    out modelContext,
                    out var contextClarificationReason
                )
            )
            {
                return CreateContextClarificationFailure(correlationId, contextClarificationReason);
            }
        }

        return await HandleOrdinaryTextAsync(
            correlationId,
            envelope.Text,
            controls,
            modelContext,
            cancellationToken
        );
    }

    private async Task<InventoryTextTurnResult> HandleSlashCommandAsync(
        Guid correlationId,
        string trimmedText,
        InventoryTurnControls controls,
        CancellationToken cancellationToken
    )
    {
        if (!string.Equals(trimmedText, stockCommand, StringComparison.Ordinal))
        {
            return CreateSimpleFailure(InventoryTurnOutcome.UnsupportedCommand, correlationId);
        }

        if (!controls.InventoryGroupEnabled)
        {
            return CreateSimpleFailure(InventoryTurnOutcome.PermissionDenied, correlationId);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var queryResult = await this.toolAdapter.GetDetailedAsync(
            new InventoryDetailedQuery(),
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        if (queryResult.IsSuccess && queryResult.Value is not null)
        {
            return new InventoryTextTurnResult(
                Outcome: InventoryTurnOutcome.StockDetailed,
                CorrelationId: correlationId,
                ReplyText: null,
                DetailedPage: queryResult.Value,
                PackageHistoryPage: null,
                CommittedReceipt: null,
                QueryError: null,
                CommandError: null,
                BindingErrorCode: null,
                TokenUsage: InventoryTurnTokenTotals.Zero,
                ModelStepsExecuted: 0,
                ToolCallsDispatched: 1,
                ProposalTrace: [],
                DispatchTrace:
                [
                    new InventoryToolDispatchTraceEntry(
                        correlationId,
                        1,
                        InventoryTurnTraceTool.InventoryGetDetailed,
                        InventoryToolDispatchOutcome.Succeeded
                    ),
                ]
            );
        }

        return new InventoryTextTurnResult(
            Outcome: InventoryTurnOutcome.ApplicationFailed,
            CorrelationId: correlationId,
            ReplyText: null,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: queryResult.Error,
            CommandError: null,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 1,
            ProposalTrace: [],
            DispatchTrace:
            [
                new InventoryToolDispatchTraceEntry(
                    correlationId,
                    1,
                    InventoryTurnTraceTool.InventoryGetDetailed,
                    InventoryToolDispatchOutcome.ApplicationFailed
                ),
            ]
        );
    }

    private async Task<InventoryTextTurnResult> HandleOrdinaryTextAsync(
        Guid correlationId,
        string userText,
        InventoryTurnControls controls,
        InventoryTurnModelContext? modelContext,
        CancellationToken cancellationToken
    )
    {
        var hasUsableKey = IsUsableIdempotencyKey(controls.MutationIdempotencyKey);
        var mutationsPermitted =
            controls.InventoryGroupEnabled
            && controls.WritesEnabled
            && this.actorContext.CanMutateDomain
            && hasUsableKey;
        var activePolicy = new InventoryToolPolicy(
            controls.InventoryGroupEnabled,
            mutationsPermitted,
            controls.CanonicalGroupEnabled
        );
        var availableTools = FilterToolsForContext(
            this.toolBinder.DiscoverTools(activePolicy),
            modelContext,
            out var allowedContextToolNames
        );

        long actualTokens = 0;
        long estimatedTokens = 0;
        long totalBudget = controls.TotalTokenBudget;
        var modelStepsExecuted = 0;
        var toolCallsDispatched = 0;
        var seenCallIds = new HashSet<string>(StringComparer.Ordinal);
        var observations = new List<InventoryTurnToolObservation>();
        var proposalTrace = new List<InventoryToolProposalTraceEntry>();
        var dispatchTrace = new List<InventoryToolDispatchTraceEntry>();
        InventoryDetailedPage? lastDetailedPage = null;
        InventoryPackageHistoryPage? lastPackageHistoryPage = null;
        CanonicalIngredientSearchPage? lastCanonicalSearchPage = null;
        CanonicalIngredientCandidate? resolvedCandidate = null;

        InventoryTextTurnResult Finish(
            InventoryTurnOutcome outcome,
            string? replyText = null,
            RecordInventoryReceiptResult? committedReceipt = null,
            QueryError? queryError = null,
            CommandError? commandError = null,
            InventoryToolBindingErrorCode? bindingErrorCode = null,
            CanonicalResolutionStopReason? clarificationReason = null
        ) =>
            new(
                Outcome: outcome,
                CorrelationId: correlationId,
                ReplyText: replyText,
                DetailedPage: lastDetailedPage,
                PackageHistoryPage: lastPackageHistoryPage,
                CommittedReceipt: committedReceipt,
                QueryError: queryError,
                CommandError: commandError,
                BindingErrorCode: bindingErrorCode,
                TokenUsage: new InventoryTurnTokenTotals(actualTokens, estimatedTokens),
                ModelStepsExecuted: modelStepsExecuted,
                ToolCallsDispatched: toolCallsDispatched,
                ProposalTrace: proposalTrace.ToArray(),
                DispatchTrace: dispatchTrace.ToArray(),
                CanonicalSearchPage: lastCanonicalSearchPage,
                ClarificationReason: clarificationReason
            );

        void RecordProposal(InventoryTurnTraceTool tool, InventoryToolProposalOutcome outcome) =>
            proposalTrace.Add(
                new InventoryToolProposalTraceEntry(
                    correlationId,
                    proposalTrace.Count + 1,
                    tool,
                    outcome
                )
            );

        void RecordDispatch(InventoryTurnTraceTool tool, InventoryToolDispatchOutcome outcome) =>
            dispatchTrace.Add(
                new InventoryToolDispatchTraceEntry(
                    correlationId,
                    dispatchTrace.Count + 1,
                    tool,
                    outcome
                )
            );

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var totalTokens = SaturatingAdd(actualTokens, estimatedTokens);
            var remainingTokens = totalBudget - totalTokens;
            if (remainingTokens <= 0)
            {
                return Finish(InventoryTurnOutcome.TokenBudgetExhausted);
            }

            if (modelStepsExecuted >= controls.MaxModelSteps)
            {
                return Finish(InventoryTurnOutcome.IterationLimitExceeded);
            }

            var request = new InventoryTurnModelRequest(
                CorrelationId: correlationId,
                UserText: userText,
                AvailableTools: availableTools,
                RemainingTokenBudget: (int)remainingTokens,
                ToolObservations: observations.ToArray(),
                Context: modelContext
            );

            modelStepsExecuted++;
            InventoryTurnModelStepResult? stepResult;
            try
            {
                stepResult = await this.model.StepAsync(request, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (stepResult is null)
            {
                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            var proposal = stepResult.Proposal;
            var traceTool = proposal is not null
                ? MapTraceTool(proposal.ToolName)
                : InventoryTurnTraceTool.Unknown;

            if (!IsValidUsage(stepResult.Usage))
            {
                if (proposal is not null)
                {
                    RecordProposal(traceTool, InventoryToolProposalOutcome.RejectedInvalidUsage);
                }

                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            var stepTokens = (long)stepResult.Usage.InputTokens + stepResult.Usage.OutputTokens;
            var overspent = stepTokens > remainingTokens;
            if (stepResult.Usage.Kind == InventoryTokenUsageKind.Actual)
            {
                actualTokens = SaturatingAdd(actualTokens, stepTokens);
            }
            else
            {
                estimatedTokens = SaturatingAdd(estimatedTokens, stepTokens);
            }

            var hasProposal = proposal is not null;
            var hasFinalText = !string.IsNullOrWhiteSpace(stepResult.FinalText);
            if (hasProposal == hasFinalText)
            {
                if (hasProposal)
                {
                    RecordProposal(
                        traceTool,
                        InventoryToolProposalOutcome.RejectedMalformedProposal
                    );
                }

                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            if (overspent)
            {
                if (hasProposal)
                {
                    RecordProposal(traceTool, InventoryToolProposalOutcome.RejectedBudgetExceeded);
                }

                return Finish(InventoryTurnOutcome.TokenBudgetExhausted);
            }

            if (hasFinalText)
            {
                return Finish(InventoryTurnOutcome.TextReply, replyText: stepResult.FinalText);
            }

            if (toolCallsDispatched >= controls.MaxToolCalls)
            {
                RecordProposal(
                    traceTool,
                    InventoryToolProposalOutcome.RejectedToolAllowanceExhausted
                );

                return Finish(InventoryTurnOutcome.IterationLimitExceeded);
            }

            if (string.IsNullOrWhiteSpace(proposal!.CallId))
            {
                RecordProposal(traceTool, InventoryToolProposalOutcome.RejectedInvalidCallId);

                return Finish(InventoryTurnOutcome.ProposalRejected);
            }

            var normalizedCallId = proposal.CallId.Trim();
            if (!seenCallIds.Add(normalizedCallId))
            {
                RecordProposal(traceTool, InventoryToolProposalOutcome.RejectedDuplicateCallId);

                return Finish(InventoryTurnOutcome.ProposalRejected);
            }

            if (
                allowedContextToolNames is not null
                && (
                    proposal.ToolName is null
                    || !allowedContextToolNames.Contains(proposal.ToolName)
                )
            )
            {
                RecordProposal(traceTool, InventoryToolProposalOutcome.RejectedToolNotAvailable);

                return Finish(
                    InventoryTurnOutcome.ProposalRejected,
                    bindingErrorCode: InventoryToolBindingErrorCode.ToolNotAvailable
                );
            }

            var bindResult = this.toolBinder.Bind(
                activePolicy,
                proposal.ToolName,
                proposal.ArgumentsJson
            );
            if (!bindResult.IsSuccess || bindResult.BoundCall is null)
            {
                var errorCode = bindResult.Error?.Code ?? InventoryToolBindingErrorCode.InvalidJson;
                var proposalOutcome =
                    errorCode == InventoryToolBindingErrorCode.ToolNotAvailable
                        ? InventoryToolProposalOutcome.RejectedToolNotAvailable
                        : InventoryToolProposalOutcome.RejectedInvalidArguments;
                RecordProposal(traceTool, proposalOutcome);

                return Finish(InventoryTurnOutcome.ProposalRejected, bindingErrorCode: errorCode);
            }

            if (
                modelContext is not null
                && !MatchesModelContextConstraint(bindResult.BoundCall, modelContext)
            )
            {
                RecordProposal(
                    traceTool,
                    InventoryToolProposalOutcome.RejectedContextConstraintMismatch
                );

                return Finish(
                    InventoryTurnOutcome.ProposalRejected,
                    bindingErrorCode: InventoryToolBindingErrorCode.InvalidPropertyValue
                );
            }

            if (resolvedCandidate is not null)
            {
                if (bindResult.BoundCall is not BoundInventoryGetDetailedCall resolvedDetailedCall)
                {
                    RecordProposal(
                        traceTool,
                        InventoryToolProposalOutcome.RejectedToolNotAvailable
                    );

                    return Finish(
                        InventoryTurnOutcome.ProposalRejected,
                        bindingErrorCode: InventoryToolBindingErrorCode.ToolNotAvailable
                    );
                }

                if (
                    !MatchesResolvedCanonicalCandidate(
                        resolvedDetailedCall.Query,
                        resolvedCandidate
                    )
                )
                {
                    RecordProposal(
                        traceTool,
                        InventoryToolProposalOutcome.RejectedCanonicalBindingMismatch
                    );

                    return Finish(
                        InventoryTurnOutcome.ProposalRejected,
                        bindingErrorCode: InventoryToolBindingErrorCode.InvalidPropertyValue
                    );
                }
            }

            RecordProposal(traceTool, InventoryToolProposalOutcome.Accepted);

            cancellationToken.ThrowIfCancellationRequested();

            switch (bindResult.BoundCall)
            {
                case BoundCanonicalSearchIngredientsCall canonicalSearch:
                {
                    toolCallsDispatched++;
                    var queryResult = await this.canonicalIngredientQueries.SearchAsync(
                        canonicalSearch.Query,
                        cancellationToken
                    );
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!queryResult.IsSuccess || queryResult.Value is null)
                    {
                        RecordDispatch(
                            InventoryTurnTraceTool.CanonicalSearchIngredients,
                            InventoryToolDispatchOutcome.ApplicationFailed
                        );

                        return Finish(
                            InventoryTurnOutcome.ApplicationFailed,
                            queryError: queryResult.Error
                        );
                    }

                    RecordDispatch(
                        InventoryTurnTraceTool.CanonicalSearchIngredients,
                        InventoryToolDispatchOutcome.Succeeded
                    );
                    var searchPage = queryResult.Value;
                    lastCanonicalSearchPage = searchPage;

                    if (
                        !TryResolveUniqueCandidate(
                            searchPage,
                            out var uniqueCandidate,
                            out var stopReason
                        )
                    )
                    {
                        return Finish(
                            InventoryTurnOutcome.ClarificationRequired,
                            clarificationReason: stopReason
                        );
                    }

                    resolvedCandidate = uniqueCandidate;
                    activePolicy = activePolicy with
                    {
                        CanonicalGroupEnabled = false,
                        MutationsPermitted = false,
                        RestrictToDetailedRead = true,
                    };
                    availableTools = this.toolBinder.DiscoverTools(activePolicy);
                    observations.Add(
                        new CanonicalIngredientSearchToolObservation(normalizedCallId, searchPage)
                    );
                    break;
                }

                case BoundInventoryGetDetailedCall getDetailed:
                {
                    toolCallsDispatched++;
                    var queryResult = await this.toolAdapter.GetDetailedAsync(
                        getDetailed.Query,
                        cancellationToken
                    );
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!queryResult.IsSuccess || queryResult.Value is null)
                    {
                        RecordDispatch(
                            InventoryTurnTraceTool.InventoryGetDetailed,
                            InventoryToolDispatchOutcome.ApplicationFailed
                        );

                        return Finish(
                            InventoryTurnOutcome.ApplicationFailed,
                            queryError: queryResult.Error
                        );
                    }

                    RecordDispatch(
                        InventoryTurnTraceTool.InventoryGetDetailed,
                        InventoryToolDispatchOutcome.Succeeded
                    );
                    lastDetailedPage = queryResult.Value;
                    lastPackageHistoryPage = null;
                    observations.Add(
                        new InventoryDetailedToolObservation(normalizedCallId, queryResult.Value)
                    );
                    break;
                }

                case BoundInventoryListPackageHistoryCall listHistory:
                {
                    toolCallsDispatched++;
                    var queryResult = await this.toolAdapter.ListPackageHistoryAsync(
                        listHistory.Query,
                        cancellationToken
                    );
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!queryResult.IsSuccess || queryResult.Value is null)
                    {
                        RecordDispatch(
                            InventoryTurnTraceTool.InventoryListPackageHistory,
                            InventoryToolDispatchOutcome.ApplicationFailed
                        );

                        return Finish(
                            InventoryTurnOutcome.ApplicationFailed,
                            queryError: queryResult.Error
                        );
                    }

                    RecordDispatch(
                        InventoryTurnTraceTool.InventoryListPackageHistory,
                        InventoryToolDispatchOutcome.Succeeded
                    );
                    lastPackageHistoryPage = queryResult.Value;
                    lastDetailedPage = null;
                    observations.Add(
                        new InventoryPackageHistoryToolObservation(
                            normalizedCallId,
                            queryResult.Value
                        )
                    );
                    break;
                }

                case BoundInventoryRecordReceiptCall recordReceipt:
                {
                    toolCallsDispatched++;
                    var commandResult = await this.toolAdapter.RecordReceiptAsync(
                        recordReceipt.Arguments,
                        controls.MutationIdempotencyKey!,
                        cancellationToken
                    );
                    if (!commandResult.IsSuccess || commandResult.Value is null)
                    {
                        RecordDispatch(
                            InventoryTurnTraceTool.InventoryRecordReceipt,
                            InventoryToolDispatchOutcome.ApplicationFailed
                        );

                        return Finish(
                            InventoryTurnOutcome.ApplicationFailed,
                            commandError: commandResult.Error
                        );
                    }

                    RecordDispatch(
                        InventoryTurnTraceTool.InventoryRecordReceipt,
                        InventoryToolDispatchOutcome.Succeeded
                    );

                    return Finish(
                        InventoryTurnOutcome.ReceiptCommitted,
                        committedReceipt: commandResult.Value
                    );
                }

                default:
                {
                    return Finish(
                        InventoryTurnOutcome.ProposalRejected,
                        bindingErrorCode: InventoryToolBindingErrorCode.ToolNotAvailable
                    );
                }
            }
        }
    }

    private static bool IsValidUsage(InventoryTokenUsage? usage)
    {
        if (usage is null)
        {
            return false;
        }

        if (usage.InputTokens < 0 || usage.OutputTokens < 0)
        {
            return false;
        }

        return usage.Kind is InventoryTokenUsageKind.Actual or InventoryTokenUsageKind.Estimated;
    }

    private static bool IsUsableIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return false;
        }

        if (idempotencyKey.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        return Encoding.UTF8.GetByteCount(idempotencyKey.AsSpan().Trim())
            <= maxIdempotencyKeyUtf8Bytes;
    }

    private static InventoryTurnTraceTool MapTraceTool(string? toolName) =>
        toolName switch
        {
            InventoryToolNames.GetDetailed => InventoryTurnTraceTool.InventoryGetDetailed,
            InventoryToolNames.ListPackageHistory =>
                InventoryTurnTraceTool.InventoryListPackageHistory,
            InventoryToolNames.RecordReceipt => InventoryTurnTraceTool.InventoryRecordReceipt,
            InventoryToolNames.CanonicalSearchIngredients =>
                InventoryTurnTraceTool.CanonicalSearchIngredients,
            _ => InventoryTurnTraceTool.Unknown,
        };

    private static bool TryResolveUniqueCandidate(
        CanonicalIngredientSearchPage page,
        out CanonicalIngredientCandidate? candidate,
        out CanonicalResolutionStopReason? stopReason
    )
    {
        candidate = null;
        stopReason = null;

        if (page.MatchStatus == CanonicalIngredientMatchStatus.NoMatch)
        {
            stopReason = CanonicalResolutionStopReason.NoMatch;
            return false;
        }

        if (page.MatchStatus == CanonicalIngredientMatchStatus.Ambiguous)
        {
            stopReason = CanonicalResolutionStopReason.Ambiguous;
            return false;
        }

        if (
            page.MatchStatus != CanonicalIngredientMatchStatus.Unique
            || page.TotalRows != 1
            || page.HasMore
            || (page.Items is not null && page.Items.Count > 1)
        )
        {
            stopReason = CanonicalResolutionStopReason.InconsistentUniquePage;
            return false;
        }

        if (page.Items is null || page.Items.Count == 0 || page.Items[0] is null)
        {
            stopReason = CanonicalResolutionStopReason.MissingCandidate;
            return false;
        }

        var item = page.Items[0];
        if (!item.IsActive)
        {
            stopReason = CanonicalResolutionStopReason.InactiveCandidate;
            return false;
        }

        if (
            item.Ingredient is null
            || item.Ingredient.CanonicalIngredientId is null
            || item.Ingredient.CanonicalIngredientId.Value == Guid.Empty
            || string.IsNullOrWhiteSpace(item.Name)
            || (
                item.Ingredient.IngredientKind is not null
                && !InventoryToolDefinitions.AllowedIngredientKinds.Contains(
                    item.Ingredient.IngredientKind
                )
            )
        )
        {
            stopReason = CanonicalResolutionStopReason.InvalidCandidate;
            return false;
        }

        candidate = item;
        return true;
    }

    private static bool MatchesResolvedCanonicalCandidate(
        InventoryDetailedQuery query,
        CanonicalIngredientCandidate resolvedCandidate
    )
    {
        if (query.Ingredients is null || query.Ingredients.Count != 1)
        {
            return false;
        }

        var filter = query.Ingredients[0];
        if (
            filter is null
            || filter.CanonicalIngredientId is null
            || filter.CanonicalIngredientId.Value
                != resolvedCandidate.Ingredient.CanonicalIngredientId!.Value
        )
        {
            return false;
        }

        if (
            filter.IngredientKind is not null
            && !string.Equals(
                filter.IngredientKind,
                resolvedCandidate.Ingredient.IngredientKind,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        return true;
    }

    private static long SaturatingAdd(long left, long right)
    {
        if (right > 0 && left > long.MaxValue - right)
        {
            return long.MaxValue;
        }

        return left + right;
    }

    private static bool IsCompleteScope(InventoryTurnConversationScope? scope) =>
        scope is not null
        && !string.IsNullOrWhiteSpace(scope.BotKey)
        && !string.IsNullOrWhiteSpace(scope.ChatKey)
        && !string.IsNullOrWhiteSpace(scope.ChannelOrThreadKey);

    private static bool ScopesMatchOrdinal(
        InventoryTurnConversationScope left,
        InventoryTurnConversationScope right
    ) =>
        string.Equals(left.BotKey, right.BotKey, StringComparison.Ordinal)
        && string.Equals(left.ChatKey, right.ChatKey, StringComparison.Ordinal)
        && string.Equals(
            left.ChannelOrThreadKey,
            right.ChannelOrThreadKey,
            StringComparison.Ordinal
        );

    private static bool IsValidKnownIngredient(InventoryKnownIngredient? ingredient) =>
        ingredient is not null
        && ingredient.CanonicalIngredientId != Guid.Empty
        && !string.IsNullOrWhiteSpace(ingredient.Name)
        && (
            ingredient.IngredientKind is null
            || InventoryToolDefinitions.AllowedIngredientKinds.Contains(ingredient.IngredientKind)
        );

    private static bool TryProjectContextSelection(
        InventoryTurnContextSelection? selection,
        out InventoryTurnModelContext? projectedContext,
        out InventoryTurnContextClarificationReason clarificationReason
    )
    {
        projectedContext = null;
        clarificationReason = InventoryTurnContextClarificationReason.MissingSelection;

        switch (selection)
        {
            case null:
                return false;

            case KnownIngredientTurnSelection knownSelection:
                if (!IsValidKnownIngredient(knownSelection.Ingredient))
                {
                    clarificationReason =
                        InventoryTurnContextClarificationReason.InvalidKnownIngredient;
                    return false;
                }

                projectedContext = new KnownIngredientModelContext(knownSelection.Ingredient!);
                return true;

            case PendingReceiptClarificationTurnSelection receiptSelection:
                if (!IsValidKnownIngredient(receiptSelection.Ingredient))
                {
                    clarificationReason =
                        InventoryTurnContextClarificationReason.InvalidKnownIngredient;
                    return false;
                }

                projectedContext = new PendingReceiptClarificationModelContext(
                    receiptSelection.Ingredient!
                );
                return true;

            case SelectedPackageTurnSelection packageSelection:
            {
                if (
                    packageSelection.KnownPackageIds is null
                    || packageSelection.KnownPackageIds.Count == 0
                )
                {
                    clarificationReason =
                        InventoryTurnContextClarificationReason.InvalidPackageCandidates;
                    return false;
                }

                var knownPackageIds = new HashSet<Guid>();
                foreach (var candidateId in packageSelection.KnownPackageIds)
                {
                    if (candidateId == Guid.Empty)
                    {
                        clarificationReason =
                            InventoryTurnContextClarificationReason.InvalidPackageCandidates;
                        return false;
                    }

                    knownPackageIds.Add(candidateId);
                }

                if (
                    packageSelection.SelectedPackageId is null
                    || packageSelection.SelectedPackageId.Value == Guid.Empty
                )
                {
                    clarificationReason =
                        InventoryTurnContextClarificationReason.MissingSelectedPackage;
                    return false;
                }

                if (!knownPackageIds.Contains(packageSelection.SelectedPackageId.Value))
                {
                    clarificationReason =
                        InventoryTurnContextClarificationReason.UnknownSelectedPackage;
                    return false;
                }

                projectedContext = new SelectedPackageModelContext(
                    packageSelection.SelectedPackageId.Value
                );
                return true;
            }

            default:
                return false;
        }
    }

    private static IReadOnlyList<ToolDefinition> FilterToolsForContext(
        IReadOnlyList<ToolDefinition> discoveredTools,
        InventoryTurnModelContext? modelContext,
        out HashSet<string>? allowedToolNames
    )
    {
        if (modelContext is null)
        {
            allowedToolNames = null;
            return discoveredTools;
        }

        var filtered = new List<ToolDefinition>(discoveredTools.Count);
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tool in discoveredTools)
        {
            var permittedForContext = modelContext switch
            {
                KnownIngredientModelContext => tool.Name
                    is InventoryToolNames.GetDetailed
                        or InventoryToolNames.RecordReceipt,
                SelectedPackageModelContext => tool.Name == InventoryToolNames.ListPackageHistory,
                PendingReceiptClarificationModelContext => tool.Name
                    == InventoryToolNames.RecordReceipt,
                _ => false,
            };

            if (permittedForContext)
            {
                filtered.Add(tool);
                names.Add(tool.Name);
            }
        }

        allowedToolNames = names;
        return Array.AsReadOnly(filtered.ToArray());
    }

    private static bool MatchesModelContextConstraint(
        InventoryBoundToolCall boundCall,
        InventoryTurnModelContext modelContext
    ) =>
        (modelContext, boundCall) switch
        {
            (
                KnownIngredientModelContext knownContext,
                BoundInventoryGetDetailedCall detailedCall
            ) => MatchesKnownIngredientDetailedQuery(detailedCall.Query, knownContext.Ingredient),
            (
                KnownIngredientModelContext knownContext,
                BoundInventoryRecordReceiptCall receiptCall
            ) => MatchesKnownIngredientReceipt(receiptCall.Arguments, knownContext.Ingredient),
            (
                SelectedPackageModelContext packageContext,
                BoundInventoryListPackageHistoryCall historyCall
            ) => packageContext.SelectedPackageId != Guid.Empty
                && historyCall.Query.PackageId == packageContext.SelectedPackageId,
            (
                PendingReceiptClarificationModelContext receiptContext,
                BoundInventoryRecordReceiptCall receiptCall
            ) => MatchesKnownIngredientReceipt(receiptCall.Arguments, receiptContext.Ingredient),
            _ => false,
        };

    private static bool MatchesKnownIngredientDetailedQuery(
        InventoryDetailedQuery query,
        InventoryKnownIngredient knownIngredient
    )
    {
        if (query.Ingredients is null || query.Ingredients.Count != 1)
        {
            return false;
        }

        var filter = query.Ingredients[0];
        if (
            filter is null
            || filter.CanonicalIngredientId is null
            || filter.CanonicalIngredientId.Value != knownIngredient.CanonicalIngredientId
        )
        {
            return false;
        }

        if (
            filter.IngredientKind is not null
            && !string.Equals(
                filter.IngredientKind,
                knownIngredient.IngredientKind,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        return true;
    }

    private static bool MatchesKnownIngredientReceipt(
        InventoryReceiptArguments arguments,
        InventoryKnownIngredient knownIngredient
    )
    {
        if (
            arguments.CanonicalIngredientId is null
            || arguments.CanonicalIngredientId.Value != knownIngredient.CanonicalIngredientId
        )
        {
            return false;
        }

        if (
            arguments.IngredientKind is not null
            && !string.Equals(
                arguments.IngredientKind,
                knownIngredient.IngredientKind,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        return true;
    }

    private static InventoryTextTurnResult CreateContextClarificationFailure(
        Guid correlationId,
        InventoryTurnContextClarificationReason reason
    ) =>
        new(
            Outcome: InventoryTurnOutcome.ClarificationRequired,
            CorrelationId: correlationId,
            ReplyText: null,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: null,
            CommandError: null,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: [],
            ContextClarificationReason: reason
        );

    private static InventoryTextTurnResult CreateSimpleFailure(
        InventoryTurnOutcome outcome,
        Guid correlationId
    ) =>
        new(
            Outcome: outcome,
            CorrelationId: correlationId,
            ReplyText: null,
            DetailedPage: null,
            PackageHistoryPage: null,
            CommittedReceipt: null,
            QueryError: null,
            CommandError: null,
            BindingErrorCode: null,
            TokenUsage: InventoryTurnTokenTotals.Zero,
            ModelStepsExecuted: 0,
            ToolCallsDispatched: 0,
            ProposalTrace: [],
            DispatchTrace: []
        );
}
