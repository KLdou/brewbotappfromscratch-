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

    private static readonly InventoryDomainDescriptor inventoryDomainDescriptor = new(
        InventoryToolDefinitions.InventoryGroupName,
        "Physical ingredient stock, receipts, and package history."
    );

    private static readonly InventoryDomainDescriptor canonicalDomainDescriptor = new(
        InventoryToolDefinitions.CanonicalGroupName,
        "Canonical ingredient reference lookup."
    );

    private static readonly IReadOnlyList<InventoryDomainDescriptor> emptyDomainDescriptors =
        Array.Empty<InventoryDomainDescriptor>();

    private readonly IApplicationActorContext actorContext;
    private readonly IInventoryToolBinder toolBinder;
    private readonly IInventoryToolAdapter toolAdapter;
    private readonly ICanonicalIngredientQueries canonicalIngredientQueries;
    private readonly IInventoryTextTurnModel model;
    private readonly IInventoryDomainDiscoveryModel? domainDiscoveryModel;
    private readonly IInventoryTokenMeter? tokenMeter;

    public InventoryTextTurnHandler(
        IApplicationActorContext actorContext,
        IInventoryToolBinder toolBinder,
        IInventoryToolAdapter toolAdapter,
        ICanonicalIngredientQueries canonicalIngredientQueries,
        IInventoryTextTurnModel model
    )
        : this(
            actorContext,
            toolBinder,
            toolAdapter,
            canonicalIngredientQueries,
            model,
            domainDiscoveryModel: null,
            requireDiscoveryModel: false,
            tokenMeter: null,
            requireTokenMeter: false
        ) { }

    public InventoryTextTurnHandler(
        IApplicationActorContext actorContext,
        IInventoryToolBinder toolBinder,
        IInventoryToolAdapter toolAdapter,
        ICanonicalIngredientQueries canonicalIngredientQueries,
        IInventoryTextTurnModel model,
        IInventoryDomainDiscoveryModel domainDiscoveryModel
    )
        : this(
            actorContext,
            toolBinder,
            toolAdapter,
            canonicalIngredientQueries,
            model,
            domainDiscoveryModel,
            requireDiscoveryModel: true,
            tokenMeter: null,
            requireTokenMeter: false
        ) { }

    public InventoryTextTurnHandler(
        IApplicationActorContext actorContext,
        IInventoryToolBinder toolBinder,
        IInventoryToolAdapter toolAdapter,
        ICanonicalIngredientQueries canonicalIngredientQueries,
        IInventoryTextTurnModel model,
        IInventoryDomainDiscoveryModel domainDiscoveryModel,
        IInventoryTokenMeter tokenMeter
    )
        : this(
            actorContext,
            toolBinder,
            toolAdapter,
            canonicalIngredientQueries,
            model,
            domainDiscoveryModel,
            requireDiscoveryModel: true,
            tokenMeter,
            requireTokenMeter: true
        ) { }

    private InventoryTextTurnHandler(
        IApplicationActorContext actorContext,
        IInventoryToolBinder toolBinder,
        IInventoryToolAdapter toolAdapter,
        ICanonicalIngredientQueries canonicalIngredientQueries,
        IInventoryTextTurnModel model,
        IInventoryDomainDiscoveryModel? domainDiscoveryModel,
        bool requireDiscoveryModel,
        IInventoryTokenMeter? tokenMeter,
        bool requireTokenMeter
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.toolBinder = toolBinder ?? throw new ArgumentNullException(nameof(toolBinder));
        this.toolAdapter = toolAdapter ?? throw new ArgumentNullException(nameof(toolAdapter));
        this.canonicalIngredientQueries =
            canonicalIngredientQueries
            ?? throw new ArgumentNullException(nameof(canonicalIngredientQueries));
        this.model = model ?? throw new ArgumentNullException(nameof(model));
        this.domainDiscoveryModel = requireDiscoveryModel
            ? domainDiscoveryModel ?? throw new ArgumentNullException(nameof(domainDiscoveryModel))
            : null;
        this.tokenMeter = requireTokenMeter
            ? tokenMeter ?? throw new ArgumentNullException(nameof(tokenMeter))
            : null;
    }

    public Task<InventoryTextTurnResult> ProposeAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryTurnControls controls,
        CancellationToken cancellationToken = default
    ) => this.HandleCoreAsync(envelope, controls, proposeOnly: true, cancellationToken);

    public Task<InventoryTextTurnResult> HandleAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryTurnControls controls,
        CancellationToken cancellationToken = default
    ) => this.HandleCoreAsync(envelope, controls, proposeOnly: false, cancellationToken);

    private async Task<InventoryTextTurnResult> HandleCoreAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryTurnControls controls,
        bool proposeOnly,
        CancellationToken cancellationToken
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
            proposeOnly,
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
        bool proposeOnly,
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
        var isDynamicMode = this.domainDiscoveryModel is not null;
        var discoveredTools = this.toolBinder.DiscoverTools(activePolicy);
        IReadOnlyList<ToolDefinition> availableTools;
        HashSet<string>? allowedToolNames;
        if (isDynamicMode)
        {
            availableTools = NarrowDynamicTools(
                discoveredTools,
                activePolicy,
                modelContext,
                previousAllowedNames: null,
                out var dynamicAllowedNames
            );
            allowedToolNames = dynamicAllowedNames;
        }
        else
        {
            availableTools = FilterToolsForContext(
                discoveredTools,
                modelContext,
                out allowedToolNames
            );
        }

        var tokenLedger = new TurnTokenLedger(controls.TotalTokenBudget);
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
            CanonicalResolutionStopReason? clarificationReason = null,
            InventoryReceiptArguments? proposedReceipt = null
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
                TokenUsage: tokenLedger.ToTotals(),
                ModelStepsExecuted: modelStepsExecuted,
                ToolCallsDispatched: toolCallsDispatched,
                ProposalTrace: proposalTrace.ToArray(),
                DispatchTrace: dispatchTrace.ToArray(),
                CanonicalSearchPage: lastCanonicalSearchPage,
                ClarificationReason: clarificationReason
            )
            {
                ProposedReceipt = proposedReceipt,
            };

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

        if (this.domainDiscoveryModel is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var discoveryRemainingTokens = tokenLedger.RemainingTokens;
            if (discoveryRemainingTokens <= 0)
            {
                return Finish(InventoryTurnOutcome.TokenBudgetExhausted);
            }

            if (modelStepsExecuted >= controls.MaxModelSteps)
            {
                return Finish(InventoryTurnOutcome.IterationLimitExceeded);
            }

            var offeredDomains = BuildOfferedDomains(availableTools);
            var discoveryOutcome = await ExecuteModelStepAsync(
                ownerUserId: this.actorContext.UserId,
                correlationId: correlationId,
                remainingTokens: discoveryRemainingTokens,
                tokenLedger: tokenLedger,
                onModelStepStarted: () => modelStepsExecuted++,
                invokeModel: (grantedBudget, ct) =>
                    this.domainDiscoveryModel.SelectDomainAsync(
                        new InventoryDomainDiscoveryRequest(
                            CorrelationId: correlationId,
                            UserText: userText,
                            AvailableDomains: offeredDomains,
                            RemainingTokenBudget: grantedBudget,
                            Context: modelContext
                        ),
                        ct
                    ),
                getUsage: static result => result.Usage,
                onInvalidUsage: null,
                cancellationToken: cancellationToken
            );

            if (!discoveryOutcome.CanProceed)
            {
                return Finish(discoveryOutcome.FailureOutcome);
            }

            var discoveryResult = discoveryOutcome.Result!;
            var discoveryOverspent = discoveryOutcome.Overspent;

            var hasSelectedDomain = discoveryResult.SelectedDomain is not null;
            var hasDiscoveryFinalText = !string.IsNullOrWhiteSpace(discoveryResult.FinalText);
            if (hasSelectedDomain == hasDiscoveryFinalText)
            {
                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            if (discoveryOverspent)
            {
                return Finish(InventoryTurnOutcome.TokenBudgetExhausted);
            }

            if (hasDiscoveryFinalText)
            {
                return Finish(InventoryTurnOutcome.TextReply, replyText: discoveryResult.FinalText);
            }

            var selectedDomain = discoveryResult.SelectedDomain!;
            if (!IsOfferedDomain(offeredDomains, selectedDomain))
            {
                return Finish(InventoryTurnOutcome.ModelFailed);
            }

            if (
                string.Equals(
                    selectedDomain,
                    InventoryToolDefinitions.CanonicalGroupName,
                    StringComparison.Ordinal
                )
            )
            {
                activePolicy = activePolicy with
                {
                    InventoryGroupEnabled = false,
                    MutationsPermitted = false,
                    CanonicalGroupEnabled = true,
                    RestrictToDetailedRead = false,
                };
            }
            else
            {
                activePolicy = activePolicy with
                {
                    CanonicalGroupEnabled =
                        activePolicy.CanonicalGroupEnabled
                        && HasToolInGroup(
                            availableTools,
                            InventoryToolDefinitions.CanonicalGroupName
                        ),
                };
            }

            availableTools = NarrowDynamicTools(
                availableTools,
                activePolicy,
                modelContext,
                allowedToolNames,
                out var narrowedAllowedNames
            );
            allowedToolNames = narrowedAllowedNames;
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var remainingTokens = tokenLedger.RemainingTokens;
            if (remainingTokens <= 0)
            {
                return Finish(InventoryTurnOutcome.TokenBudgetExhausted);
            }

            if (modelStepsExecuted >= controls.MaxModelSteps)
            {
                return Finish(InventoryTurnOutcome.IterationLimitExceeded);
            }

            var stepOutcome = await ExecuteModelStepAsync(
                ownerUserId: this.actorContext.UserId,
                correlationId: correlationId,
                remainingTokens: remainingTokens,
                tokenLedger: tokenLedger,
                onModelStepStarted: () => modelStepsExecuted++,
                invokeModel: (grantedBudget, ct) =>
                    this.model.StepAsync(
                        new InventoryTurnModelRequest(
                            CorrelationId: correlationId,
                            UserText: userText,
                            AvailableTools: availableTools,
                            RemainingTokenBudget: grantedBudget,
                            ToolObservations: observations.ToArray(),
                            Context: modelContext
                        ),
                        ct
                    ),
                getUsage: static result => result.Usage,
                onInvalidUsage: result =>
                {
                    if (result.Proposal is not null)
                    {
                        RecordProposal(
                            MapTraceTool(result.Proposal.ToolName),
                            InventoryToolProposalOutcome.RejectedInvalidUsage
                        );
                    }
                },
                cancellationToken: cancellationToken
            );

            if (!stepOutcome.CanProceed)
            {
                return Finish(stepOutcome.FailureOutcome);
            }

            var stepResult = stepOutcome.Result!;
            var overspent = stepOutcome.Overspent;
            var proposal = stepResult.Proposal;
            var traceTool = proposal is not null
                ? MapTraceTool(proposal.ToolName)
                : InventoryTurnTraceTool.Unknown;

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
                allowedToolNames is not null
                && (proposal.ToolName is null || !allowedToolNames.Contains(proposal.ToolName))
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
                    if (isDynamicMode)
                    {
                        var refreshedCandidates = activePolicy.InventoryGroupEnabled
                            ? this.toolBinder.DiscoverTools(activePolicy)
                            : Array.Empty<ToolDefinition>();
                        availableTools = NarrowDynamicTools(
                            refreshedCandidates,
                            activePolicy,
                            modelContext,
                            allowedToolNames,
                            out var postResolutionAllowedNames
                        );
                        allowedToolNames = postResolutionAllowedNames;
                    }
                    else
                    {
                        availableTools = this.toolBinder.DiscoverTools(activePolicy);
                    }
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
                    if (proposeOnly)
                    {
                        return Finish(
                            InventoryTurnOutcome.ReceiptProposed,
                            proposedReceipt: recordReceipt.Arguments
                        );
                    }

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

    private async Task<MeteredModelCallOutcome<TResult>> ExecuteModelStepAsync<TResult>(
        Guid ownerUserId,
        Guid correlationId,
        long remainingTokens,
        TurnTokenLedger tokenLedger,
        Action onModelStepStarted,
        Func<int, CancellationToken, Task<TResult>> invokeModel,
        Func<TResult, InventoryTokenUsage?> getUsage,
        Action<TResult>? onInvalidUsage,
        CancellationToken cancellationToken
    )
        where TResult : class
    {
        cancellationToken.ThrowIfCancellationRequested();

        var requestedTokens = (int)remainingTokens;
        InventoryTokenAdmission? admission = null;
        var grantedBudget = requestedTokens;

        if (this.tokenMeter is not null)
        {
            try
            {
                admission = await this.tokenMeter.ReserveAsync(
                    ownerUserId,
                    correlationId,
                    requestedTokens,
                    cancellationToken
                );
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (admission is null)
            {
                return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
            }

            if (admission.Status == InventoryTokenAdmissionStatus.DeniedExhausted)
            {
                var isValidExhaustion =
                    !admission.IsGranted
                    && admission.AttemptId == Guid.Empty
                    && admission.GrantedTokens == 0
                    && !admission.UsageDay.HasValue;
                return MeteredModelCallOutcome<TResult>.Failed(
                    isValidExhaustion
                        ? InventoryTurnOutcome.TokenBudgetExhausted
                        : InventoryTurnOutcome.ModelFailed
                );
            }

            if (
                admission.Status != InventoryTokenAdmissionStatus.Granted
                || !admission.IsGranted
                || admission.AttemptId == Guid.Empty
                || !admission.UsageDay.HasValue
                || admission.UsageDay.Value == default
                || admission.GrantedTokens <= 0
                || admission.GrantedTokens > requestedTokens
            )
            {
                return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
            }

            grantedBudget = admission.GrantedTokens;
        }

        onModelStepStarted();
        TResult? modelResult;
        try
        {
            modelResult = await invokeModel(grantedBudget, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (modelResult is null)
        {
            return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
        }

        if (
            !tokenLedger.TryRecord(
                getUsage(modelResult),
                grantedBudget,
                out var stepTokens,
                out var overspent
            )
        )
        {
            onInvalidUsage?.Invoke(modelResult);
            return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
        }

        if (this.tokenMeter is not null)
        {
            InventoryTokenSettlementStatus settlementStatus;
            try
            {
                settlementStatus = await this.tokenMeter.SettleAsync(
                    ownerUserId,
                    admission!,
                    stepTokens,
                    cancellationToken
                );
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (settlementStatus != InventoryTokenSettlementStatus.Settled)
            {
                return MeteredModelCallOutcome<TResult>.Failed(InventoryTurnOutcome.ModelFailed);
            }
        }

        return MeteredModelCallOutcome<TResult>.Succeeded(modelResult, overspent);
    }

    private sealed class TurnTokenLedger
    {
        private readonly long totalBudget;
        private long actualTokens;
        private long estimatedTokens;

        public TurnTokenLedger(long totalBudget)
        {
            this.totalBudget = totalBudget;
        }

        public long RemainingTokens =>
            this.totalBudget - SaturatingAdd(this.actualTokens, this.estimatedTokens);

        public InventoryTurnTokenTotals ToTotals() => new(this.actualTokens, this.estimatedTokens);

        public bool TryRecord(
            InventoryTokenUsage? usage,
            long grantedBudget,
            out long stepTokens,
            out bool overspent
        )
        {
            if (!IsValidUsage(usage))
            {
                stepTokens = 0;
                overspent = false;
                return false;
            }

            stepTokens = (long)usage!.InputTokens + usage.OutputTokens;
            overspent = stepTokens > grantedBudget;
            if (usage.Kind == InventoryTokenUsageKind.Actual)
            {
                this.actualTokens = SaturatingAdd(this.actualTokens, stepTokens);
            }
            else
            {
                this.estimatedTokens = SaturatingAdd(this.estimatedTokens, stepTokens);
            }

            return true;
        }
    }

    private readonly record struct MeteredModelCallOutcome<TResult>(
        bool CanProceed,
        InventoryTurnOutcome FailureOutcome,
        TResult? Result,
        bool Overspent
    )
        where TResult : class
    {
        public static MeteredModelCallOutcome<TResult> Succeeded(TResult result, bool overspent) =>
            new(true, default, result, overspent);

        public static MeteredModelCallOutcome<TResult> Failed(InventoryTurnOutcome outcome) =>
            new(false, outcome, null, false);
    }

    private static IReadOnlyList<InventoryDomainDescriptor> BuildOfferedDomains(
        IReadOnlyList<ToolDefinition> availableTools
    )
    {
        var offerInventory = false;
        var offerCanonical = false;

        foreach (var tool in availableTools)
        {
            if (
                string.Equals(
                    tool.Group,
                    InventoryToolDefinitions.InventoryGroupName,
                    StringComparison.Ordinal
                )
            )
            {
                offerInventory = true;
            }
            else if (
                string.Equals(
                    tool.Group,
                    InventoryToolDefinitions.CanonicalGroupName,
                    StringComparison.Ordinal
                )
            )
            {
                offerCanonical = true;
            }
        }

        if (!offerInventory && !offerCanonical)
        {
            return emptyDomainDescriptors;
        }

        if (offerInventory && offerCanonical)
        {
            return Array.AsReadOnly([inventoryDomainDescriptor, canonicalDomainDescriptor]);
        }

        return Array.AsReadOnly([
            offerInventory ? inventoryDomainDescriptor : canonicalDomainDescriptor,
        ]);
    }

    private static bool IsOfferedDomain(
        IReadOnlyList<InventoryDomainDescriptor> offeredDomains,
        string selectedDomain
    )
    {
        foreach (var domain in offeredDomains)
        {
            if (string.Equals(domain.Name, selectedDomain, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasToolInGroup(IReadOnlyList<ToolDefinition> tools, string groupName)
    {
        foreach (var tool in tools)
        {
            if (string.Equals(tool.Group, groupName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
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
            if (IsToolPermittedForContext(tool.Name, modelContext))
            {
                filtered.Add(tool);
                names.Add(tool.Name);
            }
        }

        allowedToolNames = names;
        return Array.AsReadOnly(filtered.ToArray());
    }

    private static IReadOnlyList<ToolDefinition> NarrowDynamicTools(
        IReadOnlyList<ToolDefinition> candidateTools,
        InventoryToolPolicy activePolicy,
        InventoryTurnModelContext? modelContext,
        HashSet<string>? previousAllowedNames,
        out HashSet<string> allowedToolNames
    )
    {
        var filtered = new List<ToolDefinition>(candidateTools.Count);
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tool in candidateTools)
        {
            if (!IsKnownToolAllowedByPolicy(tool, activePolicy))
            {
                continue;
            }

            if (previousAllowedNames is not null && !previousAllowedNames.Contains(tool.Name))
            {
                continue;
            }

            if (modelContext is not null && !IsToolPermittedForContext(tool.Name, modelContext))
            {
                continue;
            }

            if (names.Add(tool.Name))
            {
                filtered.Add(tool);
            }
        }

        allowedToolNames = names;
        return filtered.Count == 0
            ? Array.Empty<ToolDefinition>()
            : Array.AsReadOnly(filtered.ToArray());
    }

    private static bool IsKnownToolAllowedByPolicy(ToolDefinition? tool, InventoryToolPolicy policy)
    {
        if (tool is null)
        {
            return false;
        }

        if (
            string.Equals(
                tool.Name,
                InventoryToolNames.CanonicalSearchIngredients,
                StringComparison.Ordinal
            )
        )
        {
            return string.Equals(
                    tool.Group,
                    InventoryToolDefinitions.CanonicalGroupName,
                    StringComparison.Ordinal
                )
                && policy.CanonicalGroupEnabled
                && !policy.RestrictToDetailedRead;
        }

        if (
            !string.Equals(
                tool.Group,
                InventoryToolDefinitions.InventoryGroupName,
                StringComparison.Ordinal
            ) || !policy.InventoryGroupEnabled
        )
        {
            return false;
        }

        if (string.Equals(tool.Name, InventoryToolNames.GetDetailed, StringComparison.Ordinal))
        {
            return true;
        }

        if (policy.RestrictToDetailedRead)
        {
            return false;
        }

        if (
            string.Equals(
                tool.Name,
                InventoryToolNames.ListPackageHistory,
                StringComparison.Ordinal
            )
        )
        {
            return true;
        }

        return policy.MutationsPermitted
            && string.Equals(tool.Name, InventoryToolNames.RecordReceipt, StringComparison.Ordinal);
    }

    private static bool IsToolPermittedForContext(
        string? toolName,
        InventoryTurnModelContext modelContext
    ) =>
        modelContext switch
        {
            KnownIngredientModelContext => toolName
                is InventoryToolNames.GetDetailed
                    or InventoryToolNames.RecordReceipt,
            SelectedPackageModelContext => toolName == InventoryToolNames.ListPackageHistory,
            PendingReceiptClarificationModelContext => toolName == InventoryToolNames.RecordReceipt,
            _ => false,
        };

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
