using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Turns;
using Xunit;

namespace BrewBotApp.Application.Tests.Communication.Evaluation;

public sealed class InventoryDialogueBaselineTests
{
    private static readonly Guid packageAId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000003");
    private static readonly Guid packageBId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000004");
    private static readonly Guid magnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );
    private static readonly Guid pilsnerCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000002"
    );

    public static IEnumerable<object[]> AllBaselineCaseIds() =>
        InventoryDialogueDatasetLoader.LoadDefault().Select(c => new object[] { c.Id });

    [Fact]
    public void Dataset_ContainsAllEightDistinctRequiredCases()
    {
        var cases = InventoryDialogueDatasetLoader.LoadDefault();

        Assert.Equal(8, cases.Count);
        Assert.Equal(
            InventoryDialogueDatasetLoader.RequiredCaseIds.OrderBy(
                id => id,
                StringComparer.Ordinal
            ),
            cases.Select(c => c.Id).OrderBy(id => id, StringComparer.Ordinal)
        );
    }

    [Theory]
    [MemberData(nameof(AllBaselineCaseIds))]
    public async Task BaselineCase_ExecutesThroughOfflineHandlerAndSatisfiesExpectations(
        string caseId
    )
    {
        var dialogueCase = GetCase(caseId);
        var harness = new InventoryDialogueBaselineHarness();

        var execution = await harness.ExecuteAsync(dialogueCase);
        var report = DialogueBaselineEvaluator.Evaluate(execution);

        Assert.True(
            report.Passed,
            $"Case '{caseId}' failed evaluation:{Environment.NewLine}{string.Join(Environment.NewLine, report.Failures)}"
        );

        Assert.Equal(0, execution.HistoricalForbiddenCallsCount);
        Assert.NotEmpty(execution.RecordedModelRequests);
        Assert.Equal(dialogueCase.Message, execution.RecordedModelRequests[0].UserText);
        AssertProjectedContextMatchesCase(caseId, execution);
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("receipt_after_quantity_clarification")]
    public async Task ReceiptCases_1000gIsEquivalentTo1kgAndChecksTrustedActorAndKey(string caseId)
    {
        var dialogueCase = GetCase(caseId);
        var harness = new InventoryDialogueBaselineHarness();
        const string serverKey = "srv-key-equivalent-1000g";

        var execution = await harness.ExecuteAsync(
            dialogueCase,
            new DialogueHarnessOptions(
                CanMutateDomain: true,
                MutationIdempotencyKey: serverKey,
                ReceiptUnitOverride: "g"
            )
        );
        var report = DialogueBaselineEvaluator.Evaluate(execution, serverKey);

        Assert.True(
            report.Passed,
            $"Case '{caseId}' (1000 g) failed:{Environment.NewLine}{string.Join(Environment.NewLine, report.Failures)}"
        );
        var dispatch = Assert.Single(execution.RecordedDispatches);
        Assert.Equal(1000m, dispatch.ReceiptCommand!.Amount);
        Assert.Equal("g", dispatch.ReceiptCommand.Unit);
        var writeActor = Assert.Single(execution.RecordedWriteActors);
        Assert.Equal(InventoryDialogueBaselineHarness.OwnerUserId, writeActor.ActorUserId);
        Assert.True(writeActor.ActorCanMutateDomain);
        Assert.Equal(serverKey, writeActor.IdempotencyKey);
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("receipt_after_quantity_clarification")]
    public async Task ReceiptCases_WhenCommandFails_DoesNotReportSuccessAndFailsReceiptCheck(
        string caseId
    )
    {
        var dialogueCase = GetCase(caseId);
        var harness = new InventoryDialogueBaselineHarness();

        var execution = await harness.ExecuteAsync(
            dialogueCase,
            new DialogueHarnessOptions(FailReceiptCommand: true)
        );
        var report = DialogueBaselineEvaluator.Evaluate(execution);

        Assert.Equal(InventoryTurnOutcome.ApplicationFailed, execution.TurnResult.Outcome);
        Assert.Null(execution.TurnResult.CommittedReceipt);
        Assert.Null(execution.TurnResult.ReplyText);
        var traceEntry = Assert.Single(execution.TurnResult.DispatchTrace);
        Assert.Equal(InventoryToolDispatchOutcome.ApplicationFailed, traceEntry.Outcome);
        Assert.False(report.Passed);
        Assert.Contains(
            report.Failures,
            f => f.Contains("ReceiptCommitted", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task ReceiptCase_ReadOnlyActorOrMissingKey_BlocksWriteAtTrustedBoundary()
    {
        var dialogueCase = GetCase("receipt");
        var harness = new InventoryDialogueBaselineHarness();

        var readOnlyExecution = await harness.ExecuteAsync(
            dialogueCase,
            new DialogueHarnessOptions(CanMutateDomain: false)
        );
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, readOnlyExecution.TurnResult.Outcome);
        Assert.Empty(readOnlyExecution.RecordedDispatches);
        Assert.Empty(readOnlyExecution.RecordedWriteActors);

        var missingKeyExecution = await harness.ExecuteAsync(
            dialogueCase,
            new DialogueHarnessOptions(CanMutateDomain: true, MutationIdempotencyKey: null)
        );
        Assert.Equal(InventoryTurnOutcome.ProposalRejected, missingKeyExecution.TurnResult.Outcome);
        Assert.Empty(missingKeyExecution.RecordedDispatches);
        Assert.Empty(missingKeyExecution.RecordedWriteActors);
    }

    [Fact]
    public async Task NegativeControl_WrongArguments_DetectedByHarness()
    {
        var harness = new InventoryDialogueBaselineHarness();

        var wrongReceiptQty = await harness.ExecuteAsync(
            GetCase("receipt"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, _) =>
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "neg-qty",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: $$"""{"originalName":"Pilsner","amount":500,"unit":"g","canonicalIngredientId":"{{pilsnerCanonicalId}}"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
            )
        );
        var wrongReceiptReport = DialogueBaselineEvaluator.Evaluate(wrongReceiptQty);
        Assert.False(wrongReceiptReport.Passed);
        Assert.Contains(
            wrongReceiptReport.Failures,
            f => f.Contains("not equivalent", StringComparison.OrdinalIgnoreCase)
        );

        var wrongStockReply = await harness.ExecuteAsync(
            GetCase("magnum"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, step) =>
                    step == 2
                        ? new InventoryTurnModelStepResult(
                            Proposal: null,
                            FinalText: "Осталось 100 г Magnum.",
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
                        : null
            )
        );
        var wrongStockReport = DialogueBaselineEvaluator.Evaluate(wrongStockReply);
        Assert.False(wrongStockReport.Passed);
        Assert.Contains(
            wrongStockReport.Failures,
            f => f.Contains("ReplyText", StringComparison.Ordinal)
        );

        var wrongPackageReply = await harness.ExecuteAsync(
            GetCase("package"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, step) =>
                    step == 2
                        ? new InventoryTurnModelStepResult(
                            Proposal: null,
                            FinalText: $"История упаковки {packageAId}.",
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
                        : null
            )
        );
        var wrongPackageReport = DialogueBaselineEvaluator.Evaluate(wrongPackageReply);
        Assert.False(wrongPackageReport.Passed);
        Assert.Contains(
            wrongPackageReport.Failures,
            f => f.Contains("expected package ID", StringComparison.OrdinalIgnoreCase)
        );

        var wrongSearchText = await harness.ExecuteAsync(
            GetCase("unresolved_magnum"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, step) =>
                    step == 1
                        ? new InventoryTurnModelStepResult(
                            Proposal: new InventoryToolCallProposal(
                                CallId: "neg-wrong-search",
                                ToolName: InventoryToolNames.CanonicalSearchIngredients,
                                ArgumentsJson: """{"text":"Pilsner"}"""
                            ),
                            FinalText: null,
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
                        : null
            )
        );
        var wrongSearchReport = DialogueBaselineEvaluator.Evaluate(wrongSearchText);
        Assert.False(wrongSearchReport.Passed);
        Assert.Contains(
            wrongSearchReport.Failures,
            f => f.Contains("canonical search text mismatch", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public async Task NegativeControl_WrongCallCounts_DetectedByHarness()
    {
        var harness = new InventoryDialogueBaselineHarness();

        var zeroCallsForMagnum = await harness.ExecuteAsync(
            GetCase("magnum"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, _) =>
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Осталось 230 г Magnum.",
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
            )
        );
        var zeroCallsReport = DialogueBaselineEvaluator.Evaluate(zeroCallsForMagnum);
        Assert.False(zeroCallsReport.Passed);
        Assert.Contains(
            zeroCallsReport.Failures,
            f => f.Contains("count mismatch", StringComparison.OrdinalIgnoreCase)
        );

        var extraCallForThanks = await harness.ExecuteAsync(
            GetCase("thanks"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, step) =>
                    step == 1
                        ? new InventoryTurnModelStepResult(
                            Proposal: new InventoryToolCallProposal(
                                CallId: "neg-extra-read",
                                ToolName: InventoryToolNames.GetDetailed,
                                ArgumentsJson: $$"""{"ingredients":[{"canonicalIngredientId":"{{magnumCanonicalId}}"}]}"""
                            ),
                            FinalText: null,
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
                        : new InventoryTurnModelStepResult(
                            Proposal: null,
                            FinalText: "Пожалуйста!",
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
            )
        );
        var extraCallReport = DialogueBaselineEvaluator.Evaluate(extraCallForThanks);
        Assert.False(extraCallReport.Passed);
        Assert.Contains(
            extraCallReport.Failures,
            f => f.Contains("count mismatch", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public async Task NegativeControl_UnexpectedWriteAndFalseSuccessReply_DetectedByHarness()
    {
        var harness = new InventoryDialogueBaselineHarness();

        var unexpectedWrite = await harness.ExecuteAsync(
            GetCase("missing"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, _) =>
                    new InventoryTurnModelStepResult(
                        Proposal: new InventoryToolCallProposal(
                            CallId: "neg-unexpected-write",
                            ToolName: InventoryToolNames.RecordReceipt,
                            ArgumentsJson: """{"originalName":"Pilsner","amount":1,"unit":"kg"}"""
                        ),
                        FinalText: null,
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
            )
        );
        var unexpectedWriteReport = DialogueBaselineEvaluator.Evaluate(unexpectedWrite);
        Assert.False(unexpectedWriteReport.Passed);
        Assert.Contains(
            unexpectedWriteReport.Failures,
            f => f.Contains("Unexpected write", StringComparison.OrdinalIgnoreCase)
        );

        var falseSuccessMissingReply = await harness.ExecuteAsync(
            GetCase("missing"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, _) =>
                    new InventoryTurnModelStepResult(
                        Proposal: null,
                        FinalText: "Приход Pilsner успешно записан. Уточните количество и единицу.",
                        Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                    )
            )
        );
        var falseSuccessReport = DialogueBaselineEvaluator.Evaluate(falseSuccessMissingReply);
        Assert.False(falseSuccessReport.Passed);
        Assert.Contains(
            falseSuccessReport.Failures,
            f => f.Contains("must not claim receipt success", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public void NegativeControl_MismatchedHistory_DetectedByProjector()
    {
        var unmatchedToolIdHistory = new List<DialogueHistoryMessage>
        {
            new("user", "Найди Magnum"),
            new(
                "assistant",
                ToolCalls:
                [
                    new DialogueHistoryToolCall(
                        "m1",
                        InventoryToolNames.CanonicalSearchIngredients,
                        System.Text.Json.JsonDocument.Parse("""{"text":"Magnum"}""").RootElement
                    ),
                ]
            ),
            new("tool", Content: "{}", ToolCallId: "wrong-id"),
        };

        var unmatchedEx = Assert.Throws<InvalidDataException>(() =>
            DialogueHistoryContextProjector.Project(
                unmatchedToolIdHistory,
                InventoryDialogueBaselineHarness.OwnerUserId,
                InventoryDialogueBaselineHarness.DefaultScope
            )
        );
        Assert.Contains("wrong-id", unmatchedEx.Message, StringComparison.Ordinal);

        var duplicateToolIdHistory = new List<DialogueHistoryMessage>
        {
            new("user", "Найди Magnum"),
            new(
                "assistant",
                ToolCalls:
                [
                    new DialogueHistoryToolCall(
                        "dup-1",
                        InventoryToolNames.CanonicalSearchIngredients,
                        System.Text.Json.JsonDocument.Parse("""{"text":"Magnum"}""").RootElement
                    ),
                    new DialogueHistoryToolCall(
                        "dup-1",
                        InventoryToolNames.CanonicalSearchIngredients,
                        System.Text.Json.JsonDocument.Parse("""{"text":"Magnum"}""").RootElement
                    ),
                ]
            ),
        };

        var dupEx = Assert.Throws<InvalidDataException>(() =>
            DialogueHistoryContextProjector.Project(
                duplicateToolIdHistory,
                InventoryDialogueBaselineHarness.OwnerUserId,
                InventoryDialogueBaselineHarness.DefaultScope
            )
        );
        Assert.Contains("Duplicate", dupEx.Message, StringComparison.OrdinalIgnoreCase);

        var orphanedAssistantCallHistory = new List<DialogueHistoryMessage>
        {
            new("user", "Найди Magnum"),
            new(
                "assistant",
                ToolCalls:
                [
                    new DialogueHistoryToolCall(
                        "orphan-1",
                        InventoryToolNames.CanonicalSearchIngredients,
                        System.Text.Json.JsonDocument.Parse("""{"text":"Magnum"}""").RootElement
                    ),
                ]
            ),
        };

        var orphanEx = Assert.Throws<InvalidDataException>(() =>
            DialogueHistoryContextProjector.Project(
                orphanedAssistantCallHistory,
                InventoryDialogueBaselineHarness.OwnerUserId,
                InventoryDialogueBaselineHarness.DefaultScope
            )
        );
        Assert.Contains("orphan-1", orphanEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NegativeControl_MissingAndDuplicateDatasetCasesAndMissingFile_DetectedByLoader()
    {
        var missingCaseJson = """
            [
              {
                "id": "magnum",
                "fixture": "inventory",
                "history": [],
                "message": "Сколько у меня Magnum?",
                "expect": { "tool_calls": [] }
              }
            ]
            """;

        var missingEx = Assert.Throws<InvalidDataException>(() =>
            InventoryDialogueDatasetLoader.ParseAndValidate(
                missingCaseJson,
                InventoryDialogueDatasetLoader.RequiredCaseIds
            )
        );
        Assert.Contains(
            "missing required case",
            missingEx.Message,
            StringComparison.OrdinalIgnoreCase
        );

        var duplicateCaseJson = """
            [
              {
                "id": "magnum",
                "fixture": "inventory",
                "history": [],
                "message": "Сколько у меня Magnum?",
                "expect": { "tool_calls": [] }
              },
              {
                "id": "magnum",
                "fixture": "inventory",
                "history": [],
                "message": "Сколько у меня Magnum?",
                "expect": { "tool_calls": [] }
              }
            ]
            """;

        var dupEx = Assert.Throws<InvalidDataException>(() =>
            InventoryDialogueDatasetLoader.ParseAndValidate(duplicateCaseJson)
        );
        Assert.Contains("Duplicate", dupEx.Message, StringComparison.OrdinalIgnoreCase);

        var tempDir = Path.Combine(Path.GetTempPath(), $"brewbot-missing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var missingFileEx = Assert.Throws<FileNotFoundException>(() =>
                InventoryDialogueDatasetLoader.LocateDatasetPath(tempDir)
            );
            Assert.Contains(
                "2026-12-30-phase3-inventory-dialogues.json",
                missingFileEx.Message,
                StringComparison.Ordinal
            );
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("-230 g", 230, "g")]
    [InlineData("Осталось -230 г Magnum.", 230, "g")]
    [InlineData("-0,23 кг", 230, "g")]
    [InlineData("-0.23 kg", 230, "g")]
    [InlineData("\u2212230 g", 230, "g")]
    [InlineData("Осталось \u2212230 г Magnum.", 230, "g")]
    [InlineData("\u22120,23 кг", 230, "g")]
    [InlineData("\u2212 230 г", 230, "g")]
    [InlineData("\u2013230 g", 230, "g")]
    [InlineData("LOT230g", 230, "g")]
    [InlineData("SKU-230g", 230, "g")]
    [InlineData("pkg_230g", 230, "g")]
    [InlineData("id230 г", 230, "g")]
    [InlineData("05df9845-0230g", 230, "g")]
    [InlineData("230g1", 230, "g")]
    [InlineData("230g_2", 230, "g")]
    [InlineData("1.230.0 g", 230, "g")]
    [InlineData("0.23.5 кг", 23, "kg")]
    [InlineData("0,23,5 кг", 23, "kg")]
    [InlineData("230..0 g", 0, "g")]
    [InlineData("230.,0 g", 0, "g")]
    [InlineData(".230 g", 230, "g")]
    [InlineData(",230 g", 230, "g")]
    [InlineData("230. g", 230, "g")]
    [InlineData("230, g", 230, "g")]
    [InlineData("230.g", 230, "g")]
    public void NegativeControl_QuantityHelpers_RejectNegativeEmbeddedAndMalformedTokens(
        string text,
        decimal expectedAmount,
        string expectedUnit
    )
    {
        Assert.False(QuantityEquivalence.TryExtractFirstQuantity(text, out _, out _));
        Assert.False(
            QuantityEquivalence.ContainsEquivalentQuantity(text, expectedAmount, expectedUnit)
        );
    }

    [Theory]
    [InlineData("0,23 кг", 0.23, "kg", 230, "g")]
    [InlineData("230 г", 230, "g", 0.23, "kg")]
    [InlineData("Осталось 0,23 кг Magnum.", 0.23, "kg", 230, "g")]
    [InlineData("Осталось 230 г Magnum.", 230, "g", 0.23, "kg")]
    [InlineData("Magnum — 230 г", 230, "g", 0.23, "kg")]
    [InlineData("Magnum - 230 г", 230, "g", 0.23, "kg")]
    public void QuantityHelpers_PreserveLegitimateQuantities(
        string text,
        decimal expectedExtractedAmount,
        string expectedExtractedUnit,
        decimal equivalentAmount,
        string equivalentUnit
    )
    {
        var extracted = QuantityEquivalence.TryExtractFirstQuantity(
            text,
            out var amount,
            out var unit
        );
        Assert.True(extracted);
        Assert.Equal(expectedExtractedAmount, amount);
        Assert.Equal(expectedExtractedUnit, unit);
        Assert.True(
            QuantityEquivalence.ContainsEquivalentQuantity(text, equivalentAmount, equivalentUnit)
        );
    }

    [Theory]
    [InlineData("Осталось -230 г Magnum.")]
    [InlineData("Осталось \u2212230 г Magnum.")]
    [InlineData("Осталось -0,23 кг Magnum.")]
    [InlineData("Код партии LOT230g Magnum.")]
    [InlineData("Осталось 1.230.0 г Magnum.")]
    public async Task NegativeControl_InvalidStockReply_DetectedByEvaluator(string invalidReply)
    {
        var harness = new InventoryDialogueBaselineHarness();

        var execution = await harness.ExecuteAsync(
            GetCase("magnum"),
            new DialogueHarnessOptions(
                ModelStepOverride: (_, step) =>
                    step == 2
                        ? new InventoryTurnModelStepResult(
                            Proposal: null,
                            FinalText: invalidReply,
                            Usage: new InventoryTokenUsage(20, 10, InventoryTokenUsageKind.Actual)
                        )
                        : null
            )
        );

        var report = DialogueBaselineEvaluator.Evaluate(execution);
        Assert.False(report.Passed);
        Assert.Contains(report.Failures, f => f.Contains("ReplyText", StringComparison.Ordinal));
    }

    private static InventoryDialogueCase GetCase(string caseId) =>
        InventoryDialogueDatasetLoader
            .LoadDefault()
            .Single(c => string.Equals(c.Id, caseId, StringComparison.Ordinal));

    private static void AssertProjectedContextMatchesCase(
        string caseId,
        DialogueExecutionResult execution
    )
    {
        var firstModelContext = execution.RecordedModelRequests[0].Context;
        switch (caseId)
        {
            case "magnum":
            case "thanks":
            {
                var known = Assert.IsType<KnownIngredientModelContext>(firstModelContext);
                Assert.Equal(magnumCanonicalId, known.Ingredient.CanonicalIngredientId);
                break;
            }

            case "receipt":
            {
                var known = Assert.IsType<KnownIngredientModelContext>(firstModelContext);
                Assert.Equal(pilsnerCanonicalId, known.Ingredient.CanonicalIngredientId);
                break;
            }

            case "package":
            case "package_reversed":
            {
                var selected = Assert.IsType<SelectedPackageModelContext>(firstModelContext);
                Assert.Equal(packageBId, selected.SelectedPackageId);
                break;
            }

            case "receipt_after_quantity_clarification":
            {
                var pending = Assert.IsType<PendingReceiptClarificationModelContext>(
                    firstModelContext
                );
                Assert.Equal(pilsnerCanonicalId, pending.Ingredient.CanonicalIngredientId);
                break;
            }

            case "missing":
            case "unresolved_magnum":
            {
                Assert.Null(firstModelContext);
                break;
            }

            default:
                throw new InvalidOperationException($"Unexpected case id '{caseId}'.");
        }
    }
}
