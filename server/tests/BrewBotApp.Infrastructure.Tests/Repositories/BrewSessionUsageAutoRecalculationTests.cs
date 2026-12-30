using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed partial class BrewSessionUsageAutoRecalculationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid boilStepId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid canonicalHopId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1"
    );
    private static readonly Guid planIngId = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid package1Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid package2Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset boilStart = baseNow.AddHours(-1);
    private static readonly DateTimeOffset boilEnd = baseNow;
    private static readonly string validHash = new('a', 64);

    [Fact]
    public async Task RecordIngredientUsageAsync_tracked_and_assumed_recalculate_ActualResult_preserve_correction_preferences_and_replay()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        using var db = CreateDummyDbContext(baseNow);
        var repo = CreateRealRepo(session, dbOverride: db);

        // Seed an initial ActualResult (without hops yet) so we get an existing OG MeasurementCorrectionRow preference
        var uowSeed = new EfUnitOfWork(session, new FixedTimeProvider(baseNow));
        using var dbSeed = CreateDummyDbContext(baseNow);
        var seedWriter = new BrewActualResultWriter(
            uowSeed,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var seedRecalc = new BrewActualResultAutoRecalculator(uowSeed, dbSeed, seedWriter);
        var initialRes = await seedRecalc.ApplyAfterDomainFlushAsync(
            session.Sessions[0],
            new BrewActualResultWriteContext(ownerId, sessionId, 1L, baseNow.AddMinutes(-10))
        );
        Assert.True(initialRes.IsSuccess);
        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        var ogInput1 = session.CalculationMeasurementInputs.Single(i =>
            i.CalculationId == calc1Id && i.Role == "OG"
        );
        var preferredOgCorrection = session.MeasurementCorrections.Single(c =>
            c.Id == ogInput1.CorrectionId!.Value
        );

        // Add a newer equivalent correction row for OG; if CurrentCalculationId were cleared to null before StageAsync,
        // BrewActualResultWriter would pick newerOgCorrectionId instead of preferredOgCorrection.Id.
        var newerOgCorrectionId = Guid.NewGuid();
        session.MeasurementCorrections.Add(
            new MeasurementCorrectionRow
            {
                Id = newerOgCorrectionId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = preferredOgCorrection.MeasurementRevisionId,
                OriginalExtractRevisionId = preferredOgCorrection.OriginalExtractRevisionId,
                FormulaKey = preferredOgCorrection.FormulaKey,
                FormulaVersion = preferredOgCorrection.FormulaVersion,
                State = preferredOgCorrection.State,
                CorrectedValue = preferredOgCorrection.CorrectedValue,
                CorrectedUnit = preferredOgCorrection.CorrectedUnit,
                OriginalExtractBrix = preferredOgCorrection.OriginalExtractBrix,
                UnavailableReason = preferredOgCorrection.UnavailableReason,
                CreatedAt = preferredOgCorrection.CreatedAt.AddSeconds(30),
            }
        );

        // 1. Tracked RecordIngredientUsageAsync -> 30g Cascade 12% AA inside boil window -> 41.52 IBU, preserves preferredOgCorrection, single version+1, 0 extra audits
        var recTrackedCmd = CreateRecordCmd(
            "usage-rec-tracked",
            expectedSessionVersion: 1L,
            stockMode: "Tracked",
            inventoryItemId: package1Id,
            amount: 30m,
            occurredAt: boilStart
        );
        var recTracked = await repo.RecordIngredientUsageAsync(ownerId, recTrackedCmd);

        Assert.True(recTracked.IsSuccess, $"Unexpected error: {recTracked.Error}");
        Assert.Equal(2L, recTracked.Value!.SessionConcurrencyVersion);
        Assert.Equal(2L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2 = session.Calculations.Single(c => c.Id == calc2Id);
        Assert.Equal("ActualResult", calc2.Scope);
        Assert.Equal(2L, calc2.SessionVersion);
        Assert.Equal(41.52m, calc2.Ibu);
        Assert.Equal(5.32m, calc2.AbvPercent);
        var ogInput2 = session.CalculationMeasurementInputs.Single(i =>
            i.CalculationId == calc2Id && i.Role == "OG"
        );
        Assert.Equal(preferredOgCorrection.Id, ogInput2.CorrectionId);
        Assert.Single(session.Audits, a => a.OperationId == recTracked.Value.OperationId);

        // 2. AssumedAvailable RecordIngredientUsageAsync -> adds another 30g hop -> higher IBU (83.04m)
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                Mode = "AssumedAvailable",
            }
        );
        var recAssumed = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "usage-rec-assumed",
                expectedSessionVersion: 2L,
                stockMode: "AssumedAvailable",
                inventoryItemId: null,
                canonicalIngredientId: canonicalHopId,
                originalName: "Cascade Assumed",
                amount: 30m,
                alphaAcid: 12m,
                form: "WholeLeaf",
                occurredAt: boilStart
            )
        );
        Assert.True(recAssumed.IsSuccess, $"Unexpected error: {recAssumed.Error}");
        Assert.Equal(3L, recAssumed.Value!.SessionConcurrencyVersion);
        Assert.Equal(3L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(3, session.Calculations.Count);
        var calc3 = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal(83.04m, calc3.Ibu);

        // 3. Replay of first Tracked RecordIngredientUsageAsync works even after subsequent recalculations
        Assert.Equal(2, session.CommitCount);
        var commitsBeforeReplay = session.CommitCount;
        var flushesBeforeReplay = session.FlushCount;
        var rollbacksBeforeReplay = session.RollbackCount;
        var opsBeforeReplay = session.Operations.Count;
        var eventsBeforeReplay = session.Events.Count;
        var auditsBeforeReplay = session.Audits.Count;
        var replay = await repo.RecordIngredientUsageAsync(ownerId, recTrackedCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(recTracked.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(3, session.Calculations.Count);
        Assert.Equal(opsBeforeReplay, session.Operations.Count);
        Assert.Equal(eventsBeforeReplay, session.Events.Count);
        Assert.Equal(auditsBeforeReplay, session.Audits.Count);
        Assert.Equal(flushesBeforeReplay, session.FlushCount);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
        Assert.Equal(rollbacksBeforeReplay + 1, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(calc3.Id, session.Sessions[0].CurrentCalculationId);
        Assert.Equal(3L, session.Sessions[0].ConcurrencyVersion);
    }

    [Fact]
    public async Task CorrectIngredientUsageAsync_StandardRevision_Void_and_PackageSwap_produce_single_ActualResult_each()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        using var db = CreateDummyDbContext(baseNow);
        var (repo, spy) = CreateRealRepoWithForwardingSpy(session, db);

        // Record initial 30g 12% AA from package1 -> calc1 (41.52 IBU)
        var rec = await repo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "corr-init",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                amount: 30m,
                occurredAt: boilStart
            )
        );
        Assert.True(rec.IsSuccess);
        var usageId = rec.Value!.Usage!.UsageId;
        var initialRevId = rec.Value.Usage.RevisionId;
        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.Single(session.Calculations);
        Assert.Equal(41.52m, session.Calculations[0].Ibu);

        // 1. Standard Revision (30g -> 60g) -> ONE new ActualResult (83.04 IBU), previous ActualResult & CalculationUsageInput preserved intact
        var stdRev = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("corr-std", usageId, expectedSessionVersion: 2L, newAmount: 60m)
        );
        Assert.True(stdRev.IsSuccess, $"Unexpected error: {stdRev.Error}");
        var stdRevId = stdRev.Value!.Usage!.RevisionId;
        Assert.Equal(3L, stdRev.Value.SessionConcurrencyVersion);
        Assert.Equal(3L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2 = session.Calculations.Single(c => c.Id == calc2Id);
        Assert.Equal(83.04m, calc2.Ibu);
        var calc1UsageInput = Assert.Single(
            session.CalculationUsageInputs,
            u => u.CalculationId == calc1Id
        );
        var calc2UsageInput = Assert.Single(
            session.CalculationUsageInputs,
            u => u.CalculationId == calc2Id
        );
        Assert.NotEqual(calc1UsageInput.UsageRevisionId, calc2UsageInput.UsageRevisionId);
        Assert.Equal(41.52m, session.Calculations.Single(c => c.Id == calc1Id).Ibu);

        // 2. Package Swap (package1 -> package2 with 15% AA, 30g) -> ONE single ActualResult (not two!) after both void & new CurrentRevisionId set
        var swap = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "corr-swap",
                usageId,
                expectedSessionVersion: 3L,
                newAmount: 30m,
                replacementPackageId: package2Id
            )
        );
        Assert.True(swap.IsSuccess, $"Unexpected error: {swap.Error}");
        var swapUsageId = swap.Value!.Usage!.UsageId;
        var swapRevId = swap.Value.Usage.RevisionId;
        Assert.NotEqual(usageId, swapUsageId);
        Assert.Equal(4L, swap.Value.SessionConcurrencyVersion);
        Assert.Equal(4L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(3, session.Calculations.Count);
        var calc3Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc3 = session.Calculations.Single(c => c.Id == calc3Id);
        Assert.Equal(51.90m, calc3.Ibu);
        var calc3UsageInput = Assert.Single(
            session.CalculationUsageInputs,
            u => u.CalculationId == calc3Id
        );
        Assert.Equal(swapRevId, calc3UsageInput.UsageRevisionId);

        // Observe tentative flushed snapshot AT StageAsync entry for the swap:
        // BOTH old voided usage pointer and replacement usage pointer must already be flushed.
        var swapEntrySnap = spy.TentativeAtEntry[2];
        var oldUsageAtSwapEntry = swapEntrySnap.Usages.Single(u => u.Id == usageId);
        var oldRevAtSwapEntry = swapEntrySnap.UsageRevisions.Single(r =>
            r.Id == oldUsageAtSwapEntry.CurrentRevisionId
        );
        Assert.True(oldRevAtSwapEntry.IsVoid);
        Assert.Equal(usageId, oldRevAtSwapEntry.UsageId);
        var newUsageAtSwapEntry = swapEntrySnap.Usages.Single(u => u.Id == swapUsageId);
        Assert.Equal(swapRevId, newUsageAtSwapEntry.CurrentRevisionId);
        var newRevAtSwapEntry = swapEntrySnap.UsageRevisions.Single(r => r.Id == swapRevId);
        Assert.False(newRevAtSwapEntry.IsVoid);
        Assert.Equal(swapUsageId, newRevAtSwapEntry.UsageId);

        // 3. Void (voidUsage = true) -> ONE new ActualResult with voided hop excluded (Ibu = null, BOIL_HOPS_MISSING, no fallback to previous revision)
        var voided = await repo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd("corr-void", swapUsageId, expectedSessionVersion: 4L, voidUsage: true)
        );
        Assert.True(voided.IsSuccess, $"Unexpected error: {voided.Error}");
        Assert.Equal(5L, voided.Value!.SessionConcurrencyVersion);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(4, session.Calculations.Count);
        var calc4Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc4 = session.Calculations.Single(c => c.Id == calc4Id);
        Assert.Null(calc4.Ibu);
        Assert.Contains("BOIL_HOPS_MISSING", calc4.MissingInputCodes);
        Assert.DoesNotContain(session.CalculationUsageInputs, u => u.CalculationId == calc4Id);

        // 4. Recheck all historical calculation inputs via durable snapshot AFTER later writes:
        // resolve UsageId via UsageRevisions because CalculationUsageInputRow has no UsageId.
        var durable = session.ReadDurableSnapshot();
        var revById = durable.UsageRevisions.ToDictionary(r => r.Id);
        var durableSession = durable.Sessions.Single(s => s.Id == sessionId);
        Assert.Equal(5L, durableSession.ConcurrencyVersion);
        Assert.Equal(calc4Id, durableSession.CurrentCalculationId);

        var d1 = Assert.Single(durable.CalculationUsageInputs, i => i.CalculationId == calc1Id);
        Assert.Equal(initialRevId, d1.UsageRevisionId);
        Assert.Equal(usageId, revById[d1.UsageRevisionId].UsageId);
        Assert.False(revById[d1.UsageRevisionId].IsVoid);

        var d2 = Assert.Single(durable.CalculationUsageInputs, i => i.CalculationId == calc2Id);
        Assert.Equal(stdRevId, d2.UsageRevisionId);
        Assert.Equal(usageId, revById[d2.UsageRevisionId].UsageId);
        Assert.False(revById[d2.UsageRevisionId].IsVoid);

        var d3 = Assert.Single(durable.CalculationUsageInputs, i => i.CalculationId == calc3Id);
        Assert.Equal(swapRevId, d3.UsageRevisionId);
        Assert.Equal(swapUsageId, revById[d3.UsageRevisionId].UsageId);
        Assert.NotEqual(usageId, revById[d3.UsageRevisionId].UsageId);
        Assert.False(revById[d3.UsageRevisionId].IsVoid);

        Assert.DoesNotContain(durable.CalculationUsageInputs, i => i.CalculationId == calc4Id);
    }

    [Fact]
    public async Task AssociateStandaloneTransactionAsync_recalculates_ActualResult_with_exact_Tinseth_IBU()
    {
        var session = CreateStandardSession("Brewing", concurrencyVersion: 1L);
        var standaloneTxId = Guid.NewGuid();
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -50m,
                Reason = "Standalone hop weigh-out",
                OccurredAt = boilStart,
                CreatedAt = boilStart,
            }
        );

        var repo = CreateRealRepo(session);
        var res = await repo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "assoc-recalc",
                validHash,
                sessionId,
                1L,
                standaloneTxId,
                30m,
                planIngId,
                "Added at boil start",
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: false
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(2L, res.Value!.SessionConcurrencyVersion);
        Assert.Equal(2L, session.Sessions[0].ConcurrencyVersion);
        var calc = Assert.Single(session.Calculations);
        Assert.Equal(session.Sessions[0].CurrentCalculationId, calc.Id);
        Assert.Equal("ActualResult", calc.Scope);
        Assert.Equal(41.52m, calc.Ibu);
        Assert.Equal(5.32m, calc.AbvPercent);
    }

    [Fact]
    public async Task Completed_session_creates_new_ActualResult_while_Cancelled_session_clears_pointer_with_zero_new_calculations_across_all_5_paths()
    {
        // 1. Completed session creates new ActualResult and keeps Status == "Completed"
        var completedSession = CreateStandardSession("Completed", concurrencyVersion: 1L);
        completedSession.Sessions[0].CompletedAt = baseNow;
        var completedRepo = CreateRealRepo(completedSession);
        var completedRec = await completedRepo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "comp-rec",
                expectedSessionVersion: 1L,
                stockMode: "Tracked",
                inventoryItemId: package1Id,
                amount: 30m,
                occurredAt: boilStart,
                confirmTerminal: true
            )
        );
        Assert.True(completedRec.IsSuccess, $"Unexpected error: {completedRec.Error}");
        Assert.Equal("Completed", completedSession.Sessions[0].Status);
        var compCalc = Assert.Single(completedSession.Calculations);
        Assert.Equal(completedSession.Sessions[0].CurrentCalculationId, compCalc.Id);
        Assert.Equal(41.52m, compCalc.Ibu);

        // 2. Cancelled session across Record, Correct (Revision / Swap / Void), Associate -> clears CurrentCalculationId = null, 0 new calcs
        var cancelledSession = CreateStandardSession("Cancelled", concurrencyVersion: 1L);
        cancelledSession.Sessions[0].CancelledAt = baseNow;
        cancelledSession.Sessions[0].CurrentCalculationId = Guid.NewGuid();
        var standaloneTxId = Guid.NewGuid();
        cancelledSession.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = standaloneTxId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = Guid.NewGuid(),
                LineNumber = 0,
                Kind = "ManualAdjustment",
                AmountDelta = -50m,
                OccurredAt = boilStart,
                CreatedAt = boilStart,
            }
        );
        var cancelRepo = CreateRealRepo(cancelledSession);

        // 2a. Record
        var cRec = await cancelRepo.RecordIngredientUsageAsync(
            ownerId,
            CreateRecordCmd(
                "canc-rec",
                1L,
                "Tracked",
                package1Id,
                amount: 30m,
                occurredAt: boilStart,
                confirmTerminal: true
            )
        );
        Assert.True(cRec.IsSuccess, $"Unexpected error: {cRec.Error}");
        Assert.Null(cancelledSession.Sessions[0].CurrentCalculationId);
        Assert.Empty(cancelledSession.Calculations);

        // 2b. Correct (Standard Revision)
        cancelledSession.Sessions[0].CurrentCalculationId = Guid.NewGuid();
        var cStd = await cancelRepo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "canc-std",
                cRec.Value!.Usage!.UsageId,
                2L,
                newAmount: 20m,
                confirmTerminal: true
            )
        );
        Assert.True(cStd.IsSuccess, $"Unexpected error: {cStd.Error}");
        Assert.Null(cancelledSession.Sessions[0].CurrentCalculationId);
        Assert.Empty(cancelledSession.Calculations);

        // 2c. Correct (Package Swap)
        cancelledSession.Sessions[0].CurrentCalculationId = Guid.NewGuid();
        var cSwap = await cancelRepo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "canc-swap",
                cRec.Value.Usage.UsageId,
                3L,
                replacementPackageId: package2Id,
                confirmTerminal: true
            )
        );
        Assert.True(cSwap.IsSuccess, $"Unexpected error: {cSwap.Error}");
        Assert.Null(cancelledSession.Sessions[0].CurrentCalculationId);
        Assert.Empty(cancelledSession.Calculations);

        // 2d. Correct (Void)
        cancelledSession.Sessions[0].CurrentCalculationId = Guid.NewGuid();
        var cVoid = await cancelRepo.CorrectIngredientUsageAsync(
            ownerId,
            CreateCorrectCmd(
                "canc-void",
                cSwap.Value!.Usage!.UsageId,
                4L,
                voidUsage: true,
                confirmTerminal: true
            )
        );
        Assert.True(cVoid.IsSuccess, $"Unexpected error: {cVoid.Error}");
        Assert.Null(cancelledSession.Sessions[0].CurrentCalculationId);
        Assert.Empty(cancelledSession.Calculations);

        // 2e. Associate
        cancelledSession.Sessions[0].CurrentCalculationId = Guid.NewGuid();
        var cAssoc = await cancelRepo.AssociateStandaloneTransactionAsync(
            ownerId,
            new PreparedAssociateBrewUsageTransaction(
                "canc-assoc",
                validHash,
                sessionId,
                5L,
                standaloneTxId,
                20m,
                planIngId,
                null,
                ConfirmAssociation: true,
                ConfirmTerminalSessionMutation: true
            )
        );
        Assert.True(cAssoc.IsSuccess, $"Unexpected error: {cAssoc.Error}");
        Assert.Null(cancelledSession.Sessions[0].CurrentCalculationId);
        Assert.Empty(cancelledSession.Calculations);
    }

    [Fact]
    public async Task StageAsync_failure_rolls_back_cleanly_across_all_5_usage_paths()
    {
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");

        static void AssertRolledBackDurably(
            UsageAutoRecalcTestSession session,
            SpyWriter spy,
            UsageDurableSnapshot baseline,
            int commitsBefore,
            int rollbacksBefore,
            Guid priorCalculationId,
            CommandResult<BrewBotApp.Application.BrewSessions.Models.Results.BrewIngredientUsageOperationResult> result,
            CommandError expectedError
        )
        {
            Assert.False(result.IsSuccess);
            Assert.Equal(expectedError, result.Error);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(spy.FlushCountAtEntry.Single(), session.FlushCount);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            var tentative = spy.TentativeAtEntry.Single();
            Assert.NotEqual(
                baseline.Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion,
                tentative.Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion
            );
            Assert.True(tentative.Operations.Length > baseline.Operations.Length);
            Assert.True(tentative.Audits.Length > baseline.Audits.Length);
            Assert.True(tentative.Events.Length > baseline.Events.Length);

            var durableAfter = session.ReadDurableSnapshot();
            AssertSnapshotsEqual(baseline, durableAfter);
            Assert.Equal(
                priorCalculationId,
                durableAfter.Sessions.Single(s => s.Id == sessionId).CurrentCalculationId
            );
            Assert.Contains(durableAfter.Calculations, c => c.Id == priorCalculationId);
            Assert.Contains(
                durableAfter.CalculationUsageInputs,
                i => i.CalculationId == priorCalculationId
            );
            Assert.NotEmpty(durableAfter.CalculationMeasurementInputs);
            Assert.Contains(
                durableAfter.CalculationMeasurementInputs,
                i => i.CalculationId == priorCalculationId
            );
            Assert.NotEmpty(durableAfter.MeasurementCorrections);
        }

        static async Task<(
            Guid UsageId,
            Guid RevisionId,
            Guid TransactionId,
            Guid CalculationId,
            UsageDurableSnapshot Baseline
        )> SeedConsistentBaselineWithPriorCalculationAsync(
            UsageAutoRecalcTestSession session,
            string key,
            Guid targetPackageId,
            decimal amount
        )
        {
            using var dbSeed = CreateDummyDbContext(baseNow);
            var seedRepo = CreateRealRepo(session, dbOverride: dbSeed);
            var seedRes = await seedRepo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd(
                    key,
                    1L,
                    "Tracked",
                    targetPackageId,
                    amount: amount,
                    occurredAt: boilStart
                )
            );
            Assert.True(seedRes.IsSuccess, $"Baseline record failed: {seedRes.Error}");
            var baseline = session.ReadDurableSnapshot();
            var calcId = Assert.NotNull(
                baseline.Sessions.Single(s => s.Id == sessionId).CurrentCalculationId
            );
            Assert.Contains(baseline.Calculations, c => c.Id == calcId);
            Assert.Contains(
                baseline.CalculationUsageInputs,
                i =>
                    i.CalculationId == calcId
                    && i.UsageRevisionId == seedRes.Value!.Usage!.RevisionId
            );
            Assert.Contains(baseline.CalculationMeasurementInputs, i => i.CalculationId == calcId);
            Assert.NotEmpty(baseline.MeasurementCorrections);
            var tx = Assert.Single(
                baseline.Transactions,
                t =>
                    t.OperationId == seedRes.Value!.OperationId
                    && t.InventoryItemId == targetPackageId
            );
            return (
                seedRes.Value!.Usage!.UsageId,
                seedRes.Value.Usage.RevisionId,
                tx.Id,
                calcId,
                baseline
            );
        }

        // 1. Record failure (with prior calculation, active reservation & package balance check)
        {
            var sRec = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sRec);
            var (_, _, _, priorCalcId, baseline) =
                await SeedConsistentBaselineWithPriorCalculationAsync(
                    sRec,
                    "seed-prior-rec",
                    package2Id,
                    amount: 10m
                );
            var baselineUsageIds = baseline.Usages.Select(u => u.Id).ToHashSet();
            var baselineRevIds = baseline.UsageRevisions.Select(r => r.Id).ToHashSet();
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var commitsBefore = sRec.CommitCount;
            var rollbacksBefore = sRec.RollbackCount;

            using var db = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: sRec);
            var res = await CreateRepoWithSpyWriter(sRec, db, spy)
                .RecordIngredientUsageAsync(
                    ownerId,
                    CreateRecordCmd(
                        "fail-rec",
                        2L,
                        "Tracked",
                        package1Id,
                        amount: 30m,
                        occurredAt: boilStart
                    )
                );
            AssertRolledBackDurably(
                sRec,
                spy,
                baseline,
                commitsBefore,
                rollbacksBefore,
                priorCalcId,
                res,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            var newUsage = Assert.Single(tentative.Usages, u => !baselineUsageIds.Contains(u.Id));
            var newRev = Assert.Single(
                tentative.UsageRevisions,
                r => !baselineRevIds.Contains(r.Id)
            );
            Assert.Equal(newRev.Id, newUsage.CurrentRevisionId);
            Assert.Equal(newUsage.Id, newRev.UsageId);
            Assert.False(newRev.IsVoid);
            Assert.Equal(newOp.Id, newRev.OperationId);
            Assert.Equal(170m, tentative.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            Assert.Equal(0m, tentative.Reservations.Single().ReservedAmount);
            Assert.Equal(30m, tentative.Reservations.Single().FulfilledAmount);
            Assert.Equal(baseline.Allocations.Length + 1, tentative.Allocations.Length);
            Assert.Equal(baseline.Transactions.Length + 1, tentative.Transactions.Length);
            Assert.Equal(baseline.ReservationEvents.Length + 1, tentative.ReservationEvents.Length);
        }

        // 2. Standard Revision failure (30 g -> 40 g from 200 g initial => 170 g baseline => 160 g tentative)
        {
            var sStd = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sStd);
            var (existingUsageId, origRevId, origTxId, priorCalcId, baseline) =
                await SeedConsistentBaselineWithPriorCalculationAsync(
                    sStd,
                    "seed-std",
                    package1Id,
                    amount: 30m
                );
            Assert.Equal(170m, baseline.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var baselineRevIds = baseline.UsageRevisions.Select(r => r.Id).ToHashSet();
            var baselineTxIds = baseline.Transactions.Select(t => t.Id).ToHashSet();
            var commitsBefore = sStd.CommitCount;
            var rollbacksBefore = sStd.RollbackCount;

            using var db = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: sStd);
            var res = await CreateRepoWithSpyWriter(sStd, db, spy)
                .CorrectIngredientUsageAsync(
                    ownerId,
                    CreateCorrectCmd("fail-std", existingUsageId, 2L, newAmount: 40m)
                );
            AssertRolledBackDurably(
                sStd,
                spy,
                baseline,
                commitsBefore,
                rollbacksBefore,
                priorCalcId,
                res,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            var updatedUsage = tentative.Usages.Single(u => u.Id == existingUsageId);
            var newRev = Assert.Single(
                tentative.UsageRevisions,
                r => !baselineRevIds.Contains(r.Id)
            );
            Assert.Equal(baseline.UsageRevisions.Length + 1, tentative.UsageRevisions.Length);
            foreach (var previous in baseline.UsageRevisions)
            {
                Assert.Equal(
                    previous,
                    Assert.Single(tentative.UsageRevisions, r => r.Id == previous.Id)
                );
            }
            Assert.Equal(newRev.Id, updatedUsage.CurrentRevisionId);
            Assert.NotEqual(origRevId, newRev.Id);
            Assert.Equal(existingUsageId, newRev.UsageId);
            Assert.False(newRev.IsVoid);
            Assert.Equal(newOp.Id, newRev.OperationId);
            Assert.Equal(160m, tentative.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            var corrTx = Assert.Single(tentative.Transactions, t => !baselineTxIds.Contains(t.Id));
            Assert.Equal(-10m, corrTx.AmountDelta);
            Assert.Equal(origTxId, corrTx.CorrectionOfId);
        }

        // 3. Void failure (30 g -> void from 170 g baseline => 200 g tentative)
        {
            var sVoid = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sVoid);
            var (voidUsageId, origRevId, origTxId, priorCalcId, baseline) =
                await SeedConsistentBaselineWithPriorCalculationAsync(
                    sVoid,
                    "seed-void",
                    package1Id,
                    amount: 30m
                );
            Assert.Equal(170m, baseline.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var baselineRevIds = baseline.UsageRevisions.Select(r => r.Id).ToHashSet();
            var baselineTxIds = baseline.Transactions.Select(t => t.Id).ToHashSet();
            var commitsBefore = sVoid.CommitCount;
            var rollbacksBefore = sVoid.RollbackCount;

            using var db = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: sVoid);
            var res = await CreateRepoWithSpyWriter(sVoid, db, spy)
                .CorrectIngredientUsageAsync(
                    ownerId,
                    CreateCorrectCmd("fail-void", voidUsageId, 2L, voidUsage: true)
                );
            AssertRolledBackDurably(
                sVoid,
                spy,
                baseline,
                commitsBefore,
                rollbacksBefore,
                priorCalcId,
                res,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            var updatedUsage = tentative.Usages.Single(u => u.Id == voidUsageId);
            var voidRev = Assert.Single(
                tentative.UsageRevisions,
                r => !baselineRevIds.Contains(r.Id)
            );
            Assert.Equal(voidRev.Id, updatedUsage.CurrentRevisionId);
            Assert.NotEqual(origRevId, voidRev.Id);
            Assert.Equal(voidUsageId, voidRev.UsageId);
            Assert.True(voidRev.IsVoid);
            Assert.Equal(newOp.Id, voidRev.OperationId);
            Assert.Equal(200m, tentative.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            var corrTx = Assert.Single(tentative.Transactions, t => !baselineTxIds.Contains(t.Id));
            Assert.Equal(30m, corrTx.AmountDelta);
            Assert.Equal(origTxId, corrTx.CorrectionOfId);
        }

        // 4. Package Swap failure (30 g pkg1 -> 30 g pkg2 from 170/200 baseline => 200/170 tentative)
        {
            var sSwap = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sSwap);
            var (swapUsageId, origRevId, origTxId, priorCalcId, baseline) =
                await SeedConsistentBaselineWithPriorCalculationAsync(
                    sSwap,
                    "seed-swap",
                    package1Id,
                    amount: 30m
                );
            Assert.Equal(170m, baseline.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            Assert.Equal(200m, baseline.Packages.Single(p => p.Id == package2Id).CurrentAmount);
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var baselineUsageIds = baseline.Usages.Select(u => u.Id).ToHashSet();
            var baselineRevIds = baseline.UsageRevisions.Select(r => r.Id).ToHashSet();
            var baselineTxIds = baseline.Transactions.Select(t => t.Id).ToHashSet();
            var commitsBefore = sSwap.CommitCount;
            var rollbacksBefore = sSwap.RollbackCount;

            using var db = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: sSwap);
            var res = await CreateRepoWithSpyWriter(sSwap, db, spy)
                .CorrectIngredientUsageAsync(
                    ownerId,
                    CreateCorrectCmd("fail-swap", swapUsageId, 2L, replacementPackageId: package2Id)
                );
            AssertRolledBackDurably(
                sSwap,
                spy,
                baseline,
                commitsBefore,
                rollbacksBefore,
                priorCalcId,
                res,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            Assert.Equal(200m, tentative.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            Assert.Equal(170m, tentative.Packages.Single(p => p.Id == package2Id).CurrentAmount);
            Assert.Equal(2, tentative.Usages.Length);

            var oldUsage = tentative.Usages.Single(u => u.Id == swapUsageId);
            var newUsage = Assert.Single(tentative.Usages, u => !baselineUsageIds.Contains(u.Id));
            var voidRev = tentative.UsageRevisions.Single(r => r.Id == oldUsage.CurrentRevisionId);
            var newRev = tentative.UsageRevisions.Single(r => r.Id == newUsage.CurrentRevisionId);
            Assert.NotEqual(origRevId, voidRev.Id);
            Assert.Equal(swapUsageId, voidRev.UsageId);
            Assert.True(voidRev.IsVoid);
            Assert.Equal(newOp.Id, voidRev.OperationId);
            Assert.DoesNotContain(newRev.Id, baselineRevIds);
            Assert.Equal(newUsage.Id, newRev.UsageId);
            Assert.False(newRev.IsVoid);
            Assert.Equal(newOp.Id, newRev.OperationId);

            var newTxs = tentative.Transactions.Where(t => !baselineTxIds.Contains(t.Id)).ToArray();
            var reversalTx = Assert.Single(newTxs, t => t.InventoryItemId == package1Id);
            var issueTx = Assert.Single(newTxs, t => t.InventoryItemId == package2Id);
            Assert.Equal(30m, reversalTx.AmountDelta);
            Assert.Equal(origTxId, reversalTx.CorrectionOfId);
            Assert.Equal(-30m, issueTx.AmountDelta);
        }

        // 5. Standalone Associate failure (with prior calculation & persisted current revision at writer entry)
        {
            const string standaloneDebitReason = "Standalone hop weigh-out";
            var sAssoc = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sAssoc);
            var (_, _, _, priorCalcId, priorBaseline) =
                await SeedConsistentBaselineWithPriorCalculationAsync(
                    sAssoc,
                    "seed-prior-assoc",
                    package2Id,
                    amount: 10m
                );
            var package1BeforeDebit = priorBaseline.Packages.Single(p => p.Id == package1Id);
            Assert.Equal(200m, package1BeforeDebit.CurrentAmount);
            Assert.Equal(1L, package1BeforeDebit.ConcurrencyVersion);
            var package2BeforeDebit = priorBaseline.Packages.Single(p => p.Id == package2Id);
            Assert.Equal(190m, package2BeforeDebit.CurrentAmount);
            Assert.Equal(2L, package2BeforeDebit.ConcurrencyVersion);

            using var dbBalance = CreateDummyDbContext(baseNow);
            var balanceClock = new FixedTimeProvider(baseNow);
            var balanceUow = new EfUnitOfWork(sAssoc, balanceClock);
            sAssoc.TrackedContext = dbBalance;
            var balanceRepo = new InventoryBalanceRepository(balanceUow, dbBalance, balanceClock);
            var debitRes = await balanceRepo.CorrectPackageBalanceAsync(
                ownerId,
                new PreparedInventoryBalanceCorrection(
                    IdempotencyKey: "seed-standalone-debit-assoc",
                    RequestHash: validHash,
                    PackageId: package1Id,
                    RemainingAmount: 150m,
                    Unit: "g",
                    ExpectedConcurrencyVersion: 1L,
                    Reason: standaloneDebitReason,
                    OccurredAt: boilStart
                )
            );
            Assert.True(debitRes.IsSuccess, $"Standalone balance debit failed: {debitRes.Error}");
            var debit = debitRes.Value!;
            Assert.False(debit.WasReplayed);
            Assert.Equal(package1Id, debit.PackageId);
            Assert.Equal(200m, debit.PreviousAmount);
            Assert.Equal(150m, debit.CorrectedAmount);
            Assert.Equal(-50m, debit.DeltaAmount);
            Assert.Equal("g", debit.Unit);
            Assert.Equal(2L, debit.ResultingConcurrencyVersion);
            var txId = debit.InventoryTransactionId;
            var baseline = sAssoc.ReadDurableSnapshot();

            // Baseline assertions: realistic owner-bound debit on package1 (200 g v1 -> 150 g v2),
            // matching operation/transaction/reason, prior calculation and unrelated package2 preserved.
            var baselinePkg1 = baseline.Packages.Single(p => p.Id == package1Id);
            Assert.Equal(150m, baselinePkg1.CurrentAmount);
            Assert.Equal(2L, baselinePkg1.ConcurrencyVersion);
            Assert.Equal(package2BeforeDebit, baseline.Packages.Single(p => p.Id == package2Id));
            Assert.Equal(
                priorCalcId,
                baseline.Sessions.Single(s => s.Id == sessionId).CurrentCalculationId
            );
            Assert.Contains(baseline.Calculations, c => c.Id == priorCalcId);

            var baselineDebitTx = Assert.Single(baseline.Transactions, t => t.Id == txId);
            Assert.Equal(ownerId, baselineDebitTx.UserId);
            Assert.Equal(package1Id, baselineDebitTx.InventoryItemId);
            Assert.Equal(debit.OperationId, baselineDebitTx.OperationId);
            Assert.Equal(0, baselineDebitTx.LineNumber);
            Assert.Equal("ManualAdjustment", baselineDebitTx.Kind);
            Assert.Equal(-50m, baselineDebitTx.AmountDelta);
            Assert.Null(baselineDebitTx.CorrectionOfId);
            Assert.Equal(standaloneDebitReason, baselineDebitTx.Reason);

            var baselineDebitOp = Assert.Single(
                baseline.Operations,
                o => o.Id == baselineDebitTx.OperationId
            );
            Assert.Equal(debit.OperationId, baselineDebitOp.Id);
            Assert.Equal(ownerId, baselineDebitOp.UserId);
            Assert.Equal("CorrectInventoryPackageBalance", baselineDebitOp.Kind);
            Assert.Equal("Committed", baselineDebitOp.Status);
            Assert.Single(
                baseline.Audits,
                a =>
                    a.OperationId == baselineDebitOp.Id
                    && a.EntityId == package1Id
                    && a.Action == "InventoryPackageBalanceCorrected"
            );

            var baselineUsageIds = baseline.Usages.Select(u => u.Id).ToHashSet();
            var baselineRevIds = baseline.UsageRevisions.Select(r => r.Id).ToHashSet();
            var baselineOpIds = baseline.Operations.Select(o => o.Id).ToHashSet();
            var baselineAllocIds = baseline.Allocations.Select(a => a.Id).ToHashSet();
            var commitsBefore = sAssoc.CommitCount;
            var rollbacksBefore = sAssoc.RollbackCount;

            using var db = CreateDummyDbContext(baseNow);
            var spy = new SpyWriter(inner: null, failWith: failure, session: sAssoc);
            var res = await CreateRepoWithSpyWriter(sAssoc, db, spy)
                .AssociateStandaloneTransactionAsync(
                    ownerId,
                    new PreparedAssociateBrewUsageTransaction(
                        "fail-assoc",
                        validHash,
                        sessionId,
                        2L,
                        txId,
                        20m,
                        planIngId,
                        null,
                        ConfirmAssociation: true,
                        ConfirmTerminalSessionMutation: false
                    )
                );
            AssertRolledBackDurably(
                sAssoc,
                spy,
                baseline,
                commitsBefore,
                rollbacksBefore,
                priorCalcId,
                res,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single();
            var newOp = Assert.Single(tentative.Operations, o => !baselineOpIds.Contains(o.Id));
            var newUsage = Assert.Single(tentative.Usages, u => !baselineUsageIds.Contains(u.Id));
            var newRev = Assert.Single(
                tentative.UsageRevisions,
                r => !baselineRevIds.Contains(r.Id)
            );
            Assert.Equal(newRev.Id, newUsage.CurrentRevisionId);
            Assert.Equal(newUsage.Id, newRev.UsageId);
            Assert.False(newRev.IsVoid);
            Assert.Equal(newOp.Id, newRev.OperationId);
            Assert.Equal(baseline.Allocations.Length + 1, tentative.Allocations.Length);

            // At writer entry: original debit, operation, quantity, version, package2 and transactions persist unchanged;
            // association must not debit again and creates exactly one positive 20 g allocation linked to new usage & original tx.
            Assert.Equal(baselinePkg1, tentative.Packages.Single(p => p.Id == package1Id));
            Assert.Equal(package2BeforeDebit, tentative.Packages.Single(p => p.Id == package2Id));
            Assert.Equal(baseline.Transactions, tentative.Transactions);
            Assert.Equal(baselineDebitTx, Assert.Single(tentative.Transactions, t => t.Id == txId));
            Assert.Equal(
                baselineDebitOp,
                Assert.Single(tentative.Operations, o => o.Id == baselineDebitOp.Id)
            );

            var newAlloc = Assert.Single(
                tentative.Allocations,
                a => !baselineAllocIds.Contains(a.Id)
            );
            Assert.Equal(20m, newAlloc.ConsumedDelta);
            Assert.Equal("Associate", newAlloc.Kind);
            Assert.Equal(newUsage.Id, newAlloc.UsageId);
            Assert.Equal(package1Id, newAlloc.InventoryItemId);
            Assert.Equal(txId, newAlloc.TransactionId);
            Assert.Equal(newOp.Id, newAlloc.OperationId);

            // After durable rollback: original debit, operation, quantity, version, package2 and transactions persist unchanged;
            // no tentative association edits survive failure.
            var durableAfter = sAssoc.ReadDurableSnapshot();
            Assert.Equal(baselinePkg1, durableAfter.Packages.Single(p => p.Id == package1Id));
            Assert.Equal(
                package2BeforeDebit,
                durableAfter.Packages.Single(p => p.Id == package2Id)
            );
            Assert.Equal(baseline.Transactions, durableAfter.Transactions);
            Assert.Equal(
                baselineDebitTx,
                Assert.Single(durableAfter.Transactions, t => t.Id == txId)
            );
            Assert.Equal(
                baselineDebitOp,
                Assert.Single(durableAfter.Operations, o => o.Id == baselineDebitOp.Id)
            );
            Assert.DoesNotContain(durableAfter.Operations, o => o.Id == newOp.Id);
            Assert.DoesNotContain(durableAfter.Usages, u => u.Id == newUsage.Id);
            Assert.DoesNotContain(durableAfter.UsageRevisions, r => r.Id == newRev.Id);
            Assert.DoesNotContain(durableAfter.Allocations, a => a.Id == newAlloc.Id);
        }

        // 6. Durable success control (same shared UoW/DbContext/AutoRecalculator with real writer)
        {
            var sOk = CreateStandardSession("Brewing", 1L);
            SeedActiveReservation(sOk);
            using var db = CreateDummyDbContext(baseNow);
            var (repo, spy) = CreateRealRepoWithForwardingSpy(sOk, db);
            var okRes = await repo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd(
                    "ok-durable-rec",
                    1L,
                    "Tracked",
                    package1Id,
                    amount: 30m,
                    occurredAt: boilStart
                )
            );
            Assert.True(okRes.IsSuccess, $"Unexpected error: {okRes.Error}");
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(1, sOk.CommitCount);
            Assert.Equal(0, sOk.RollbackCount);
            Assert.Null(sOk.TentativeSnapshot);

            var durable = sOk.ReadDurableSnapshot();
            var sess = durable.Sessions.Single(s => s.Id == sessionId);
            Assert.Equal(2L, sess.ConcurrencyVersion);
            Assert.NotNull(sess.CurrentCalculationId);
            var calc = durable.Calculations.Single(c => c.Id == sess.CurrentCalculationId.Value);
            Assert.Equal(41.52m, calc.Ibu);
            var usage = Assert.Single(durable.Usages);
            Assert.Equal(okRes.Value!.Usage!.RevisionId, usage.CurrentRevisionId);
            Assert.Equal(170m, durable.Packages.Single(p => p.Id == package1Id).CurrentAmount);
            Assert.Equal(0m, durable.Reservations.Single().ReservedAmount);
            Assert.Equal(30m, durable.Reservations.Single().FulfilledAmount);
            var input = Assert.Single(
                durable.CalculationUsageInputs,
                i => i.CalculationId == calc.Id
            );
            Assert.Equal(okRes.Value.Usage.RevisionId, input.UsageRevisionId);
        }
    }

    [Fact]
    public async Task Dirty_DbContext_tracker_with_AutoDetectChanges_disabled_rejects_all_entry_points_without_saving_or_clearing_tracker()
    {
        var session = CreateStandardSession("Brewing", 1L);
        var existingUsageId = SeedExistingHopUsage(session);
        using var db = CreateDummyDbContext(baseNow);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var foreignSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = "Foreign",
            Status = "Brewing",
            CreatedAt = baseNow,
            UpdatedAt = baseNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(foreignSession);
        foreignSession.Name = "Dirty foreign change";

        var repo = CreateRealRepo(session, dbOverride: db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordIngredientUsageAsync(
                ownerId,
                CreateRecordCmd("dirty-usage-rec", 1L, "Tracked", package1Id, amount: 30m)
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("dirty-usage-corr", existingUsageId, 1L, newAmount: 40m)
            )
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.AssociateStandaloneTransactionAsync(
                ownerId,
                new PreparedAssociateBrewUsageTransaction(
                    "dirty-usage-assoc",
                    validHash,
                    sessionId,
                    1L,
                    Guid.NewGuid(),
                    20m,
                    planIngId,
                    null,
                    ConfirmAssociation: true,
                    ConfirmTerminalSessionMutation: false
                )
            )
        );

        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Single(db.ChangeTracker.Entries());
        Assert.True(db.ChangeTracker.HasChanges());
        Assert.Equal("Dirty foreign change", foreignSession.Name);
    }

    [Fact]
    public async Task UsageAutoRecalcTestSession_commit_publishes_only_last_flushed_snapshot_and_clears_tentative()
    {
        var session = CreateStandardSession("Brewing", 1L);
        var flushedCalcId = Guid.NewGuid();
        var unflushedCalcId = Guid.NewGuid();
        var unflushedOnlyCalcId = Guid.NewGuid();

        await session.BeginAsync(CancellationToken.None);
        session.Sessions[0].CurrentCalculationId = flushedCalcId;
        await session.FlushAsync(CancellationToken.None);

        // Reader must still see baseline (null) before commit.
        Assert.Null(session.ReadDurableSnapshot().Sessions.Single().CurrentCalculationId);

        // Mutate again WITHOUT flushing, then commit: durable must reflect last flush, not latest CLR value.
        session.Sessions[0].CurrentCalculationId = unflushedCalcId;
        await session.CommitAsync(CancellationToken.None);
        Assert.Null(session.TentativeSnapshot);
        Assert.Equal(
            flushedCalcId,
            session.ReadDurableSnapshot().Sessions.Single().CurrentCalculationId
        );

        // Commit without any flush must leave durable unchanged.
        await session.BeginAsync(CancellationToken.None);
        session.Sessions[0].CurrentCalculationId = unflushedOnlyCalcId;
        await session.CommitAsync(CancellationToken.None);
        Assert.Null(session.TentativeSnapshot);
        Assert.Equal(
            flushedCalcId,
            session.ReadDurableSnapshot().Sessions.Single().CurrentCalculationId
        );
    }

    private static Guid SeedExistingHopUsage(UsageAutoRecalcTestSession session)
    {
        var usageId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var opId = Guid.NewGuid();
        var txId = Guid.NewGuid();

        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                InventoryItemId = package1Id,
                CanonicalIngredientId = canonicalHopId,
                StockMode = "Tracked",
                CurrentRevisionId = revId,
                CreatedAt = boilStart,
                UpdatedAt = boilStart,
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                UsageId = usageId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = opId,
                OriginalName = "Cascade A",
                CanonicalAtUseId = canonicalHopId,
                Amount = 30m,
                Unit = "g",
                IngredientKind = "Hop",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = boilStart,
                IsVoid = false,
                CreatedAt = boilStart,
            }
        );
        session.Transactions.Add(
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = package1Id,
                OperationId = opId,
                LineNumber = 0,
                Kind = "BrewUsage",
                AmountDelta = -30m,
                Reason = "Brew session usage: Cascade A",
                CreatedAt = boilStart,
            }
        );
        session.Allocations.Add(
            new UsageLedgerAllocationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                UsageId = usageId,
                InventoryItemId = package1Id,
                TransactionId = txId,
                OperationId = opId,
                LineNumber = 0,
                ConsumedDelta = 30m,
                Kind = "StockEffect",
                CreatedAt = boilStart,
            }
        );

        return usageId;
    }

    private static void SeedActiveReservation(
        UsageAutoRecalcTestSession session,
        decimal reservedAmount = 30m,
        decimal fulfilledAmount = 0m,
        string status = "Active"
    ) =>
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                PlanIngredientId = planIngId,
                CanonicalIngredientId = canonicalHopId,
                InventoryItemId = package1Id,
                RequiredAmount = 30m,
                RequiredUnit = "g",
                ReservedAmount = reservedAmount,
                FulfilledAmount = fulfilledAmount,
                Status = status,
                CreatedAt = boilStart,
                UpdatedAt = boilStart,
                ConcurrencyVersion = 1L,
            }
        );

    private static void AssertSnapshotsEqual(
        UsageDurableSnapshot expected,
        UsageDurableSnapshot actual
    )
    {
        Assert.Equal(expected.Sessions, actual.Sessions);
        Assert.Equal(expected.Usages, actual.Usages);
        Assert.Equal(expected.UsageRevisions, actual.UsageRevisions);
        Assert.Equal(expected.Allocations, actual.Allocations);
        Assert.Equal(expected.Packages, actual.Packages);
        Assert.Equal(expected.Transactions, actual.Transactions);
        Assert.Equal(expected.Reservations, actual.Reservations);
        Assert.Equal(expected.ReservationEvents, actual.ReservationEvents);
        Assert.Equal(expected.Operations, actual.Operations);
        Assert.Equal(expected.Audits, actual.Audits);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.Calculations, actual.Calculations);
        Assert.Equal(expected.CalculationUsageInputs, actual.CalculationUsageInputs);
        Assert.Equal(expected.CalculationMeasurementInputs, actual.CalculationMeasurementInputs);
        Assert.Equal(expected.MeasurementCorrections, actual.MeasurementCorrections);
    }

    private static PreparedRecordBrewIngredientUsage CreateRecordCmd(
        string key,
        long expectedSessionVersion,
        string stockMode,
        Guid? inventoryItemId,
        Guid? canonicalIngredientId = null,
        string? originalName = null,
        decimal amount = 30m,
        decimal? alphaAcid = null,
        string? form = null,
        DateTimeOffset? occurredAt = null,
        bool confirmTerminal = false
    ) =>
        new(
            key,
            validHash,
            sessionId,
            expectedSessionVersion,
            stockMode,
            inventoryItemId,
            null,
            canonicalIngredientId,
            originalName,
            planIngId,
            amount,
            "g",
            "Hop",
            null,
            null,
            form,
            null,
            alphaAcid,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            occurredAt,
            null,
            false,
            null,
            confirmTerminal
        );

    private static PreparedCorrectBrewIngredientUsage CreateCorrectCmd(
        string key,
        Guid usageId,
        long expectedSessionVersion,
        decimal? newAmount = null,
        bool voidUsage = false,
        Guid? replacementPackageId = null,
        bool confirmTerminal = false
    ) =>
        new(
            key,
            validHash,
            sessionId,
            usageId,
            expectedSessionVersion,
            null,
            null,
            voidUsage,
            newAmount,
            replacementPackageId,
            null,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            default,
            null,
            false,
            null,
            confirmTerminal
        );

    private static UsageAutoRecalcTestSession CreateStandardSession(
        string status,
        long concurrencyVersion
    )
    {
        var session = new UsageAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Usage Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Usage Recalc Plan",
                Status = "Started",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Usage Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.PlanIngredients.Add(
            new BrewPlanIngredientRow
            {
                Id = planIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                OriginalName = "Cascade",
                Amount = 30m,
                Unit = "g",
                StockMode = "Tracked",
                Stage = "Boil",
            }
        );
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalHopId,
                CanonicalKey = "cascade",
                Kind = "Hop",
                Name = "Cascade",
                Aliases = [],
                DefaultStockMode = "Tracked",
            }
        );
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Name = "Usage Recalc Session",
                Status = status,
                StartedAt = baseNow.AddHours(-4),
                BoilStepId = boilStepId,
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = concurrencyVersion,
            }
        );
        session.Steps.Add(
            new BrewSessionStepRow
            {
                Id = boilStepId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 0,
                Status = "Completed",
                ActualStartAt = boilStart,
                ActualEndAt = boilEnd,
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow,
                ConcurrencyVersion = 2L,
            }
        );

        session.Packages.Add(
            new InventoryItemRow
            {
                Id = package1Id,
                UserId = ownerId,
                OriginalName = "Cascade A",
                CanonicalIngredientId = canonicalHopId,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = package2Id,
                UserId = ownerId,
                OriginalName = "Cascade B",
                CanonicalIngredientId = canonicalHopId,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                IngredientKind = "Hop",
                Form = "WholeLeaf",
                AlphaAcidPercent = 15m,
                PackageState = "Open",
                ConcurrencyVersion = 1L,
            }
        );

        SeedSelectedDensity(session, "OG", "PostBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedDensity(session, "FG", "Fermentation", "AlcoholPresent", 1.010m);
        SeedSelectedDensity(session, "PreBoilGravity", "PreBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedPostBoilVolume(session, 20m);

        return session;
    }

    private static void SeedSelectedDensity(
        UsageAutoRecalcTestSession session,
        string role,
        string stage,
        string context,
        decimal sg
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = sg,
                RawUnit = "SG",
                Stage = stage,
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = context,
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static void SeedSelectedPostBoilVolume(
        UsageAutoRecalcTestSession session,
        decimal liters
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = liters,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PostBoilVolume",
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static BrewSessionUsageWriteRepository CreateRealRepo(
        UsageAutoRecalcTestSession session,
        IBrewActualResultAutoRecalculator? recalcOverride = null,
        BrewBotDbContext? dbOverride = null
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = dbOverride ?? BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        session.TrackedContext = db;
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionUsageWriteRepository(uow, db, recalc, clock);
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now) =>
        BrewSessionBoilStepTestData.CreateDummyDbContext(now);

    private sealed class UsageAutoRecalcTestSession : IUnitOfWorkSession
    {
        private readonly Dictionary<Guid, string> capturedAuditJson = [];
        private readonly Dictionary<
            Guid,
            (JsonDocument Document, string Json)
        > capturedEventMetadataById = [];

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewPlanIngredientRow> PlanIngredients { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<UsageLedgerAllocationRow> Allocations { get; } = [];
        public List<InventoryItemRow> Packages { get; } = [];
        public List<InventoryTransactionRow> Transactions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<OperationPlanImpactRow> PlanImpacts { get; } = [];
        public List<InventoryValuationRow> Valuations { get; } = [];
        public List<IngredientStockPolicyRow> StockPolicies { get; } = [];
        public List<CanonicalIngredientRow> CanonicalIngredients { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> MeasurementRevisions { get; } = [];
        public List<MeasurementCorrectionRow> MeasurementCorrections { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public Dictionary<Guid, string?> EventMetadataJsonById { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault => false;
        public BrewBotDbContext? TrackedContext { get; set; }
        public bool HasPendingChanges => this.TrackedContext?.ChangeTracker.HasChanges() == true;
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public Action<int>? OnFlush { get; set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public UsageDurableSnapshot? TentativeSnapshot { get; private set; }
        public UsageDurableSnapshot? DurableSnapshot { get; private set; }

        public UsageDurableSnapshot ReadDurableSnapshot() =>
            this.DurableSnapshot ?? this.CaptureSnapshot();

        private string? CaptureEventMetadataJson(BrewEventRow ev)
        {
            if (ev.Metadata is null)
            {
                return null;
            }

            if (
                this.capturedEventMetadataById.TryGetValue(ev.Id, out var cached)
                && ReferenceEquals(cached.Document, ev.Metadata)
            )
            {
                return cached.Json;
            }

            var json = ev.Metadata.RootElement.GetRawText();
            this.capturedEventMetadataById[ev.Id] = (ev.Metadata, json);
            return json;
        }

        public UsageDurableSnapshot CaptureSnapshot() =>
            new(
                this.Sessions.Select(s => new SessionSnap(
                        s.Id,
                        s.ConcurrencyVersion,
                        s.CurrentCalculationId,
                        s.Status
                    ))
                    .OrderBy(s => s.Id)
                    .ToArray(),
                this.Usages.Select(u => new UsageSnap(
                        u.Id,
                        u.UserId,
                        u.CurrentRevisionId,
                        u.InventoryItemId,
                        u.PlanIngredientId,
                        u.StockMode,
                        u.ConcurrencyVersion
                    ))
                    .OrderBy(u => u.Id)
                    .ToArray(),
                this.UsageRevisions.Select(r => new UsageRevSnap(
                        r.Id,
                        r.UsageId,
                        r.RevisionNumber,
                        r.OperationId,
                        r.Amount,
                        r.Unit,
                        r.IsVoid
                    ))
                    .OrderBy(r => r.Id)
                    .ToArray(),
                this.Allocations.Select(a => new AllocSnap(
                        a.Id,
                        a.UsageId,
                        a.InventoryItemId,
                        a.TransactionId,
                        a.OperationId,
                        a.ConsumedDelta,
                        a.Kind
                    ))
                    .OrderBy(a => a.Id)
                    .ToArray(),
                this.Packages.Select(p => new PkgSnap(
                        p.Id,
                        p.CurrentAmount,
                        p.PackageState,
                        p.ConcurrencyVersion
                    ))
                    .OrderBy(p => p.Id)
                    .ToArray(),
                this.Transactions.Select(t => new TxSnap(
                        t.Id,
                        t.UserId,
                        t.InventoryItemId,
                        t.OperationId,
                        t.LineNumber,
                        t.Kind,
                        t.AmountDelta,
                        t.CorrectionOfId,
                        t.Reason
                    ))
                    .OrderBy(t => t.Id)
                    .ToArray(),
                this.Reservations.Select(r => new ResSnap(
                        r.Id,
                        r.PlanIngredientId,
                        r.InventoryItemId,
                        r.Status,
                        r.FulfilledAmount,
                        r.ReservedAmount,
                        r.ConcurrencyVersion
                    ))
                    .OrderBy(r => r.Id)
                    .ToArray(),
                this.ReservationEvents.Select(e => new ResEventSnap(
                        e.Id,
                        e.ReservationId,
                        e.OperationId,
                        e.ReservedDelta,
                        e.FulfilledDelta,
                        e.Reason
                    ))
                    .OrderBy(e => e.Id)
                    .ToArray(),
                this.Operations.Select(o => new OpSnap(
                        o.Id,
                        o.UserId,
                        o.IdempotencyKey,
                        o.Kind,
                        o.Status
                    ))
                    .OrderBy(o => o.Id)
                    .ToArray(),
                this.Audits.Select(a => new AuditSnap(a.Id, a.OperationId, a.EntityId, a.Action))
                    .OrderBy(a => a.Id)
                    .ToArray(),
                this.Events.Select(e => new EventSnap(
                        e.Id,
                        e.UserId,
                        e.OperationId,
                        e.Kind,
                        e.StepId,
                        e.UsageId,
                        this.CaptureEventMetadataJson(e)
                    ))
                    .OrderBy(e => e.Id)
                    .ToArray(),
                this.Calculations.Select(c => new CalcSnap(
                        c.Id,
                        c.Scope,
                        c.SessionVersion,
                        c.Ibu,
                        c.AbvPercent
                    ))
                    .OrderBy(c => c.Id)
                    .ToArray(),
                this.CalculationUsageInputs.Select(i => new CalcUsageInputSnap(
                        i.CalculationId,
                        i.UsageRevisionId
                    ))
                    .OrderBy(i => i.CalculationId)
                    .ThenBy(i => i.UsageRevisionId)
                    .ToArray(),
                this.CalculationMeasurementInputs.Select(i => new CalcMeasurementInputSnap(
                        i.Id,
                        i.CalculationId,
                        i.MeasurementRevisionId,
                        i.CorrectionId,
                        i.Role
                    ))
                    .OrderBy(i => i.Id)
                    .ToArray(),
                this.MeasurementCorrections.Select(c => new MeasurementCorrectionSnap(
                        c.Id,
                        c.MeasurementRevisionId,
                        c.OriginalExtractRevisionId,
                        c.FormulaKey,
                        c.CorrectedValue,
                        c.State
                    ))
                    .OrderBy(c => c.Id)
                    .ToArray()
            );

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                foreach (var audit in this.Audits)
                {
                    if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                    {
                        audit.Details = JsonDocument.Parse(json);
                    }
                }

                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewPlanIngredientRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanIngredientRow>(this.PlanIngredients);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(UsageLedgerAllocationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<UsageLedgerAllocationRow>(this.Allocations);
            }

            if (typeof(T) == typeof(InventoryItemRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<InventoryItemRow>(this.Packages);
            }

            if (typeof(T) == typeof(InventoryTransactionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryTransactionRow>(this.Transactions);
            }

            if (typeof(T) == typeof(InventoryReservationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryReservationRow>(this.Reservations);
            }

            if (typeof(T) == typeof(ReservationEventRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ReservationEventRow>(this.ReservationEvents);
            }

            if (typeof(T) == typeof(OperationPlanImpactRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<OperationPlanImpactRow>(this.PlanImpacts);
            }

            if (typeof(T) == typeof(InventoryValuationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<InventoryValuationRow>(this.Valuations);
            }

            if (typeof(T) == typeof(IngredientStockPolicyRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<IngredientStockPolicyRow>(this.StockPolicies);
            }

            if (typeof(T) == typeof(CanonicalIngredientRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CanonicalIngredientRow>(this.CanonicalIngredients);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.MeasurementRevisions);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.MeasurementCorrections);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewIngredientUsageRow u:
                    this.Usages.Add(u);
                    break;
                case BrewUsageRevisionRow r:
                    this.UsageRevisions.Add(r);
                    break;
                case UsageLedgerAllocationRow al:
                    this.Allocations.Add(al);
                    break;
                case InventoryTransactionRow tx:
                    this.Transactions.Add(tx);
                    break;
                case ReservationEventRow re:
                    this.ReservationEvents.Add(re);
                    break;
                case OperationPlanImpactRow imp:
                    this.PlanImpacts.Add(imp);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    this.EventMetadataJsonById[ev.Id] = ev.Metadata?.RootElement.GetRawText();
                    break;
                case MeasurementCorrectionRow corr:
                    this.MeasurementCorrections.Add(corr);
                    break;
                case BrewCalculationRow calc:
                    this.Calculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.CalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.CalculationUsageInputs.Add(ui);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            this.DurableSnapshot ??= this.CaptureSnapshot();
            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            this.OnFlush?.Invoke(this.FlushCount);

            var previousPackages = (this.TentativeSnapshot ?? this.DurableSnapshot)?.Packages;
            if (previousPackages is not null)
            {
                var previousById = previousPackages.ToDictionary(p => p.Id);
                foreach (var pkg in this.Packages)
                {
                    if (
                        previousById.TryGetValue(pkg.Id, out var prev)
                        && pkg.ConcurrencyVersion == prev.ConcurrencyVersion
                        && (
                            pkg.CurrentAmount != prev.CurrentAmount
                            || !string.Equals(
                                pkg.PackageState,
                                prev.PackageState,
                                StringComparison.Ordinal
                            )
                        )
                    )
                    {
                        pkg.ConcurrencyVersion++;
                    }
                }
            }

            foreach (var audit in this.Audits)
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    this.capturedAuditJson[audit.Id] = JsonSerializer.Serialize(
                        audit.Details.RootElement
                    );
                }
            }

            this.TentativeSnapshot = this.CaptureSnapshot();
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            if (this.TentativeSnapshot is not null)
            {
                this.DurableSnapshot = this.TentativeSnapshot;
            }

            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static BrewSessionUsageWriteRepository CreateRepoWithSpyWriter(
        UsageAutoRecalcTestSession session,
        BrewBotDbContext db,
        SpyWriter spy
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        session.TrackedContext = db;
        var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
        return new BrewSessionUsageWriteRepository(uow, db, recalc, clock);
    }

    private static (
        BrewSessionUsageWriteRepository Repo,
        SpyWriter Spy
    ) CreateRealRepoWithForwardingSpy(UsageAutoRecalcTestSession session, BrewBotDbContext db)
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        session.TrackedContext = db;
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var spy = new SpyWriter(writer, failWith: null, session: session);
        var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
        return (new BrewSessionUsageWriteRepository(uow, db, recalc, clock), spy);
    }

    private sealed record SessionSnap(
        Guid Id,
        long ConcurrencyVersion,
        Guid? CurrentCalculationId,
        string Status
    );

    private sealed record UsageSnap(
        Guid Id,
        Guid UserId,
        Guid? CurrentRevisionId,
        Guid? InventoryItemId,
        Guid? PlanIngredientId,
        string StockMode,
        long ConcurrencyVersion
    );

    private sealed record UsageRevSnap(
        Guid Id,
        Guid UsageId,
        int RevisionNumber,
        Guid OperationId,
        decimal Amount,
        string Unit,
        bool IsVoid
    );

    private sealed record AllocSnap(
        Guid Id,
        Guid UsageId,
        Guid? InventoryItemId,
        Guid? TransactionId,
        Guid OperationId,
        decimal ConsumedDelta,
        string Kind
    );

    private sealed record PkgSnap(
        Guid Id,
        decimal CurrentAmount,
        string PackageState,
        long ConcurrencyVersion
    );

    private sealed record TxSnap(
        Guid Id,
        Guid UserId,
        Guid InventoryItemId,
        Guid OperationId,
        int LineNumber,
        string Kind,
        decimal AmountDelta,
        Guid? CorrectionOfId,
        string? Reason
    );

    private sealed record ResSnap(
        Guid Id,
        Guid PlanIngredientId,
        Guid? InventoryItemId,
        string Status,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        long ConcurrencyVersion
    );

    private sealed record ResEventSnap(
        Guid Id,
        Guid ReservationId,
        Guid OperationId,
        decimal ReservedDelta,
        decimal FulfilledDelta,
        string Reason
    );

    private sealed record OpSnap(
        Guid Id,
        Guid UserId,
        string IdempotencyKey,
        string Kind,
        string Status
    );

    private sealed record AuditSnap(Guid Id, Guid OperationId, Guid EntityId, string Action);

    private sealed record EventSnap(
        Guid Id,
        Guid UserId,
        Guid OperationId,
        string Kind,
        Guid? StepId,
        Guid? UsageId,
        string? MetadataJson
    );

    private sealed record CalcSnap(
        Guid Id,
        string Scope,
        long? SessionVersion,
        decimal? Ibu,
        decimal? AbvPercent
    );

    private sealed record CalcUsageInputSnap(Guid CalculationId, Guid UsageRevisionId);

    private sealed record CalcMeasurementInputSnap(
        Guid Id,
        Guid CalculationId,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        string? Role
    );

    private sealed record MeasurementCorrectionSnap(
        Guid Id,
        Guid MeasurementRevisionId,
        Guid? OriginalExtractRevisionId,
        string FormulaKey,
        decimal? CorrectedValue,
        string State
    );

    // Snapshot arrays hold fresh scalar record copies (not immutable collections).
    private sealed record UsageDurableSnapshot(
        SessionSnap[] Sessions,
        UsageSnap[] Usages,
        UsageRevSnap[] UsageRevisions,
        AllocSnap[] Allocations,
        PkgSnap[] Packages,
        TxSnap[] Transactions,
        ResSnap[] Reservations,
        ResEventSnap[] ReservationEvents,
        OpSnap[] Operations,
        AuditSnap[] Audits,
        EventSnap[] Events,
        CalcSnap[] Calculations,
        CalcUsageInputSnap[] CalculationUsageInputs,
        CalcMeasurementInputSnap[] CalculationMeasurementInputs,
        MeasurementCorrectionSnap[] MeasurementCorrections
    );

    private sealed class SpyWriter(
        IBrewActualResultWriter? inner,
        CommandError? failWith = null,
        UsageAutoRecalcTestSession? session = null
    ) : IBrewActualResultWriter
    {
        public int CallCount { get; private set; }
        public List<int> FlushCountAtEntry { get; } = [];
        public List<UsageDurableSnapshot> TentativeAtEntry { get; } = [];

        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            if (session is not null)
            {
                this.FlushCountAtEntry.Add(session.FlushCount);
                if (session.TentativeSnapshot is not null)
                {
                    this.TentativeAtEntry.Add(session.TentativeSnapshot);
                }
            }

            if (failWith is not null)
            {
                return Task.FromResult(
                    CommandResult<BrewActualResultWriteReceipt>.Failure(failWith)
                );
            }

            return inner!.StageAsync(context, cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NoOpDbInterceptor : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result
        ) => InterceptionResult<int>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result
        ) => InterceptionResult<object>.SuppressWithResult(0);

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<object>.SuppressWithResult(0));

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result
        ) => InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader());

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        ) =>
            ValueTask.FromResult(
                InterceptionResult<DbDataReader>.SuppressWithResult(new EmptyReader())
            );
    }

    private sealed class EmptyReader : DbDataReader
    {
        public override int FieldCount => 0;
        public override int RecordsAffected => 0;
        public override bool HasRows => false;
        public override bool IsClosed => false;
        public override int Depth => 0;
        public override object this[int ordinal] => throw new NotSupportedException();
        public override object this[string name] => throw new NotSupportedException();

        public override bool GetBoolean(int ordinal) => throw new NotSupportedException();

        public override byte GetByte(int ordinal) => throw new NotSupportedException();

        public override long GetBytes(
            int ordinal,
            long dataOffset,
            byte[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override char GetChar(int ordinal) => throw new NotSupportedException();

        public override long GetChars(
            int ordinal,
            long dataOffset,
            char[]? buffer,
            int bufferOffset,
            int length
        ) => 0;

        public override string GetDataTypeName(int ordinal) => string.Empty;

        public override DateTime GetDateTime(int ordinal) => throw new NotSupportedException();

        public override decimal GetDecimal(int ordinal) => throw new NotSupportedException();

        public override double GetDouble(int ordinal) => throw new NotSupportedException();

        public override System.Collections.IEnumerator GetEnumerator() =>
            Array.Empty<object>().GetEnumerator();

        [return: DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicFields
                | DynamicallyAccessedMemberTypes.PublicProperties
        )]
        public override Type GetFieldType(int ordinal) => typeof(object);

        public override float GetFloat(int ordinal) => throw new NotSupportedException();

        public override Guid GetGuid(int ordinal) => throw new NotSupportedException();

        public override short GetInt16(int ordinal) => throw new NotSupportedException();

        public override int GetInt32(int ordinal) => throw new NotSupportedException();

        public override long GetInt64(int ordinal) => throw new NotSupportedException();

        public override string GetName(int ordinal) => string.Empty;

        public override int GetOrdinal(string name) => -1;

        public override string GetString(int ordinal) => string.Empty;

        public override object GetValue(int ordinal) => DBNull.Value;

        public override int GetValues(object[] values) => 0;

        public override bool IsDBNull(int ordinal) => true;

        public override bool NextResult() => false;

        public override bool Read() => false;
    }
}
