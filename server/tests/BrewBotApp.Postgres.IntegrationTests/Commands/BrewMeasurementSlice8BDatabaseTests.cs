using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class BrewMeasurementSlice8BDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Slice8B_selection_replace_clear_corrections_dependent_fg_revise_history_and_replay_work_in_postgres()
    {
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionWithRefractometerAsync(ownerId, t0);
        var confirmationContext = new TestPostgresConfirmationContext();

        await using (
            var scope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                canMutateDomain: true,
                confirmationContext
            )
        )
        {
            var measurements = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var selections =
                scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
            var queries = scope.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>();

            // 1. Record FG (6.24 Brix AlcoholPresent) and OG (13.0 Brix BeforeAlcohol)
            var fgRec = await measurements.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8b-rec-fg",
                    seeded.SessionId,
                    1L,
                    new BrewObservationInput(
                        "Density",
                        6.24m,
                        new DateOnly(2026, 12, 13),
                        "Brix",
                        "Refractometer",
                        DeviceId: seeded.RefractometerDeviceId,
                        ObservedTimeZone: "UTC",
                        Stage: "Fermentation",
                        FermentationContext: "AlcoholPresent"
                    )
                )
            );
            Assert.True(fgRec.IsSuccess, $"Unexpected error: {fgRec.Error}");
            var fgMId = fgRec.Value!.MeasurementId;
            var fgR1Id = fgRec.Value.RevisionId!.Value;

            var ogRec = await measurements.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8b-rec-og",
                    seeded.SessionId,
                    2L,
                    new BrewObservationInput(
                        "Density",
                        13.0m,
                        new DateOnly(2026, 12, 13),
                        "Brix",
                        "Refractometer",
                        DeviceId: seeded.RefractometerDeviceId,
                        ObservedTimeZone: "UTC",
                        Stage: "PostBoil",
                        FermentationContext: "BeforeAlcohol"
                    )
                )
            );
            Assert.True(ogRec.IsSuccess, $"Unexpected error: {ogRec.Error}");
            var ogMId = ogRec.Value!.MeasurementId;
            var ogR1Id = ogRec.Value.RevisionId!.Value;

            // 2. Set FG -> Unavailable without OG
            var setFg = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-set-fg",
                    seeded.SessionId,
                    3L,
                    "FG",
                    "Set",
                    fgMId,
                    fgR1Id
                )
            );
            Assert.True(setFg.IsSuccess, $"Unexpected error: {setFg.Error}");
            Assert.Single(setFg.Value!.Corrections);
            Assert.Equal("Unavailable", setFg.Value.Corrections[0].State);

            // 3. Set OG -> computes OG (12.500 Brix) + dependent FG (1.01117 SG)
            var setOg = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-set-og",
                    seeded.SessionId,
                    4L,
                    "OG",
                    "Set",
                    ogMId,
                    ogR1Id
                )
            );
            Assert.True(setOg.IsSuccess, $"Unexpected error: {setOg.Error}");
            Assert.Equal(2, setOg.Value!.Corrections.Count);
            Assert.Contains(
                setOg.Value.Corrections,
                c => c.MeasurementRevisionId == ogR1Id && c.CorrectedValue == 12.500m
            );
            Assert.Contains(
                setOg.Value.Corrections,
                c =>
                    c.MeasurementRevisionId == fgR1Id
                    && c.CorrectedValue == 1.01117m
                    && c.OriginalExtractRevisionId == ogR1Id
            );

            // 4. Revise selected OG (13.0 -> 13.52 Brix) with preview + trusted confirmation -> recomputes OG R2 + dependent FG
            var ogRevObs = new BrewObservationReplacement(
                "Density",
                13.52m,
                new DateOnly(2026, 12, 13),
                "Brix",
                "Refractometer",
                seeded.RefractometerDeviceId,
                "UTC",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                null,
                null
            );
            var revPreview = await measurements.ReviseAsync(
                new ReviseBrewMeasurementCommand(
                    "pg-8b-rev-og",
                    seeded.SessionId,
                    5L,
                    ogMId,
                    ogR1Id,
                    ogRevObs
                )
            );
            Assert.True(revPreview.IsSuccess);
            confirmationContext.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "pg-8b-rev-og",
                seeded.SessionId,
                ogMId,
                revPreview.Value!.Preview!.PreviewHash,
                revPreview.Value.Preview.IssuedAtUtc,
                revPreview.Value.Preview.ExpiresAtUtc,
                t0,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x51, 32).ToArray()
            );
            var revConfirmed = await measurements.ReviseAsync(
                new ReviseBrewMeasurementCommand(
                    "pg-8b-rev-og",
                    seeded.SessionId,
                    5L,
                    ogMId,
                    ogR1Id,
                    ogRevObs,
                    revPreview.Value.Preview.PreviewHash
                )
            );
            confirmationContext.Current = null;
            Assert.True(revConfirmed.IsSuccess, $"Unexpected error: {revConfirmed.Error}");

            // 5. Verify history via read query (all FG corrections preserved)
            var fgDetails = await queries.GetMeasurementAsync(
                new BrewMeasurementDetailsQuery(seeded.SessionId, fgMId)
            );
            Assert.True(fgDetails.IsSuccess);
            var history = fgDetails.Value!.Revisions.Single().Corrections;
            Assert.Equal(3, history.Count);
            Assert.Contains(
                history,
                c => c.OriginalExtractRevisionId == ogR1Id && c.OriginalExtractBrix == 12.5m
            );
            Assert.Contains(
                history,
                c =>
                    c.OriginalExtractRevisionId == revConfirmed.Value!.RevisionId
                    && c.OriginalExtractBrix == 13m
            );

            // 6. Explicit CorrectAsync + Replay
            var corCmd = new CorrectBrewMeasurementCommand(
                "pg-8b-cor-fg",
                seeded.SessionId,
                6L,
                fgMId,
                fgR1Id
            );
            var cor1 = await selections.CorrectAsync(corCmd);
            Assert.True(cor1.IsSuccess, $"Unexpected error: {cor1.Error}");
            var corReplay = await selections.CorrectAsync(corCmd);
            Assert.True(corReplay.IsSuccess);
            Assert.True(corReplay.Value!.WasReplayed);

            // 7. Record OG2, replace OG -> OG2 with preview + trusted confirmation, then Clear OG
            var og2Rec = await measurements.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8b-rec-og2",
                    seeded.SessionId,
                    7L,
                    new BrewObservationInput(
                        "Density",
                        14.04m,
                        new DateOnly(2026, 12, 13),
                        "Brix",
                        "Refractometer",
                        DeviceId: seeded.RefractometerDeviceId,
                        ObservedTimeZone: "UTC",
                        Stage: "PostBoil",
                        FermentationContext: "BeforeAlcohol"
                    )
                )
            );
            Assert.True(og2Rec.IsSuccess);
            var og2MId = og2Rec.Value!.MeasurementId;
            var og2R1Id = og2Rec.Value.RevisionId!.Value;

            var repPreview = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-rep-og",
                    seeded.SessionId,
                    8L,
                    "OG",
                    "Set",
                    og2MId,
                    og2R1Id
                )
            );
            Assert.True(repPreview.IsSuccess);
            Assert.False(repPreview.Value!.Committed);
            confirmationContext.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementSelectionChange",
                "pg-8b-rep-og",
                seeded.SessionId,
                og2MId,
                repPreview.Value.Preview!.PreviewHash,
                repPreview.Value.Preview.IssuedAtUtc,
                repPreview.Value.Preview.ExpiresAtUtc,
                t0,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x52, 32).ToArray()
            );
            var repConfirmed = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-rep-og",
                    seeded.SessionId,
                    8L,
                    "OG",
                    "Set",
                    og2MId,
                    og2R1Id,
                    repPreview.Value.Preview.PreviewHash
                )
            );
            confirmationContext.Current = null;
            Assert.True(repConfirmed.IsSuccess, $"Unexpected error: {repConfirmed.Error}");
            Assert.Equal(2, repConfirmed.Value!.Corrections.Count);

            var clearPreview = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-clr-og",
                    seeded.SessionId,
                    9L,
                    "OG",
                    "Clear",
                    og2MId,
                    og2R1Id
                )
            );
            Assert.True(clearPreview.IsSuccess);
            confirmationContext.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementSelectionChange",
                "pg-8b-clr-og",
                seeded.SessionId,
                og2MId,
                clearPreview.Value!.Preview!.PreviewHash,
                clearPreview.Value.Preview.IssuedAtUtc,
                clearPreview.Value.Preview.ExpiresAtUtc,
                t0,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x53, 32).ToArray()
            );
            var clearConfirmed = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-clr-og",
                    seeded.SessionId,
                    9L,
                    "OG",
                    "Clear",
                    og2MId,
                    og2R1Id,
                    clearPreview.Value.Preview.PreviewHash
                )
            );
            confirmationContext.Current = null;
            Assert.True(clearConfirmed.IsSuccess, $"Unexpected error: {clearConfirmed.Error}");
            Assert.Single(clearConfirmed.Value!.Corrections);
            Assert.Equal("Unavailable", clearConfirmed.Value.Corrections[0].State);

            // 8. Cross-owner isolation using REAL seeded MeasurementId and RevisionId
            await using (
                var otherScope = this.fixture.CreateCommandTestSession(otherOwnerId, clock)
            )
            {
                var otherSel =
                    otherScope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
                var denied = await otherSel.CorrectAsync(
                    new CorrectBrewMeasurementCommand(
                        "pg-8b-cross",
                        seeded.SessionId,
                        10L,
                        fgMId,
                        fgR1Id
                    )
                );
                Assert.False(denied.IsSuccess);
                Assert.Equal(CommandFailureKind.NotFound, denied.Error?.Kind);
            }

            // 9. Concurrent racing Set on free role OG -> exactly one wins, one conflicts
            using var raceBarrier = new Barrier(2);
            var raceTaskA = Task.Run(async () =>
            {
                await using var s = this.fixture.CreateCommandTestSession(ownerId, clock);
                var sel = s.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
                Assert.True(raceBarrier.SignalAndWait(TimeSpan.FromSeconds(10)));
                return await sel.ChangeSelectionAsync(
                    new ChangeBrewMeasurementSelectionCommand(
                        "pg-8b-race-a",
                        seeded.SessionId,
                        10L,
                        "OG",
                        "Set",
                        ogMId,
                        revConfirmed.Value!.RevisionId!.Value
                    )
                );
            });
            var raceTaskB = Task.Run(async () =>
            {
                await using var s = this.fixture.CreateCommandTestSession(ownerId, clock);
                var sel = s.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
                Assert.True(raceBarrier.SignalAndWait(TimeSpan.FromSeconds(10)));
                return await sel.ChangeSelectionAsync(
                    new ChangeBrewMeasurementSelectionCommand(
                        "pg-8b-race-b",
                        seeded.SessionId,
                        10L,
                        "OG",
                        "Set",
                        og2MId,
                        og2R1Id
                    )
                );
            });
            var raceResults = await Task.WhenAll(raceTaskA, raceTaskB);
            Assert.Single(raceResults, r => r.IsSuccess);
            Assert.Single(
                raceResults,
                r => !r.IsSuccess && r.Error?.Kind == CommandFailureKind.Conflict
            );

            // 10. Atomicity/rollback check via fresh DbContext after failed save
            var rollbackInterceptor = new FailOnSaveInterceptor();
            await using (
                var failScope = this.fixture.CreateCommandTestSession(
                    ownerId,
                    clock,
                    canMutateDomain: true,
                    confirmationContext: null,
                    rollbackInterceptor
                )
            )
            {
                var failSel =
                    failScope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
                var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    failSel.CorrectAsync(
                        new CorrectBrewMeasurementCommand(
                            "pg-8b-rollback",
                            seeded.SessionId,
                            11L,
                            fgMId,
                            fgR1Id
                        )
                    )
                );
                Assert.Equal("Simulated 8B rollback failure.", failure.Message);
            }

            await using var verifyDb = this.fixture.CreateRuntimeContext();
            Assert.Equal(
                11L,
                await verifyDb
                    .Set<BrewSessionRow>()
                    .Where(s => s.Id == seeded.SessionId && s.UserId == ownerId)
                    .Select(s => s.ConcurrencyVersion)
                    .SingleAsync()
            );
            // FG corrections from Set FG, Set OG, Revise OG, Correct, replace, clear and the race winner.
            Assert.Equal(
                7,
                await verifyDb
                    .Set<MeasurementCorrectionRow>()
                    .CountAsync(c =>
                        c.UserId == ownerId
                        && c.BrewSessionId == seeded.SessionId
                        && c.MeasurementRevisionId == fgR1Id
                    )
            );
            Assert.False(
                await verifyDb
                    .Set<DomainOperationRow>()
                    .AsNoTracking()
                    .AnyAsync(o => o.UserId == ownerId && o.IdempotencyKey == "pg-8b-rollback")
            );
        }
    }

    private async Task<Seeded8BContext> SeedSessionWithRefractometerAsync(
        Guid ownerId,
        DateTimeOffset t0
    )
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var opId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var equipId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();

        db.Set<AppUserRow>()
            .Add(
                new AppUserRow
                {
                    Id = ownerId,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = opId,
                    UserId = ownerId,
                    Kind = "TestSeed",
                    IdempotencyKey = $"seed-8b-{opId:N}",
                    RequestHash = new string('b', 64),
                    Status = "Committed",
                    CommittedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Slice 8B Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Slice 8B Recipe",
                    SourceKind = "Dialogue",
                    ProposalOperationId = opId,
                    AcceptedAt = t0,
                    CreatedAt = t0,
                }
            );

        await using var seedTx = await db.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Slice 8B Recipe",
            Name = "Slice 8B Plan",
            Status = "Draft",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = planRevisionId,
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 1L,
        };
        db.Set<BrewPlanRow>().Add(plan);
        await db.SaveChangesAsync();

        db.Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = planRevisionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = recipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Slice 8B Plan",
                    TargetVolumeMl = 20000m,
                    TargetVolumeBasis = "IntoFermenter",
                    OperationId = opId,
                    CreatedAt = t0,
                }
            );
        await db.SaveChangesAsync();

        plan.FrozenRevisionId = planRevisionId;
        plan.FrozenAt = t0;
        plan.Status = "Started";
        await db.SaveChangesAsync();
        await seedTx.CommitAsync();

        db.Set<BrewSessionRow>()
            .Add(
                new BrewSessionRow
                {
                    Id = sessionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    Status = "Fermenting",
                    StartedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<EquipmentRow>()
            .Add(
                new EquipmentRow
                {
                    Id = equipId,
                    UserId = ownerId,
                    Kind = "MeasuringDevice",
                    Name = "ATC Refractometer",
                    OperationalStatus = "Serviceable",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<MeasurementDeviceRow>()
            .Add(
                new MeasurementDeviceRow
                {
                    Id = deviceId,
                    UserId = ownerId,
                    EquipmentId = equipId,
                    Kind = "Refractometer",
                    WortCorrectionFactor = 1.04m,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        await db.SaveChangesAsync();

        return new Seeded8BContext(sessionId, deviceId);
    }

    [Fact]
    public async Task Two_scopes_sharing_session_refresh_stale_identity_map_without_clearing_scope_A_tracker()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionWithRefractometerAsync(ownerId, t0);
        var confirmA = new TestPostgresConfirmationContext();
        var confirmB = new TestPostgresConfirmationContext();

        await using var scopeA = this.fixture.CreateCommandTestSession(
            ownerId,
            clock,
            canMutateDomain: true,
            confirmA
        );
        await using var scopeB = this.fixture.CreateCommandTestSession(
            ownerId,
            clock,
            canMutateDomain: true,
            confirmB
        );

        var measA = scopeA.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
        var selA = scopeA.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();
        var selB = scopeB.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();

        var rec1 = await measA.RecordAsync(
            new RecordBrewMeasurementCommand(
                "pg-2scope-m1",
                seeded.SessionId,
                1L,
                new BrewObservationInput(
                    "Density",
                    13.0m,
                    new DateOnly(2026, 12, 20),
                    "Brix",
                    "Refractometer",
                    DeviceId: seeded.RefractometerDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            )
        );
        Assert.True(rec1.IsSuccess, $"rec1 failed: {rec1.Error}");

        var rec2 = await measA.RecordAsync(
            new RecordBrewMeasurementCommand(
                "pg-2scope-m2",
                seeded.SessionId,
                2L,
                new BrewObservationInput(
                    "Density",
                    13.2m,
                    new DateOnly(2026, 12, 20),
                    "Brix",
                    "Refractometer",
                    DeviceId: seeded.RefractometerDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            )
        );
        Assert.True(rec2.IsSuccess, $"rec2 failed: {rec2.Error}");

        var rec3 = await measA.RecordAsync(
            new RecordBrewMeasurementCommand(
                "pg-2scope-m3",
                seeded.SessionId,
                3L,
                new BrewObservationInput(
                    "Density",
                    13.4m,
                    new DateOnly(2026, 12, 20),
                    "Brix",
                    "Refractometer",
                    DeviceId: seeded.RefractometerDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            )
        );
        Assert.True(rec3.IsSuccess, $"rec3 failed: {rec3.Error}");

        // Initial OG = m1 (v4 -> v5)
        var initOg = await selA.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-og1",
                seeded.SessionId,
                4L,
                "OG",
                "Set",
                rec1.Value!.MeasurementId,
                rec1.Value.RevisionId!.Value
            )
        );
        Assert.True(initOg.IsSuccess, $"initOg failed: {initOg.Error}");

        // Scope A previews replacing OG with m3 (tracks session v5 & selection OG=m1 in scope A)
        var previewA1 = await selA.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-a-prev1",
                seeded.SessionId,
                5L,
                "OG",
                "Set",
                rec3.Value!.MeasurementId,
                rec3.Value.RevisionId!.Value
            )
        );
        Assert.True(previewA1.IsSuccess, $"previewA1 failed: {previewA1.Error}");
        Assert.False(previewA1.Value!.Committed);
        Assert.Equal(rec1.Value.MeasurementId, previewA1.Value.PreviousSelection!.MeasurementId);

        // Scope B replaces OG with m2 (v5 -> v6)
        var previewB = await selB.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-b-og2",
                seeded.SessionId,
                5L,
                "OG",
                "Set",
                rec2.Value!.MeasurementId,
                rec2.Value.RevisionId!.Value
            )
        );
        Assert.True(previewB.IsSuccess, $"previewB failed: {previewB.Error}");
        confirmB.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "pg-2scope-b-og2",
            seeded.SessionId,
            rec2.Value.MeasurementId,
            previewB.Value!.Preview!.PreviewHash,
            previewB.Value.Preview.IssuedAtUtc,
            previewB.Value.Preview.ExpiresAtUtc,
            t0,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0xB2, 32).ToArray()
        );
        var commitB = await selB.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-b-og2",
                seeded.SessionId,
                5L,
                "OG",
                "Set",
                rec2.Value.MeasurementId,
                rec2.Value.RevisionId.Value,
                previewB.Value.Preview.PreviewHash
            )
        );
        Assert.True(commitB.IsSuccess, $"commitB failed: {commitB.Error}");
        Assert.Equal(6L, commitB.Value!.SessionConcurrencyVersion);

        long persistedOgVersionAfterB;
        await using (var verifyAfterB = this.fixture.CreateRuntimeContext())
        {
            var persistedOgAfterB = await verifyAfterB
                .Set<BrewMeasurementSelectionRow>()
                .AsNoTracking()
                .Where(s =>
                    s.UserId == ownerId && s.BrewSessionId == seeded.SessionId && s.Role == "OG"
                )
                .Select(s => new { s.MeasurementId, s.ConcurrencyVersion })
                .SingleAsync();
            Assert.Equal(rec2.Value.MeasurementId, persistedOgAfterB.MeasurementId);
            persistedOgVersionAfterB = persistedOgAfterB.ConcurrencyVersion;
        }

        // Without clearing scope A's ChangeTracker: stale version 5 -> Conflict
        var staleA = await selA.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-a-stale",
                seeded.SessionId,
                5L,
                "OG",
                "Set",
                rec3.Value.MeasurementId,
                rec3.Value.RevisionId.Value
            )
        );
        Assert.False(staleA.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleA.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleA.Error.Field);

        // Without clearing scope A's ChangeTracker: fresh version 6 -> sees Scope B's m2 and commits 6 -> 7
        var previewA2 = await selA.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-a-og3",
                seeded.SessionId,
                6L,
                "OG",
                "Set",
                rec3.Value.MeasurementId,
                rec3.Value.RevisionId.Value
            )
        );
        Assert.True(previewA2.IsSuccess, $"previewA2 failed: {previewA2.Error}");
        Assert.Equal(rec2.Value.MeasurementId, previewA2.Value!.PreviousSelection!.MeasurementId);

        confirmA.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "pg-2scope-a-og3",
            seeded.SessionId,
            rec3.Value.MeasurementId,
            previewA2.Value.Preview!.PreviewHash,
            previewA2.Value.Preview.IssuedAtUtc,
            previewA2.Value.Preview.ExpiresAtUtc,
            t0,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0xA3, 32).ToArray()
        );
        var commitA = await selA.ChangeSelectionAsync(
            new ChangeBrewMeasurementSelectionCommand(
                "pg-2scope-a-og3",
                seeded.SessionId,
                6L,
                "OG",
                "Set",
                rec3.Value.MeasurementId,
                rec3.Value.RevisionId.Value,
                previewA2.Value.Preview.PreviewHash
            )
        );
        Assert.True(commitA.IsSuccess, $"commitA failed: {commitA.Error}");
        Assert.True(commitA.Value!.Committed);
        Assert.Equal(7L, commitA.Value.SessionConcurrencyVersion);

        await using var verifyAfterA = this.fixture.CreateRuntimeContext();
        var persistedSessionVersion = await verifyAfterA
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == seeded.SessionId)
            .Select(s => s.ConcurrencyVersion)
            .SingleAsync();
        Assert.Equal(7L, persistedSessionVersion);

        var persistedOgAfterA = await verifyAfterA
            .Set<BrewMeasurementSelectionRow>()
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId && s.BrewSessionId == seeded.SessionId && s.Role == "OG"
            )
            .Select(s => new { s.MeasurementId, s.ConcurrencyVersion })
            .SingleAsync();
        Assert.Equal(rec3.Value.MeasurementId, persistedOgAfterA.MeasurementId);
        Assert.Equal(persistedOgVersionAfterB + 1L, persistedOgAfterA.ConcurrencyVersion);
    }

    [Fact]
    public async Task Slice8B_owned_hydrometer_persists_calibration_snapshot_and_calculated_correction_while_deviceless_hydrometer_is_unavailable()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionWithRefractometerAsync(ownerId, t0);

        var hydrometerEquipId = Guid.NewGuid();
        var hydrometerDeviceId = Guid.NewGuid();
        const string hydrometerName = "Owned 20C Hydrometer";

        await using (var seedDb = this.fixture.CreateRuntimeContext())
        {
            seedDb
                .Set<EquipmentRow>()
                .Add(
                    new EquipmentRow
                    {
                        Id = hydrometerEquipId,
                        UserId = ownerId,
                        Kind = "MeasuringDevice",
                        Name = hydrometerName,
                        OperationalStatus = "Serviceable",
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
            seedDb
                .Set<MeasurementDeviceRow>()
                .Add(
                    new MeasurementDeviceRow
                    {
                        Id = hydrometerDeviceId,
                        UserId = ownerId,
                        EquipmentId = hydrometerEquipId,
                        Kind = "Hydrometer",
                        CalibrationTemperatureC = 20m,
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
            await seedDb.SaveChangesAsync();
        }

        Guid ownedMeasurementId;
        Guid ownedRevisionId;
        Guid devicelessMeasurementId;
        Guid devicelessRevisionId;

        await using (
            var scope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                canMutateDomain: true,
                new TestPostgresConfirmationContext()
            )
        )
        {
            var measurements = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var selections =
                scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>();

            // 1. Owned 20 C hydrometer write -> select OG -> Calculated hydrometer_temp_lyons
            var recOwned = await measurements.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8b-hydro-owned-rec",
                    seeded.SessionId,
                    1L,
                    new BrewObservationInput(
                        "Density",
                        1.050m,
                        new DateOnly(2026, 12, 13),
                        RawUnit: "SG",
                        Method: "Hydrometer",
                        DeviceId: hydrometerDeviceId,
                        ObservedTimeZone: "UTC",
                        Stage: "PostBoil",
                        FermentationContext: "BeforeAlcohol",
                        TemperatureC: 20m
                    )
                )
            );
            Assert.True(recOwned.IsSuccess, $"Unexpected error: {recOwned.Error}");
            ownedMeasurementId = recOwned.Value!.MeasurementId;
            ownedRevisionId = recOwned.Value.RevisionId!.Value;

            var setOwned = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-hydro-owned-sel",
                    seeded.SessionId,
                    2L,
                    "OG",
                    "Set",
                    ownedMeasurementId,
                    ownedRevisionId
                )
            );
            Assert.True(setOwned.IsSuccess, $"Unexpected error: {setOwned.Error}");
            var ownedCorrResult = Assert.Single(setOwned.Value!.Corrections);
            Assert.Equal("Calculated", ownedCorrResult.State);
            Assert.Equal("hydrometer_temp_lyons", ownedCorrResult.FormulaKey);
            Assert.Equal(1.05000m, ownedCorrResult.CorrectedValue);
            Assert.Equal("SG", ownedCorrResult.CorrectedUnit);

            // 2. Contrast: same reading with explicit Hydrometer and no device -> null calibration & Unavailable
            var recDeviceless = await measurements.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8b-hydro-nodev-rec",
                    seeded.SessionId,
                    3L,
                    new BrewObservationInput(
                        "Density",
                        1.050m,
                        new DateOnly(2026, 12, 13),
                        RawUnit: "SG",
                        Method: "Hydrometer",
                        DeviceId: null,
                        ObservedTimeZone: "UTC",
                        Stage: "PreBoil",
                        FermentationContext: "BeforeAlcohol",
                        TemperatureC: 20m
                    )
                )
            );
            Assert.True(recDeviceless.IsSuccess, $"Unexpected error: {recDeviceless.Error}");
            devicelessMeasurementId = recDeviceless.Value!.MeasurementId;
            devicelessRevisionId = recDeviceless.Value.RevisionId!.Value;

            var setDeviceless = await selections.ChangeSelectionAsync(
                new ChangeBrewMeasurementSelectionCommand(
                    "pg-8b-hydro-nodev-sel",
                    seeded.SessionId,
                    4L,
                    "PreBoilGravity",
                    "Set",
                    devicelessMeasurementId,
                    devicelessRevisionId
                )
            );
            Assert.True(setDeviceless.IsSuccess, $"Unexpected error: {setDeviceless.Error}");
            var devicelessCorrResult = Assert.Single(setDeviceless.Value!.Corrections);
            Assert.Equal("Unavailable", devicelessCorrResult.State);
            Assert.Equal("MissingCalibrationTemperature", devicelessCorrResult.UnavailableReason);
        }

        // Verify persisted revision snapshots and corrections from a fresh DbContext
        await using var verifyDb = this.fixture.CreateRuntimeContext();

        var ownedRev = await verifyDb
            .Set<MeasurementRevisionRow>()
            .AsNoTracking()
            .SingleAsync(r => r.UserId == ownerId && r.Id == ownedRevisionId);
        Assert.Equal(hydrometerDeviceId, ownedRev.DeviceId);
        Assert.Equal(hydrometerName, ownedRev.DeviceNameSnapshot);
        Assert.Equal("Hydrometer", ownedRev.Method);
        Assert.Equal(20m, ownedRev.TemperatureC);
        Assert.Equal(20m, ownedRev.CalibrationTemperatureC);

        var ownedCorr = await verifyDb
            .Set<MeasurementCorrectionRow>()
            .AsNoTracking()
            .SingleAsync(c => c.UserId == ownerId && c.MeasurementRevisionId == ownedRevisionId);
        Assert.Equal("Calculated", ownedCorr.State);
        Assert.Equal("hydrometer_temp_lyons", ownedCorr.FormulaKey);
        Assert.Equal("1.0.0", ownedCorr.FormulaVersion);
        Assert.Equal(1.05000m, ownedCorr.CorrectedValue);
        Assert.Equal("SG", ownedCorr.CorrectedUnit);
        Assert.Null(ownedCorr.UnavailableReason);

        var devicelessRev = await verifyDb
            .Set<MeasurementRevisionRow>()
            .AsNoTracking()
            .SingleAsync(r => r.UserId == ownerId && r.Id == devicelessRevisionId);
        Assert.Null(devicelessRev.DeviceId);
        Assert.Null(devicelessRev.DeviceNameSnapshot);
        Assert.Equal("Hydrometer", devicelessRev.Method);
        Assert.Equal(20m, devicelessRev.TemperatureC);
        Assert.Null(devicelessRev.CalibrationTemperatureC);

        var devicelessCorr = await verifyDb
            .Set<MeasurementCorrectionRow>()
            .AsNoTracking()
            .SingleAsync(c =>
                c.UserId == ownerId && c.MeasurementRevisionId == devicelessRevisionId
            );
        Assert.Equal("Unavailable", devicelessCorr.State);
        Assert.Equal("hydrometer_temp_lyons", devicelessCorr.FormulaKey);
        Assert.Equal("1.0.0", devicelessCorr.FormulaVersion);
        Assert.Null(devicelessCorr.CorrectedValue);
        Assert.Null(devicelessCorr.CorrectedUnit);
        Assert.Equal("MissingCalibrationTemperature", devicelessCorr.UnavailableReason);
    }

    private sealed class FailOnSaveInterceptor
        : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Simulated 8B rollback failure.");
    }

    private sealed class TestPostgresConfirmationContext : IBrewMeasurementConfirmationContext
    {
        public BrewMeasurementConfirmation? Current { get; set; }
    }

    private sealed record Seeded8BContext(Guid SessionId, Guid RefractometerDeviceId);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
