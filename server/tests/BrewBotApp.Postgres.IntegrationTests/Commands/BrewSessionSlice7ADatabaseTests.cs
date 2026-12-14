using System.Text;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class BrewSessionSlice7ADatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Slice7A_full_lifecycle_persists_4_phases_hierarchical_steps_cascades_and_replays_in_postgres()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await SeedPlanWithHierarchyAsync(ownerId, t0);

        Guid sessionId;
        Guid heatStepId;
        Guid restStepId;
        Guid pointPhStepId;
        Guid stirChildStepId;
        Guid sampleGrandchildStepId;
        Guid boilStepId;

        // 1. Same DI scope: shortfall gate (0 writes) -> early Conflict (clean rollback, no UoW poisoning) -> confirmed StartSession (4 phases)
        await using (var scope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var lifecycle =
                scope.ServiceProvider.GetRequiredService<IBrewSessionLifecycleCommands>();

            var unconfirmed = await lifecycle.StartSessionAsync(
                new StartBrewSessionCommand(
                    "pg-start-gate",
                    seeded.PlanId,
                    ExpectedPlanConcurrencyVersion: 1L,
                    ConfirmStartWithShortfalls: false,
                    Name: "PG Pilsner",
                    StartedAt: t0
                )
            );
            Assert.True(unconfirmed.IsSuccess, $"Unexpected error: {unconfirmed.Error}");
            Assert.False(unconfirmed.Value!.Started);
            Assert.True(unconfirmed.Value.RequiresShortfallConfirmation);
            Assert.Equal(1, unconfirmed.Value.Coverage.ShortfallLineCount);

            // Early Conflict inside same EfUnitOfWork scope must use RollbackCleanAsync and NOT poison the scope
            var conflict = await lifecycle.StartSessionAsync(
                new StartBrewSessionCommand(
                    "pg-start-conflict",
                    seeded.PlanId,
                    ExpectedPlanConcurrencyVersion: 999L,
                    ConfirmStartWithShortfalls: true,
                    Name: "PG Pilsner",
                    StartedAt: t0
                )
            );
            Assert.False(conflict.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
            Assert.Equal("ExpectedPlanConcurrencyVersion", conflict.Error.Field);

            var started = await lifecycle.StartSessionAsync(
                new StartBrewSessionCommand(
                    "pg-start-ok",
                    seeded.PlanId,
                    ExpectedPlanConcurrencyVersion: 1L,
                    ConfirmStartWithShortfalls: true,
                    Name: "PG Pilsner",
                    StartedAt: t0,
                    InternalNotes: "Internal note",
                    PublicNotes: "Public note"
                )
            );
            Assert.True(started.IsSuccess, $"Unexpected error: {started.Error}");
            Assert.True(started.Value!.Started);
            Assert.False(started.Value.WasReplayed);
            Assert.Equal(1L, started.Value.SessionConcurrencyVersion);
            Assert.Equal(2L, started.Value.PlanConcurrencyVersion);
            Assert.Equal(6, started.Value.SessionDetails!.ActualSteps.Count);

            sessionId = started.Value.SessionDetails.Metadata.BrewSessionId;
            heatStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "Heat to 72C")
                .StepId;
            restStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "Rest 72C")
                .StepId;
            pointPhStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "pH Check")
                .StepId;
            stirChildStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "Stir")
                .StepId;
            sampleGrandchildStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "Sample")
                .StepId;
            boilStepId = started
                .Value.SessionDetails.ActualSteps.Single(s => s.NameSnapshot == "Boil")
                .StepId;

            // Verify point-offset child did NOT break sequential child estimate (MAJOR-3)
            var pointStep = started.Value.SessionDetails.ActualSteps.Single(s =>
                s.StepId == pointPhStepId
            );
            var stirStep = started.Value.SessionDetails.ActualSteps.Single(s =>
                s.StepId == stirChildStepId
            );
            var sampleStep = started.Value.SessionDetails.ActualSteps.Single(s =>
                s.StepId == sampleGrandchildStepId
            );
            Assert.Equal(t0.AddMinutes(5).AddMinutes(10), pointStep.EstimatedStartAt);
            Assert.Null(pointStep.EstimatedEndAt);
            Assert.Equal(t0.AddMinutes(5), stirStep.EstimatedStartAt);
            Assert.Equal(t0.AddMinutes(10), stirStep.EstimatedEndAt);
            Assert.Equal(t0.AddMinutes(5), sampleStep.EstimatedStartAt);

            // Idempotent replay of StartSession
            var replayedStart = await lifecycle.StartSessionAsync(
                new StartBrewSessionCommand(
                    "pg-start-ok",
                    seeded.PlanId,
                    ExpectedPlanConcurrencyVersion: 1L,
                    ConfirmStartWithShortfalls: true,
                    Name: "PG Pilsner",
                    StartedAt: t0,
                    InternalNotes: "Internal note",
                    PublicNotes: "Public note"
                )
            );
            Assert.True(replayedStart.IsSuccess);
            Assert.True(replayedStart.Value!.WasReplayed);
            Assert.Equal(sessionId, replayedStart.Value.SessionDetails!.Metadata.BrewSessionId);

            // Second start with new idempotency key on already-started plan -> Conflict
            var secondStart = await lifecycle.StartSessionAsync(
                new StartBrewSessionCommand(
                    "pg-start-second",
                    seeded.PlanId,
                    ExpectedPlanConcurrencyVersion: 2L,
                    ConfirmStartWithShortfalls: true
                )
            );
            Assert.False(secondStart.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, secondStart.Error!.Kind);
        }

        // Verify raw PostgreSQL persistence of all 4 phases
        await using (var verifyCtx = this.fixture.CreateRuntimeContext())
        {
            var plan = await verifyCtx
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(p => p.Id == seeded.PlanId);
            Assert.Equal("Started", plan.Status);
            Assert.Equal(seeded.RevisionId, plan.FrozenRevisionId);
            Assert.Equal(2L, plan.ConcurrencyVersion);

            var session = await verifyCtx
                .Set<BrewSessionRow>()
                .AsNoTracking()
                .SingleAsync(s => s.Id == sessionId);
            Assert.Equal("Brewing", session.Status);
            Assert.Equal(1L, session.ConcurrencyVersion);

            var dbSteps = await verifyCtx
                .Set<BrewSessionStepRow>()
                .AsNoTracking()
                .Where(s => s.BrewSessionId == sessionId)
                .ToListAsync();
            Assert.Equal(6, dbSteps.Count);
            Assert.Equal(restStepId, dbSteps.Single(s => s.Id == pointPhStepId).ParentStepId);
            Assert.Equal(restStepId, dbSteps.Single(s => s.Id == stirChildStepId).ParentStepId);
            Assert.Equal(
                stirChildStepId,
                dbSteps.Single(s => s.Id == sampleGrandchildStepId).ParentStepId
            );

            var op = await verifyCtx
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .SingleAsync(o => o.UserId == ownerId && o.IdempotencyKey == "pg-start-ok");
            Assert.Equal("Committed", op.Status);
            Assert.Equal(sessionId, op.TargetSessionId);
            Assert.NotNull(op.CommittedAt);
        }

        // 2. Step lifecycle, Example D, SYS-04 cascade, metadata & replays
        await using (var scope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var stepCmds = scope.ServiceProvider.GetRequiredService<IBrewSessionStepCommands>();
            var lifecycle =
                scope.ServiceProvider.GetRequiredService<IBrewSessionLifecycleCommands>();
            var progressQueries =
                scope.ServiceProvider.GetRequiredService<IBrewSessionProgressQueries>();

            // Start Heat to 72C
            var startedHeat = await stepCmds.StartStepAsync(
                new StartBrewSessionStepCommand(
                    "pg-step-start",
                    sessionId,
                    heatStepId,
                    ExpectedSessionConcurrencyVersion: 1L,
                    ExpectedStepConcurrencyVersion: 1L,
                    OccurredAt: t0
                )
            );
            Assert.True(startedHeat.IsSuccess, $"Unexpected error: {startedHeat.Error}");
            Assert.Equal(2L, startedHeat.Value!.SessionConcurrencyVersion);

            // Check progress while Heat is active
            var prog1 = await progressQueries.GetSessionProgressAsync(
                new BrewSessionProgressQuery(sessionId, AsOf: t0.AddMinutes(2))
            );
            Assert.True(prog1.IsSuccess);
            var activeHeat = Assert.Single(prog1.Value!.CurrentSteps);
            Assert.Equal(heatStepId, activeHeat.StepId);
            Assert.Equal(120L, activeHeat.ElapsedSeconds);
            Assert.Equal(180L, activeHeat.RemainingSeconds);

            // Example D: ReportTemperatureReachedAsync at t0+4m (1m early) with 72.345m & AutoStartNextStep = true
            var reachedAt = t0.AddMinutes(4);
            var tempReached = await stepCmds.ReportTemperatureReachedAsync(
                new ReportBrewTemperatureReachedCommand(
                    "pg-temp-reached",
                    sessionId,
                    heatStepId,
                    ExpectedSessionConcurrencyVersion: 2L,
                    ExpectedStepConcurrencyVersion: 2L,
                    ReachedAt: reachedAt,
                    ReportedTemperatureC: 72.345m,
                    AutoStartNextStep: true
                )
            );
            Assert.True(tempReached.IsSuccess, $"Unexpected error: {tempReached.Error}");
            Assert.Equal(3L, tempReached.Value!.SessionConcurrencyVersion);
            Assert.Equal(restStepId, tempReached.Value.StartedNextStep!.StepId);
            Assert.Equal(t0.AddMinutes(5), tempReached.Value.StartedNextStep.EstimatedStartAt);
            Assert.Equal(reachedAt, tempReached.Value.StartedNextStep.ActualStartAt);
            Assert.Equal(
                reachedAt.AddMinutes(20),
                tempReached.Value.StartedNextStep.EstimatedEndAt
            );
            Assert.Contains("72.345°C", tempReached.Value.Events[0].Description);

            // Replay ReportTemperatureReached
            var tempReplay = await stepCmds.ReportTemperatureReachedAsync(
                new ReportBrewTemperatureReachedCommand(
                    "pg-temp-reached",
                    sessionId,
                    heatStepId,
                    ExpectedSessionConcurrencyVersion: 2L,
                    ExpectedStepConcurrencyVersion: 2L,
                    ReachedAt: reachedAt,
                    ReportedTemperatureC: 72.345m,
                    AutoStartNextStep: true
                )
            );
            Assert.True(tempReplay.IsSuccess);
            Assert.True(tempReplay.Value!.WasReplayed);

            // CorrectStepTimingAsync on active Rest 72C: shift ActualStartAt to t0+2m -> Rest EstEnd t0+22m, Boil EstStart t0+22m
            var corrRes = await stepCmds.CorrectStepTimingAsync(
                new CorrectBrewSessionStepTimingCommand(
                    "pg-correct-timing",
                    sessionId,
                    restStepId,
                    ExpectedSessionConcurrencyVersion: 3L,
                    ExpectedStepConcurrencyVersion: 2L,
                    ActualStartAt: BrewSessionFieldPatch<DateTimeOffset>.Of(t0.AddMinutes(2)),
                    Reason: "Thermometer lag"
                )
            );
            Assert.True(corrRes.IsSuccess, $"Unexpected error: {corrRes.Error}");
            Assert.Equal(4L, corrRes.Value!.SessionConcurrencyVersion);
            Assert.Equal(t0.AddMinutes(22), corrRes.Value.UpdatedStep.EstimatedEndAt);
            Assert.Equal(
                t0.AddMinutes(22),
                corrRes.Value.Steps.Single(s => s.StepId == boilStepId).EstimatedStartAt
            );

            // Complete Rest 72C at t0+25m -> Boil cascades to t0+25m..t0+85m
            var completedRest = await stepCmds.CompleteStepAsync(
                new CompleteBrewSessionStepCommand(
                    "pg-complete-rest",
                    sessionId,
                    restStepId,
                    ExpectedSessionConcurrencyVersion: 4L,
                    ExpectedStepConcurrencyVersion: 3L,
                    OccurredAt: t0.AddMinutes(25),
                    Notes: "Conversion complete"
                )
            );
            Assert.True(completedRest.IsSuccess, $"Unexpected error: {completedRest.Error}");
            Assert.Equal(5L, completedRest.Value!.SessionConcurrencyVersion);
            Assert.Equal(
                t0.AddMinutes(25),
                completedRest.Value.Steps.Single(s => s.StepId == boilStepId).EstimatedStartAt
            );

            // UpdateSessionMetadataAsync + replay
            var metaRes = await lifecycle.UpdateSessionMetadataAsync(
                new UpdateBrewSessionMetadataCommand(
                    "pg-meta-1",
                    sessionId,
                    ExpectedConcurrencyVersion: 5L,
                    Name: BrewSessionFieldPatch<string?>.Of("PG Pilsner Renamed"),
                    PublicNotes: BrewSessionFieldPatch<string?>.Of("Clear wort")
                )
            );
            Assert.True(metaRes.IsSuccess, $"Unexpected error: {metaRes.Error}");
            Assert.Equal(6L, metaRes.Value!.SessionConcurrencyVersion);
            Assert.Equal("PG Pilsner Renamed", metaRes.Value.SessionDetails.Metadata.Name);
            Assert.Equal("Clear wort", metaRes.Value.SessionDetails.PublicNotes);

            var metaReplay = await lifecycle.UpdateSessionMetadataAsync(
                new UpdateBrewSessionMetadataCommand(
                    "pg-meta-1",
                    sessionId,
                    ExpectedConcurrencyVersion: 5L,
                    Name: BrewSessionFieldPatch<string?>.Of("PG Pilsner Renamed"),
                    PublicNotes: BrewSessionFieldPatch<string?>.Of("Clear wort")
                )
            );
            Assert.True(metaReplay.IsSuccess);
            Assert.True(metaReplay.Value!.WasReplayed);
        }
    }

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        Assert.True(Encoding.UTF8.GetByteCount(this.fixture.Lease.DatabaseName) <= 63);
        await using var context = this.fixture.CreateRuntimeContext();
        await using var conn = context.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_database(), current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(this.fixture.Lease.DatabaseName, reader.GetString(0));
        Assert.Equal(this.fixture.Lease.RoleName, reader.GetString(1));
    }

    private async Task<(Guid PlanId, Guid RevisionId)> SeedPlanWithHierarchyAsync(
        Guid ownerId,
        DateTimeOffset now
    )
    {
        var canonicalId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var opId = Guid.NewGuid();

        var heatPlanStepId = Guid.NewGuid();
        var restPlanStepId = Guid.NewGuid();
        var phPlanStepId = Guid.NewGuid();
        var stirPlanStepId = Guid.NewGuid();
        var samplePlanStepId = Guid.NewGuid();
        var boilPlanStepId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Slice 7A Brewer",
                IsAdmin = false,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        context
            .Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = $"malt:pilsner-{canonicalId:N}",
                    Kind = "Malt",
                    Name = $"Pilsner Malt {canonicalId:N}",
                    Aliases = [],
                    IsActive = true,
                    DefaultStockMode = "Tracked",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = opId,
                    UserId = ownerId,
                    Kind = "CreateBrewPlanDraft",
                    IdempotencyKey = $"seed-{opId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Slice 7A Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Slice 7A Recipe v1",
                    SourceKind = "Manual",
                    ProposalOperationId = opId,
                    AcceptedAt = now,
                    CreatedAt = now,
                }
            );
        await using var seedTx = await context.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Slice 7A Recipe",
            Name = "Slice 7A Plan",
            Status = "Planned",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revisionId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.Set<BrewPlanRow>().Add(plan);
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = revisionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = recipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Slice 7A Plan v1",
                    TargetVolumeMl = 25000m,
                    TargetVolumeBasis = "IntoFermenter",
                    OperationId = opId,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();
        await seedTx.CommitAsync();
        context
            .Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Pilsner Malt",
                    Amount = 4000m,
                    Unit = "g",
                    IngredientKind = "Malt",
                    PropertyBasis = "Recipe",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Mash",
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        // Save 3-level plan step hierarchy in topological order (FK parent_step_id is NOT DEFERRABLE)
        context
            .Set<BrewPlanStepRow>()
            .AddRange(
                new BrewPlanStepRow
                {
                    Id = heatPlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    Kind = "Heating",
                    Position = 0,
                    Name = "Heat to 72C",
                    DurationSeconds = 300,
                    TemperatureMinC = 72m,
                    TemperatureMaxC = 72m,
                    CreatedAt = now,
                },
                new BrewPlanStepRow
                {
                    Id = restPlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    Kind = "Timed",
                    Position = 1,
                    Name = "Rest 72C",
                    DurationSeconds = 1200,
                    TemperatureMinC = 72m,
                    TemperatureMaxC = 72m,
                    CreatedAt = now,
                },
                new BrewPlanStepRow
                {
                    Id = boilPlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    Kind = "Timed",
                    Position = 2,
                    Name = "Boil",
                    DurationSeconds = 3600,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanStepRow>()
            .AddRange(
                new BrewPlanStepRow
                {
                    Id = phPlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    ParentStepId = restPlanStepId,
                    Kind = "Measurement",
                    Position = 0,
                    Name = "pH Check",
                    RelativeOffsetSeconds = 600,
                    ExpectedMeasurement = "PH",
                    CreatedAt = now,
                },
                new BrewPlanStepRow
                {
                    Id = stirPlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    ParentStepId = restPlanStepId,
                    Kind = "Action",
                    Position = 1,
                    Name = "Stir",
                    DurationSeconds = 300,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanStepRow>()
            .Add(
                new BrewPlanStepRow
                {
                    Id = samplePlanStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    ParentStepId = stirPlanStepId,
                    Kind = "Measurement",
                    Position = 0,
                    Name = "Sample",
                    DurationSeconds = 60,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        return (planId, revisionId);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
