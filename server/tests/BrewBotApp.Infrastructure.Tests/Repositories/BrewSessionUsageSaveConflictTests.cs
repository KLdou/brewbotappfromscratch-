using System.Reflection;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionUsageSaveConflictTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid canonicalId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1");
    private static readonly Guid package1Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid package2Id = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2");
    private static readonly DateTimeOffset now = new(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
    private static readonly string requestHash = new('a', 64);

    [Theory]
    [InlineData("record", 1, "concurrency")]
    [InlineData("record", 2, "concurrency")]
    [InlineData("record", 1, "idempotency")]
    [InlineData("record", 2, "idempotency")]
    [InlineData("associate", 1, "concurrency")]
    [InlineData("associate", 2, "idempotency")]
    [InlineData("void", 1, "concurrency")]
    [InlineData("void", 2, "idempotency")]
    [InlineData("swap", 1, "concurrency")]
    [InlineData("swap", 2, "idempotency")]
    [InlineData("swap", 3, "concurrency")]
    [InlineData("swap", 3, "idempotency")]
    [InlineData("correct", 1, "concurrency")]
    [InlineData("correct", 2, "idempotency")]
    public async Task Mapped_save_conflicts_return_typed_conflict_without_subsequent_flush_recalc_commit_or_second_rollback(
        string phase,
        int failOnFlush,
        string faultKind
    )
    {
        var fault =
            faultKind == "concurrency"
                ? (Exception)new DbUpdateConcurrencyException("concurrency conflict")
                : CreateUniqueViolation("uq_domain_operation_idempotency");
        var expectedField =
            faultKind == "concurrency" ? "ExpectedSessionConcurrencyVersion" : "IdempotencyKey";

        var session = SeedSession(phase, out var usageId, out var txId);
        session.FailOnFlush(failOnFlush, fault);
        await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var recalc = new SpyAutoRecalculator();
        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, new FixedTimeProvider(now));

        var result = await ExecutePhaseAsync(repo, phase, usageId, txId);

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Equal(failOnFlush, session.FlushCount);
        Assert.Equal(0, recalc.CallCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, GetSuppressionDepth(db));
    }

    [Fact]
    public async Task Unrelated_exceptions_wrong_constraints_wrapped_inner_text_only_and_cancellation_propagate()
    {
        var cases = new Exception[]
        {
            CreateUniqueViolation("uq_other_constraint"),
            CreatePgDbUpdateException(
                PostgresErrorCodes.ForeignKeyViolation,
                "uq_domain_operation_idempotency"
            ),
            new DbUpdateException(
                "wrapped",
                new InvalidOperationException(
                    "wrapper",
                    CreatePgException(
                        PostgresErrorCodes.UniqueViolation,
                        "uq_domain_operation_idempotency"
                    )
                )
            ),
            new DbUpdateException("mentions uq_domain_operation_idempotency in text only"),
            new InvalidOperationException("unrelated boom"),
            new OperationCanceledException("canceled"),
        };

        foreach (var expected in cases)
        {
            var session = SeedSession("record", out var usageId, out var txId);
            session.FailOnFlush(1, expected);
            await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
            using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
            var recalc = new SpyAutoRecalculator();
            var repo = new BrewSessionUsageWriteRepository(
                uow,
                db,
                recalc,
                new FixedTimeProvider(now)
            );

            var actual = await Record.ExceptionAsync(() =>
                ExecutePhaseAsync(repo, "record", usageId, txId)
            );

            Assert.Same(expected, actual);
            Assert.Equal(1, session.FlushCount);
            Assert.Equal(0, recalc.CallCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, GetSuppressionDepth(db));
        }
    }

    [Fact]
    public async Task Successful_record_flow_flushes_recalculates_commits_and_leaves_no_suppression_scope()
    {
        var session = SeedSession("record", out var usageId, out var txId);
        await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var recalc = new SpyAutoRecalculator();
        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, new FixedTimeProvider(now));

        var result = await ExecutePhaseAsync(repo, "record", usageId, txId);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(3, session.FlushCount); // 2 domain flushes + 1 EfUnitOfWork.CommitAsync flush
        Assert.Equal(1, recalc.CallCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Equal(0, GetSuppressionDepth(db));
    }

    [Theory]
    [InlineData(1, "concurrency", "rollback")]
    [InlineData(1, "concurrency", "dispose")]
    [InlineData(1, "concurrency", "both")]
    [InlineData(1, "idempotency", "rollback")]
    [InlineData(1, "idempotency", "dispose")]
    [InlineData(1, "idempotency", "both")]
    [InlineData(2, "concurrency", "rollback")]
    [InlineData(2, "concurrency", "both")]
    [InlineData(2, "idempotency", "dispose")]
    [InlineData(2, "idempotency", "both")]
    public async Task Mapped_save_conflict_with_independent_cleanup_failure_propagates_primary_and_attached_diagnostics(
        int failOnFlush,
        string faultKind,
        string cleanupFailureMode
    )
    {
        var primaryFault =
            faultKind == "concurrency"
                ? (Exception)new DbUpdateConcurrencyException("concurrency conflict")
                : CreateUniqueViolation("uq_domain_operation_idempotency");
        var rollbackFault = new IOException("rollback transport failed");
        var disposeFault = new ObjectDisposedException("transaction dispose failed");

        var session = SeedSession("record", out var usageId, out var txId);
        session.FailOnFlush(failOnFlush, primaryFault);
        if (cleanupFailureMode is "rollback" or "both")
        {
            session.FailOnRollback(rollbackFault);
        }

        if (cleanupFailureMode is "dispose" or "both")
        {
            session.FailOnDisposeTransaction(disposeFault);
        }

        await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var recalc = new SpyAutoRecalculator();
        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, new FixedTimeProvider(now));

        var actual = await Record.ExceptionAsync(() =>
            ExecutePhaseAsync(repo, "record", usageId, txId)
        );

        Assert.Same(primaryFault, actual);
        var attached = actual!.Data["PersistenceCleanupFailure"];
        if (cleanupFailureMode == "rollback")
        {
            Assert.Same(rollbackFault, attached);
        }
        else if (cleanupFailureMode == "dispose")
        {
            Assert.Same(disposeFault, attached);
        }
        else
        {
            var list = Assert.IsType<List<Exception>>(attached);
            Assert.Equal(2, list.Count);
            Assert.Same(rollbackFault, list[0]);
            Assert.Same(disposeFault, list[1]);
        }

        Assert.Equal(failOnFlush, session.FlushCount);
        Assert.Equal(0, recalc.CallCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Equal(0, GetSuppressionDepth(db));
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());
    }

    [Theory]
    [InlineData("concurrency")]
    [InlineData("idempotency")]
    public async Task Record_implicit_commit_flush_3_propagates_unchanged_while_explicit_flush_2_maps(
        string faultKind
    )
    {
        var fault =
            faultKind == "concurrency"
                ? (Exception)new DbUpdateConcurrencyException("commit flush concurrency")
                : CreateUniqueViolation("uq_domain_operation_idempotency");
        var expectedField =
            faultKind == "concurrency" ? "ExpectedSessionConcurrencyVersion" : "IdempotencyKey";

        // Explicit flush 2 maps to typed Conflict before recalculation
        var explicitSession = SeedSession("record", out var explicitUsageId, out var explicitTxId);
        explicitSession.FailOnFlush(2, fault);
        await using (
            var explicitUow = new EfUnitOfWork(explicitSession, new FixedTimeProvider(now))
        )
        {
            using var explicitDb = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
            var explicitRecalc = new SpyAutoRecalculator();
            var explicitRepo = new BrewSessionUsageWriteRepository(
                explicitUow,
                explicitDb,
                explicitRecalc,
                new FixedTimeProvider(now)
            );

            var explicitResult = await ExecutePhaseAsync(
                explicitRepo,
                "record",
                explicitUsageId,
                explicitTxId
            );

            Assert.False(explicitResult.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, explicitResult.Error!.Kind);
            Assert.Equal(expectedField, explicitResult.Error.Field);
            Assert.Equal(2, explicitSession.FlushCount);
            Assert.Equal(0, explicitRecalc.CallCount);
            Assert.Equal(0, explicitSession.CommitCount);
            Assert.Equal(1, explicitSession.RollbackCount);
            Assert.Equal(1, explicitSession.DisposeTransactionCount);
            Assert.Equal(0, GetSuppressionDepth(explicitDb));
        }

        // Implicit flush 3 (inside EfUnitOfWork.CommitAsync) propagates exact exception unchanged
        var implicitSession = SeedSession("record", out var implicitUsageId, out var implicitTxId);
        implicitSession.FailOnFlush(3, fault);
        await using var implicitUow = new EfUnitOfWork(implicitSession, new FixedTimeProvider(now));
        using var implicitDb = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var implicitRecalc = new SpyAutoRecalculator();
        var implicitRepo = new BrewSessionUsageWriteRepository(
            implicitUow,
            implicitDb,
            implicitRecalc,
            new FixedTimeProvider(now)
        );

        var actual = await Record.ExceptionAsync(() =>
            ExecutePhaseAsync(implicitRepo, "record", implicitUsageId, implicitTxId)
        );

        Assert.Same(fault, actual);
        Assert.Equal(3, implicitSession.FlushCount);
        Assert.Equal(1, implicitRecalc.CallCount);
        Assert.Equal(0, implicitSession.CommitCount);
        Assert.Equal(1, implicitSession.RollbackCount);
        Assert.Equal(1, implicitSession.DisposeTransactionCount);
        Assert.Equal(0, GetSuppressionDepth(implicitDb));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            implicitUow.BeginTransactionAsync()
        );
    }

    [Fact]
    public async Task Record_recalculation_fault_propagates_unchanged_before_commit()
    {
        var faults = new Exception[]
        {
            new InvalidOperationException("recalculation failure"),
            CreateUniqueViolation("uq_domain_operation_idempotency"),
        };

        foreach (var fault in faults)
        {
            var session = SeedSession("record", out var usageId, out var txId);
            await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
            using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
            var recalc = new SpyAutoRecalculator(fault);
            var repo = new BrewSessionUsageWriteRepository(
                uow,
                db,
                recalc,
                new FixedTimeProvider(now)
            );

            var actual = await Record.ExceptionAsync(() =>
                ExecutePhaseAsync(repo, "record", usageId, txId)
            );

            Assert.Same(fault, actual);
            Assert.Equal(2, session.FlushCount);
            Assert.Equal(1, recalc.CallCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(1, session.DisposeTransactionCount);
            Assert.Equal(0, GetSuppressionDepth(db));
        }
    }

    [Fact]
    public async Task Record_provider_commit_failure_surfaces_CommitOutcomeUnknownException_not_conflict()
    {
        var commitFault = CreateUniqueViolation("uq_domain_operation_idempotency");
        var session = SeedSession("record", out var usageId, out var txId);
        session.FailOnCommit(commitFault);
        await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var recalc = new SpyAutoRecalculator();
        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, new FixedTimeProvider(now));

        var actual = await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            ExecutePhaseAsync(repo, "record", usageId, txId)
        );

        Assert.Same(commitFault, actual.InnerException);
        Assert.Equal(3, session.FlushCount);
        Assert.Equal(1, recalc.CallCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Equal(0, GetSuppressionDepth(db));
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());
    }

    [Fact]
    public async Task Actual_caller_cancellation_during_explicit_flush_propagates_OperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        var session = SeedSession("record", out var usageId, out var txId);
        session.CancelBeforeFlush(2, cts);
        await using var uow = new EfUnitOfWork(session, new FixedTimeProvider(now));
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(now);
        var recalc = new SpyAutoRecalculator();
        var repo = new BrewSessionUsageWriteRepository(uow, db, recalc, new FixedTimeProvider(now));

        var actual = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ExecutePhaseAsync(repo, "record", usageId, txId, cts.Token)
        );

        Assert.Equal(cts.Token, actual.CancellationToken);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(0, recalc.CallCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Equal(0, GetSuppressionDepth(db));
    }

    private static Task<
        CommandResult<BrewBotApp.Application.BrewSessions.Models.Results.BrewIngredientUsageOperationResult>
    > ExecutePhaseAsync(
        BrewSessionUsageWriteRepository repo,
        string phase,
        Guid usageId,
        Guid txId,
        CancellationToken cancellationToken = default
    ) =>
        phase switch
        {
            "record" => repo.RecordIngredientUsageAsync(
                ownerId,
                new PreparedRecordBrewIngredientUsage(
                    IdempotencyKey: "save-conflict-record",
                    RequestHash: requestHash,
                    BrewSessionId: sessionId,
                    ExpectedSessionConcurrencyVersion: 1L,
                    StockMode: "AssumedAvailable",
                    InventoryItemId: null,
                    ExpectedPackageConcurrencyVersion: null,
                    CanonicalIngredientId: canonicalId,
                    OriginalName: "Cascade",
                    PlanIngredientId: null,
                    Amount: 25m,
                    Unit: "g",
                    IngredientKind: "Hop",
                    ManufacturerName: null,
                    CountryOfOrigin: null,
                    Form: "Pellet",
                    CropYear: null,
                    AlphaAcidPercent: 10m,
                    ColorEbc: null,
                    ExtractPercent: null,
                    ExtractBasis: null,
                    MoisturePercent: null,
                    ConcentrationPercent: null,
                    ConcentrationBasis: null,
                    DensityGPerMl: null,
                    GrainState: null,
                    OccurredAt: now,
                    Notes: null,
                    ConfirmCrossPlanReservationImpact: false,
                    TargetAffectedPlanId: null,
                    ConfirmTerminalSessionMutation: false,
                    OutsidePlan: true
                ),
                cancellationToken
            ),
            "associate" => repo.AssociateStandaloneTransactionAsync(
                ownerId,
                new PreparedAssociateBrewUsageTransaction(
                    IdempotencyKey: "save-conflict-associate",
                    RequestHash: requestHash,
                    BrewSessionId: sessionId,
                    ExpectedSessionConcurrencyVersion: 1L,
                    InventoryTransactionId: txId,
                    Amount: 25m,
                    PlanIngredientId: null,
                    Notes: null,
                    ConfirmAssociation: true,
                    ConfirmTerminalSessionMutation: false,
                    OutsidePlan: true
                )
            ),
            "void" => repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("save-conflict-void", usageId, voidUsage: true)
            ),
            "swap" => repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd(
                    "save-conflict-swap",
                    usageId,
                    voidUsage: false,
                    replacementPackageId: package2Id
                )
            ),
            "correct" => repo.CorrectIngredientUsageAsync(
                ownerId,
                CreateCorrectCmd("save-conflict-correct", usageId, voidUsage: false, newAmount: 30m)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(phase)),
        };

    private static PreparedCorrectBrewIngredientUsage CreateCorrectCmd(
        string key,
        Guid usageId,
        bool voidUsage,
        decimal? newAmount = null,
        Guid? replacementPackageId = null
    ) =>
        new(
            IdempotencyKey: key,
            RequestHash: requestHash,
            BrewSessionId: sessionId,
            UsageId: usageId,
            ExpectedSessionConcurrencyVersion: 1L,
            ExpectedUsageConcurrencyVersion: null,
            ExpectedPackageConcurrencyVersion: null,
            VoidUsage: voidUsage,
            NewAmount: newAmount,
            ReplacementInventoryItemId: replacementPackageId,
            ExpectedReplacementPackageConcurrencyVersion: null,
            PlanIngredientId: BrewSessionFieldPatch<Guid?>.Unspecified,
            OriginalName: BrewSessionFieldPatch<string?>.Unspecified,
            IngredientKind: BrewSessionFieldPatch<string?>.Unspecified,
            ManufacturerName: BrewSessionFieldPatch<string?>.Unspecified,
            CountryOfOrigin: BrewSessionFieldPatch<string?>.Unspecified,
            Form: BrewSessionFieldPatch<string?>.Unspecified,
            CropYear: BrewSessionFieldPatch<int?>.Unspecified,
            AlphaAcidPercent: BrewSessionFieldPatch<decimal?>.Unspecified,
            ColorEbc: BrewSessionFieldPatch<decimal?>.Unspecified,
            ExtractPercent: BrewSessionFieldPatch<decimal?>.Unspecified,
            ExtractBasis: BrewSessionFieldPatch<string?>.Unspecified,
            MoisturePercent: BrewSessionFieldPatch<decimal?>.Unspecified,
            ConcentrationPercent: BrewSessionFieldPatch<decimal?>.Unspecified,
            ConcentrationBasis: BrewSessionFieldPatch<string?>.Unspecified,
            DensityGPerMl: BrewSessionFieldPatch<decimal?>.Unspecified,
            GrainState: BrewSessionFieldPatch<string?>.Unspecified,
            OccurredAt: BrewSessionFieldPatch<DateTimeOffset?>.Unspecified,
            Notes: BrewSessionFieldPatch<string?>.Unspecified,
            Reason: "Test conflict",
            ConfirmCrossPlanReservationImpact: false,
            TargetAffectedPlanId: null,
            ConfirmTerminalSessionMutation: false
        );

    private static SaveConflictTestSession SeedSession(
        string phase,
        out Guid usageId,
        out Guid txId
    )
    {
        var session = new SaveConflictTestSession();
        usageId = Guid.NewGuid();
        txId = Guid.NewGuid();

        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Brewing",
                StartedAt = now.AddHours(-1),
                CreatedAt = now.AddHours(-1),
                UpdatedAt = now.AddHours(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalId,
                Kind = "Hop",
                Name = "Cascade",
                IsActive = true,
            }
        );
        session.StockPolicies.Add(
            new IngredientStockPolicyRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                Mode = "AssumedAvailable",
            }
        );
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = package1Id,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade Lot 1",
                IngredientKind = "Hop",
                Form = "Pellet",
                AlphaAcidPercent = 10m,
                InitialAmount = 200m,
                CurrentAmount = 175m,
                InitialUnit = "g",
                CreatedAt = now.AddDays(-2),
                UpdatedAt = now.AddDays(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.Packages.Add(
            new InventoryItemRow
            {
                Id = package2Id,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade Lot 2",
                IngredientKind = "Hop",
                Form = "Pellet",
                AlphaAcidPercent = 11m,
                InitialAmount = 200m,
                CurrentAmount = 200m,
                InitialUnit = "g",
                CreatedAt = now.AddDays(-1),
                UpdatedAt = now.AddDays(-1),
                ConcurrencyVersion = 1L,
            }
        );

        if (phase == "associate")
        {
            session.Transactions.Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = package1Id,
                    OperationId = Guid.NewGuid(),
                    Kind = "ManualAdjustment",
                    AmountDelta = -25m,
                    CreatedAt = now.AddMinutes(-10),
                }
            );
        }
        else if (phase is "void" or "swap" or "correct")
        {
            var rev1Id = Guid.NewGuid();
            var opRec = Guid.NewGuid();
            var isTracked = phase == "swap";
            session.Usages.Add(
                new BrewIngredientUsageRow
                {
                    Id = usageId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    InventoryItemId = isTracked ? package1Id : null,
                    CanonicalIngredientId = canonicalId,
                    StockMode = isTracked ? "Tracked" : "AssumedAvailable",
                    CurrentRevisionId = rev1Id,
                    CreatedAt = now.AddMinutes(-30),
                    UpdatedAt = now.AddMinutes(-30),
                    ConcurrencyVersion = 1L,
                }
            );
            session.UsageRevisions.Add(
                new BrewUsageRevisionRow
                {
                    Id = rev1Id,
                    UserId = ownerId,
                    UsageId = usageId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opRec,
                    OriginalName = "Cascade",
                    CanonicalAtUseId = canonicalId,
                    Amount = 25m,
                    Unit = "g",
                    IngredientKind = "Hop",
                    Form = "Pellet",
                    AlphaAcidPercent = 10m,
                    IsVoid = false,
                    CreatedAt = now.AddMinutes(-30),
                }
            );
            if (isTracked)
            {
                var origTxId = Guid.NewGuid();
                session.Transactions.Add(
                    new InventoryTransactionRow
                    {
                        Id = origTxId,
                        UserId = ownerId,
                        InventoryItemId = package1Id,
                        OperationId = opRec,
                        Kind = "SessionUsage",
                        AmountDelta = -25m,
                        CreatedAt = now.AddMinutes(-30),
                    }
                );
                session.Allocations.Add(
                    new UsageLedgerAllocationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        UsageId = usageId,
                        InventoryItemId = package1Id,
                        TransactionId = origTxId,
                        OperationId = opRec,
                        LineNumber = 0,
                        ConsumedDelta = 25m,
                        Kind = "StockEffect",
                        CreatedAt = now.AddMinutes(-30),
                    }
                );
            }
        }

        return session;
    }

    private static int GetSuppressionDepth(BrewBotDbContext db)
    {
        var field = typeof(BrewBotDbContext).GetField(
            "suppressConcurrencyVersionAdvanceDepth",
            BindingFlags.Instance | BindingFlags.NonPublic
        )!;
        return (int)field.GetValue(db)!;
    }

    private static DbUpdateException CreateUniqueViolation(string constraintName) =>
        CreatePgDbUpdateException(PostgresErrorCodes.UniqueViolation, constraintName);

    private static DbUpdateException CreatePgDbUpdateException(
        string sqlState,
        string constraintName
    ) => new("db update failure", CreatePgException(sqlState, constraintName));

    private static PostgresException CreatePgException(string sqlState, string constraintName) =>
        new(
            messageText: "database error",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: sqlState,
            detail: null,
            hint: null,
            position: 0,
            internalPosition: 0,
            internalQuery: null,
            where: null,
            schemaName: "brew",
            tableName: "domain_operation",
            columnName: null,
            dataTypeName: null,
            constraintName: constraintName,
            file: null,
            line: null,
            routine: null
        );

    private sealed class SpyAutoRecalculator(Exception? exceptionToThrow = null)
        : IBrewActualResultAutoRecalculator
    {
        public int CallCount { get; private set; }

        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            if (exceptionToThrow is not null)
            {
                return Task.FromException<CommandResult<BrewActualResultAutoRecalculationResult>>(
                    exceptionToThrow
                );
            }

            return Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(Receipt: null)
                )
            );
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class SaveConflictTestSession : IUnitOfWorkSession
    {
        private int? failOnFlushNumber;
        private Exception? flushException;
        private int? cancelBeforeFlushNumber;
        private CancellationTokenSource? cancelSource;
        private Exception? commitException;
        private Exception? rollbackException;
        private Exception? disposeTransactionException;

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewPlanIngredientRow> PlanIngredients { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<UsageLedgerAllocationRow> Allocations { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<InventoryItemRow> Packages { get; } = [];
        public List<InventoryTransactionRow> Transactions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<InventoryValuationRow> Valuations { get; } = [];
        public List<IngredientStockPolicyRow> StockPolicies { get; } = [];
        public List<CanonicalIngredientRow> CanonicalIngredients { get; } = [];

        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int DisposeTransactionCount { get; private set; }
        public bool HasQueryFault => false;

        public void FailOnFlush(int flushNumber, Exception exception)
        {
            this.failOnFlushNumber = flushNumber;
            this.flushException = exception;
        }

        public void CancelBeforeFlush(int flushNumber, CancellationTokenSource cts)
        {
            this.cancelBeforeFlushNumber = flushNumber;
            this.cancelSource = cts;
        }

        public void FailOnCommit(Exception exception) => this.commitException = exception;

        public void FailOnRollback(Exception exception) => this.rollbackException = exception;

        public void FailOnDisposeTransaction(Exception exception) =>
            this.disposeTransactionException = exception;

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            object list = typeof(T) switch
            {
                var t when t == typeof(DomainOperationRow) => this.Operations,
                var t when t == typeof(DomainAuditRow) => this.Audits,
                var t when t == typeof(BrewSessionRow) => this.Sessions,
                var t when t == typeof(BrewPlanRow) => this.Plans,
                var t when t == typeof(BrewPlanRevisionRow) => this.PlanRevisions,
                var t when t == typeof(BrewPlanIngredientRow) => this.PlanIngredients,
                var t when t == typeof(BrewIngredientUsageRow) => this.Usages,
                var t when t == typeof(BrewUsageRevisionRow) => this.UsageRevisions,
                var t when t == typeof(UsageLedgerAllocationRow) => this.Allocations,
                var t when t == typeof(BrewEventRow) => this.Events,
                var t when t == typeof(InventoryItemRow) => this.Packages,
                var t when t == typeof(InventoryTransactionRow) => this.Transactions,
                var t when t == typeof(InventoryReservationRow) => this.Reservations,
                var t when t == typeof(InventoryValuationRow) => this.Valuations,
                var t when t == typeof(IngredientStockPolicyRow) => this.StockPolicies,
                var t when t == typeof(CanonicalIngredientRow) => this.CanonicalIngredients,
                _ => Enumerable.Empty<T>(),
            };
            return ((IEnumerable<T>)list).AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class
        {
            switch (entity)
            {
                case DomainOperationRow r:
                    this.Operations.Add(r);
                    break;
                case DomainAuditRow r:
                    this.Audits.Add(r);
                    break;
                case BrewIngredientUsageRow r:
                    this.Usages.Add(r);
                    break;
                case BrewUsageRevisionRow r:
                    this.UsageRevisions.Add(r);
                    break;
                case UsageLedgerAllocationRow r:
                    this.Allocations.Add(r);
                    break;
                case BrewEventRow r:
                    this.Events.Add(r);
                    break;
                case InventoryTransactionRow r:
                    this.Transactions.Add(r);
                    break;
                case InventoryReservationRow r:
                    this.Reservations.Add(r);
                    break;
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<T>(T entity)
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            if (
                this.cancelBeforeFlushNumber == this.FlushCount + 1
                && this.cancelSource is not null
            )
            {
                this.cancelSource.Cancel();
            }

            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            if (this.failOnFlushNumber == this.FlushCount && this.flushException is not null)
            {
                return Task.FromException(this.flushException);
            }

            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            if (this.commitException is not null)
            {
                return Task.FromException(this.commitException);
            }

            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            if (this.rollbackException is not null)
            {
                return Task.FromException(this.rollbackException);
            }

            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            this.DisposeTransactionCount++;
            if (this.disposeTransactionException is not null)
            {
                return Task.FromException(this.disposeTransactionException);
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
