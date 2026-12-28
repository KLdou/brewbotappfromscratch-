using System.Buffers.Binary;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Account.Commands;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class BrewMeasurementSlice8ADatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Slice8A_record_list_detail_revise_preview_confirm_history_and_replay_work_in_postgres()
    {
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAsync(ownerId, t0);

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
            var commands = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var queries = scope.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>();

            // 1. Record observation (two-phase FK on brew_measurement.current_revision_id)
            var recordCmd = new RecordBrewMeasurementCommand(
                "pg-8a-rec-1",
                seeded.SessionId,
                1L,
                new BrewObservationInput(
                    "Density",
                    1.052m,
                    new DateOnly(2026, 12, 13),
                    "SG",
                    "Hydrometer",
                    DeviceId: seeded.HydrometerDeviceId,
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol",
                    Notes: "Initial post-boil reading"
                )
            );
            var rec = await commands.RecordAsync(recordCmd);
            Assert.True(rec.IsSuccess, $"Unexpected error: {rec.Error}");
            Assert.True(rec.Value!.Committed);
            Assert.Equal(2L, rec.Value.SessionConcurrencyVersion);
            Assert.Equal(1, rec.Value.RevisionNumber);
            var measurementId = rec.Value.MeasurementId;
            var rev1Id = rec.Value.RevisionId!.Value;

            // Verify persisted anchor version = 1 and session version = 2
            await using (var verifyDb = this.fixture.CreateRuntimeContext())
            {
                var anchor = await verifyDb
                    .Set<BrewMeasurementRow>()
                    .AsNoTracking()
                    .SingleAsync(m => m.UserId == ownerId && m.Id == measurementId);
                Assert.Equal(1L, anchor.ConcurrencyVersion);
                Assert.Equal(rev1Id, anchor.CurrentRevisionId);

                var sess = await verifyDb
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(s => s.UserId == ownerId && s.Id == seeded.SessionId);
                Assert.Equal(2L, sess.ConcurrencyVersion);
            }

            // 2. Verify via existing MES-08 list and detail queries
            var list = await queries.ListMeasurementsAsync(
                new BrewMeasurementListQuery(seeded.SessionId)
            );
            Assert.True(list.IsSuccess);
            Assert.Single(list.Value!.Items);
            Assert.Equal(measurementId, list.Value.Items[0].MeasurementId);

            var detail1 = await queries.GetMeasurementAsync(
                new BrewMeasurementDetailsQuery(seeded.SessionId, measurementId)
            );
            Assert.True(detail1.IsSuccess);
            Assert.Equal(rev1Id, detail1.Value!.CurrentRevisionId);
            Assert.Single(detail1.Value.Revisions);

            // 3. Seed OG selection on measurement so revise requires preview + confirmation
            await using (var db = this.fixture.CreateRuntimeContext())
            {
                db.Set<BrewMeasurementSelectionRow>()
                    .Add(
                        new BrewMeasurementSelectionRow
                        {
                            Id = Guid.NewGuid(),
                            UserId = ownerId,
                            BrewSessionId = seeded.SessionId,
                            Role = "OG",
                            MeasurementId = measurementId,
                            OperationId = rec.Value.OperationId!.Value,
                            CreatedAt = t0,
                            UpdatedAt = t0,
                            ConcurrencyVersion = 1L,
                        }
                    );
                await db.SaveChangesAsync();
            }

            // 4. Preview revise (clean rollback, zero new rows)
            var reviseObs = new BrewObservationReplacement(
                "Density",
                1.050m,
                new DateOnly(2026, 12, 13),
                "SG",
                "Hydrometer",
                seeded.HydrometerDeviceId,
                "Europe/Minsk",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                null,
                "Corrected post-boil reading"
            );
            var preview = await commands.ReviseAsync(
                new ReviseBrewMeasurementCommand(
                    "pg-8a-rev-1",
                    seeded.SessionId,
                    2L,
                    measurementId,
                    rev1Id,
                    reviseObs
                )
            );
            Assert.True(preview.IsSuccess, $"Unexpected error: {preview.Error}");
            Assert.False(preview.Value!.Committed);
            Assert.NotNull(preview.Value.Preview);
            Assert.Equal(["OG"], preview.Value.Preview!.AffectedRoles);

            // 5. Confirm revise with trusted confirmation evidence -> R2 committed, R1 preserved in history, role retained, anchor version = 2, session version = 3
            var confirmDigest = Enumerable.Repeat((byte)0x3C, 32).ToArray();
            confirmationContext.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "pg-8a-rev-1",
                seeded.SessionId,
                measurementId,
                preview.Value.Preview.PreviewHash,
                preview.Value.Preview.IssuedAtUtc,
                preview.Value.Preview.ExpiresAtUtc,
                t0,
                SourceMessageId: null,
                CallbackDigest: confirmDigest
            );
            var confirmCmd = new ReviseBrewMeasurementCommand(
                "pg-8a-rev-1",
                seeded.SessionId,
                2L,
                measurementId,
                rev1Id,
                reviseObs,
                preview.Value.Preview.PreviewHash
            );
            var confirmed = await commands.ReviseAsync(confirmCmd);
            confirmationContext.Current = null;
            Assert.True(confirmed.IsSuccess, $"Unexpected error: {confirmed.Error}");
            Assert.True(confirmed.Value!.Committed);
            Assert.Equal(3L, confirmed.Value.SessionConcurrencyVersion);
            Assert.Equal(2, confirmed.Value.RevisionNumber);

            await using (var verifyDb = this.fixture.CreateRuntimeContext())
            {
                var anchor = await verifyDb
                    .Set<BrewMeasurementRow>()
                    .AsNoTracking()
                    .SingleAsync(m => m.UserId == ownerId && m.Id == measurementId);
                Assert.Equal(2L, anchor.ConcurrencyVersion);
                Assert.Equal(confirmed.Value.RevisionId, anchor.CurrentRevisionId);

                var sess = await verifyDb
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(s => s.UserId == ownerId && s.Id == seeded.SessionId);
                Assert.Equal(3L, sess.ConcurrencyVersion);

                var revOp = await verifyDb
                    .Set<DomainOperationRow>()
                    .AsNoTracking()
                    .SingleAsync(o =>
                        o.UserId == ownerId && o.Id == confirmed.Value.OperationId!.Value
                    );
                Assert.Equal(t0, revOp.ConfirmedAt);
                Assert.Equal(preview.Value.Preview.PreviewHash, revOp.ConfirmedPreviewHash);
                Assert.Null(revOp.ConfirmationSourceMessageId);
                Assert.Equal(confirmDigest, revOp.ConfirmationCallbackDigest);
            }

            var detail2 = await queries.GetMeasurementAsync(
                new BrewMeasurementDetailsQuery(seeded.SessionId, measurementId)
            );
            Assert.True(detail2.IsSuccess);
            Assert.Equal(confirmed.Value.RevisionId, detail2.Value!.CurrentRevisionId);
            Assert.Equal(2, detail2.Value.Revisions.Count);
            Assert.Equal(1.052m, detail2.Value.Revisions[0].RawValue);
            Assert.Equal(1.050m, detail2.Value.Revisions[1].RawValue);
            Assert.Single(detail2.Value.Selections);
            Assert.Equal("OG", detail2.Value.Selections[0].Role);

            // 6. Exact confirmed replay returns WasReplayed=true without mutating versions or counts
            var replay = await commands.ReviseAsync(confirmCmd);
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(confirmed.Value.RevisionId, replay.Value.RevisionId);
            Assert.Equal(3L, replay.Value.SessionConcurrencyVersion);

            await using (var verifyDb = this.fixture.CreateRuntimeContext())
            {
                var revCount = await verifyDb
                    .Set<MeasurementRevisionRow>()
                    .AsNoTracking()
                    .CountAsync(r => r.UserId == ownerId && r.MeasurementId == measurementId);
                Assert.Equal(2, revCount);

                var sess = await verifyDb
                    .Set<BrewSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(s => s.UserId == ownerId && s.Id == seeded.SessionId);
                Assert.Equal(3L, sess.ConcurrencyVersion);
            }
        }

        // 7. Cross-owner isolation
        await using (var otherScope = this.fixture.CreateCommandTestSession(otherOwnerId, clock))
        {
            var otherCommands =
                otherScope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var crossOwner = await otherCommands.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8a-cross-owner",
                    seeded.SessionId,
                    3L,
                    new BrewObservationInput(
                        "Density",
                        1.020m,
                        new DateOnly(2026, 12, 14),
                        "SG",
                        "Hydrometer",
                        ObservedTimeZone: "UTC"
                    )
                )
            );
            Assert.False(crossOwner.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, crossOwner.Error?.Kind);
        }

        // 8. Concurrent racing mutations on same session version -> exactly one wins, one conflicts
        var obsA = new BrewObservationInput(
            "Temperature",
            20m,
            new DateOnly(2026, 12, 14),
            "C",
            "Thermometer",
            ObservedTimeZone: "UTC"
        );
        var obsB = obsA with { RawValue = 21m };

        var taskA = Task.Run(async () =>
        {
            await using var s = this.fixture.CreateCommandTestSession(ownerId, clock);
            var cmds = s.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            return await cmds.RecordAsync(
                new RecordBrewMeasurementCommand("pg-8a-race-a", seeded.SessionId, 3L, obsA)
            );
        });
        var taskB = Task.Run(async () =>
        {
            await using var s = this.fixture.CreateCommandTestSession(ownerId, clock);
            var cmds = s.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            return await cmds.RecordAsync(
                new RecordBrewMeasurementCommand("pg-8a-race-b", seeded.SessionId, 3L, obsB)
            );
        });

        var results = await Task.WhenAll(taskA, taskB);
        Assert.Single(results, r => r.IsSuccess);
        Assert.Single(results, r => !r.IsSuccess && r.Error?.Kind == CommandFailureKind.Conflict);
    }

    [Fact]
    public async Task Slice8A_phase2_failure_rolls_back_entire_two_phase_transaction_without_partial_rows()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAsync(ownerId, t0);
        var failPhase2Interceptor = new FailOnMeasurementCurrentRevisionUpdateInterceptor();

        await using (
            var scope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                canMutateDomain: true,
                confirmationContext: null,
                failPhase2Interceptor
            )
        )
        {
            var commands = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();

            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                commands.RecordAsync(
                    new RecordBrewMeasurementCommand(
                        "pg-8a-phase2-rollback",
                        seeded.SessionId,
                        1L,
                        new BrewObservationInput(
                            "Density",
                            1.050m,
                            new DateOnly(2026, 12, 14),
                            "SG",
                            "Hydrometer",
                            ObservedTimeZone: "UTC"
                        )
                    )
                )
            );
            Assert.Same(failPhase2Interceptor.Failure, failure);
        }

        // Verify from a fresh runtime context that ZERO rows from the failed command were persisted
        await using var verifyDb = this.fixture.CreateRuntimeContext();
        Assert.False(
            await verifyDb
                .Set<DomainOperationRow>()
                .AsNoTracking()
                .AnyAsync(o => o.UserId == ownerId && o.IdempotencyKey == "pg-8a-phase2-rollback")
        );
        Assert.False(
            await verifyDb
                .Set<BrewMeasurementRow>()
                .AsNoTracking()
                .AnyAsync(m => m.UserId == ownerId && m.BrewSessionId == seeded.SessionId)
        );
        Assert.False(
            await verifyDb
                .Set<MeasurementRevisionRow>()
                .AsNoTracking()
                .AnyAsync(r => r.UserId == ownerId && r.BrewSessionId == seeded.SessionId)
        );
        Assert.False(
            await verifyDb
                .Set<BrewEventRow>()
                .AsNoTracking()
                .AnyAsync(e => e.UserId == ownerId && e.BrewSessionId == seeded.SessionId)
        );
        Assert.False(
            await verifyDb
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .AnyAsync(a => a.UserId == ownerId && a.EntityKind == "BrewMeasurement")
        );

        var session = await verifyDb
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .SingleAsync(s => s.UserId == ownerId && s.Id == seeded.SessionId);
        Assert.Equal(1L, session.ConcurrencyVersion);
    }

    [Fact]
    public async Task Slice8A_concurrent_same_idempotency_key_commits_once_and_replays_once()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAsync(ownerId, t0);

        using var startBarrier = new Barrier(2);
        var cmd = new RecordBrewMeasurementCommand(
            "pg-8a-same-key-race",
            seeded.SessionId,
            1L,
            new BrewObservationInput(
                "Density",
                1.048m,
                new DateOnly(2026, 12, 14),
                "SG",
                "Hydrometer",
                ObservedTimeZone: "UTC"
            )
        );

        async Task<
            CommandResult<BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementWriteResult>
        > RunWorkerAsync()
        {
            await using var scope = this.fixture.CreateCommandTestSession(ownerId, clock);
            var commands = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            Assert.True(startBarrier.SignalAndWait(TimeSpan.FromSeconds(20)));
            return await commands.RecordAsync(cmd);
        }

        var results = await Task.WhenAll(Task.Run(RunWorkerAsync), Task.Run(RunWorkerAsync));
        Assert.All(results, r => Assert.True(r.IsSuccess, $"Unexpected error: {r.Error}"));
        Assert.Single(results, r => !r.Value!.WasReplayed);
        Assert.Single(results, r => r.Value!.WasReplayed);
        Assert.Equal(results[0].Value!.MeasurementId, results[1].Value!.MeasurementId);
        Assert.Equal(results[0].Value!.RevisionId, results[1].Value!.RevisionId);
        Assert.Equal(results[0].Value!.OperationId, results[1].Value!.OperationId);
        Assert.NotNull(results[0].Value!.OperationId);
        Assert.Equal(2L, results[0].Value!.SessionConcurrencyVersion);
        Assert.Equal(2L, results[1].Value!.SessionConcurrencyVersion);
        Assert.Equal(1, results[0].Value!.RevisionNumber);

        var operationId = results[0].Value!.OperationId!.Value;
        await using var verifyDb = this.fixture.CreateRuntimeContext();
        var matchingOperations = await verifyDb
            .Set<DomainOperationRow>()
            .AsNoTracking()
            .Where(o => o.UserId == ownerId && o.IdempotencyKey == cmd.IdempotencyKey)
            .ToListAsync();
        var committedOperation = Assert.Single(matchingOperations);
        Assert.Equal(operationId, committedOperation.Id);
        Assert.Equal(
            1,
            await verifyDb
                .Set<MeasurementRevisionRow>()
                .AsNoTracking()
                .CountAsync(r =>
                    r.UserId == ownerId
                    && r.BrewSessionId == seeded.SessionId
                    && r.MeasurementId == results[0].Value!.MeasurementId
                )
        );
        Assert.Equal(
            1,
            await verifyDb
                .Set<BrewEventRow>()
                .AsNoTracking()
                .CountAsync(e =>
                    e.UserId == ownerId
                    && e.BrewSessionId == seeded.SessionId
                    && e.MeasurementId == results[0].Value!.MeasurementId
                )
        );
        Assert.Equal(
            1,
            await verifyDb
                .Set<DomainAuditRow>()
                .AsNoTracking()
                .CountAsync(a => a.UserId == ownerId && a.OperationId == operationId)
        );
        var committedSession = await verifyDb
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .SingleAsync(s => s.UserId == ownerId && s.Id == seeded.SessionId);
        Assert.Equal(2L, committedSession.ConcurrencyVersion);
    }

    [Fact]
    public async Task Slice8A_separate_settings_then_calibration_commits_accept_the_actual_intermediate_pair()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAsync(ownerId, t0);

        await using (var settingsScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var account = settingsScope.ServiceProvider.GetRequiredService<IAccountCommands>();
            var settingsResult = await account.UpdateSettingsAsync(
                new UpdateAccountSettingsCommand(
                    "pg-8a-settings-first",
                    ExpectedConcurrencyVersion: 1L,
                    TimeZone: AccountFieldPatch<string>.Set("UTC"),
                    DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(seeded.HydrometerDeviceId)
                )
            );
            Assert.True(
                settingsResult.IsSuccess,
                $"Settings commit failed: {settingsResult.Error}"
            );
        }

        await using (var recordScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var commands =
                recordScope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var intermediate = await commands.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8a-record-between-commits",
                    seeded.SessionId,
                    1L,
                    new BrewObservationInput("Density", 1.050m, new DateOnly(2026, 12, 14))
                )
            );
            Assert.True(
                intermediate.IsSuccess,
                $"Intermediate record failed: {intermediate.Error}"
            );
            Assert.Equal("UTC", intermediate.Value!.Observation.ObservedTimeZone);
            Assert.Equal(seeded.HydrometerDeviceId, intermediate.Value.Observation.DeviceId);
            Assert.Equal(-0.002m, intermediate.Value.Observation.InstrumentOffset);
        }

        await using (var calibrationScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var devices =
                calibrationScope.ServiceProvider.GetRequiredService<IMeasurementDeviceCommands>();
            var calibrationResult = await devices.UpdateDeviceAsync(
                new UpdateMeasurementDeviceCommand(
                    "pg-8a-calibration-second",
                    seeded.HydrometerDeviceId,
                    ExpectedConcurrencyVersion: 1L,
                    RawOffset: EquipmentFieldPatch<decimal?>.Set(-0.004m)
                )
            );
            Assert.True(
                calibrationResult.IsSuccess,
                $"Calibration commit failed: {calibrationResult.Error}"
            );
        }

        await using (var finalScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var commands =
                finalScope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            var afterBoth = await commands.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8a-record-after-commits",
                    seeded.SessionId,
                    2L,
                    new BrewObservationInput("Density", 1.049m, new DateOnly(2026, 12, 14))
                )
            );
            Assert.True(afterBoth.IsSuccess, $"Post-commit record failed: {afterBoth.Error}");
            Assert.Equal("UTC", afterBoth.Value!.Observation.ObservedTimeZone);
            Assert.Equal(seeded.HydrometerDeviceId, afterBoth.Value.Observation.DeviceId);
            Assert.Equal(-0.004m, afterBoth.Value.Observation.InstrumentOffset);
        }
    }

    [Fact]
    public async Task Slice8A_concurrent_settings_and_calibration_update_yields_only_consistent_snapshot_combination()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAsync(ownerId, t0);

        await using (var initialStateDb = this.fixture.CreateRuntimeContext())
        {
            var settings = await initialStateDb
                .Set<UserSettingsRow>()
                .SingleAsync(s => s.UserId == ownerId);
            settings.DefaultDensityDeviceId = seeded.HydrometerDeviceId;
            await initialStateDb.SaveChangesAsync();
            var oldDevice = await initialStateDb
                .Set<MeasurementDeviceRow>()
                .SingleAsync(d => d.UserId == ownerId && d.Id == seeded.HydrometerDeviceId);
            Assert.Equal("Europe/Minsk", settings.TimeZone);
            Assert.Equal(-0.002m, oldDevice.RawOffset);
        }

        var accountLockKey = BinaryPrimitives.ReadInt64BigEndian(
            SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:account:v1:{ownerId:N}"))
        );
        var equipmentLockKey = BinaryPrimitives.ReadInt64BigEndian(
            SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:equipment:v1:{ownerId:N}"))
        );

        var locksAcquired = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var accountLockAttempted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var settingsTask = Task.Run(async () =>
        {
            await using var db = this.fixture.CreateRuntimeContext();
            await using var tx = await db.Database.BeginTransactionAsync();
            // Match BrewMeasurement's production acquisition order: account before equipment.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_catalog.pg_advisory_xact_lock({accountLockKey})"
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_catalog.pg_advisory_xact_lock({equipmentLockKey})"
            );
            locksAcquired.TrySetResult();
            await accountLockAttempted.Task.WaitAsync(TimeSpan.FromSeconds(20));

            var settings = await db.Set<UserSettingsRow>().SingleAsync(s => s.UserId == ownerId);
            settings.TimeZone = "UTC";
            settings.DensityUnit = "SG";
            settings.DensityMethod = "Hydrometer";
            settings.DefaultDensityDeviceId = seeded.HydrometerDeviceId;
            var device = await db.Set<MeasurementDeviceRow>()
                .SingleAsync(d => d.UserId == ownerId && d.Id == seeded.HydrometerDeviceId);
            device.RawOffset = -0.004m;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        });

        await locksAcquired.Task.WaitAsync(TimeSpan.FromSeconds(20));

        var recordTask = Task.Run(async () =>
        {
            await using var scope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                interceptors: [new AccountLockObserver(accountLockKey, accountLockAttempted)]
            );
            var commands = scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>();
            return await commands.RecordAsync(
                new RecordBrewMeasurementCommand(
                    "pg-8a-consistent-snap",
                    seeded.SessionId,
                    1L,
                    new BrewObservationInput("Density", 1.050m, new DateOnly(2026, 12, 14))
                )
            );
        });

        await Task.WhenAll(settingsTask, recordTask);
        var rec = await recordTask;

        Assert.True(rec.IsSuccess, $"Unexpected error: {rec.Error}");
        var obs = rec.Value!.Observation;
        // The writer already owned both locks when Record attempted the account lock.
        Assert.Equal("UTC", obs.ObservedTimeZone);
        Assert.Equal(seeded.HydrometerDeviceId, obs.DeviceId);
        Assert.Equal(-0.004m, obs.InstrumentOffset);
        Assert.Equal("SG", obs.RawUnit);
        Assert.Equal("Hydrometer", obs.Method);

        await using var verifyDb = this.fixture.CreateRuntimeContext();
        var committedSettings = await verifyDb
            .Set<UserSettingsRow>()
            .AsNoTracking()
            .SingleAsync(s => s.UserId == ownerId);
        var committedDevice = await verifyDb
            .Set<MeasurementDeviceRow>()
            .AsNoTracking()
            .SingleAsync(d => d.UserId == ownerId && d.Id == seeded.HydrometerDeviceId);
        Assert.Equal("UTC", committedSettings.TimeZone);
        Assert.Equal(seeded.HydrometerDeviceId, committedSettings.DefaultDensityDeviceId);
        Assert.Equal(-0.004m, committedDevice.RawOffset);
    }

    private sealed class AccountLockObserver(long key, TaskCompletionSource attempted)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count == 1
                && command.Parameters[0].Value is long actual
                && actual == key
            )
            {
                attempted.TrySetResult();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private async Task<SeededMeasurementContext> SeedSessionAsync(Guid ownerId, DateTimeOffset t0)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var proposalOpId = Guid.NewGuid();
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
        db.Set<UserSettingsRow>()
            .Add(
                new UserSettingsRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    TimeZone = "Europe/Minsk",
                    Language = "ru",
                    UnitSystem = "Metric",
                    DensityUnit = "SG",
                    DensityMethod = "Hydrometer",
                    RepeatSeconds = 300,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = proposalOpId,
                    UserId = ownerId,
                    Kind = "TestSeed",
                    IdempotencyKey = $"seed-{proposalOpId:N}",
                    RequestHash = new string('a', 64),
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
                    Name = "Slice 8A Recipe",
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
                    NameSnapshot = "Slice 8A Recipe",
                    SourceKind = "Dialogue",
                    ProposalOperationId = proposalOpId,
                    AcceptedAt = t0,
                    CreatedAt = t0,
                }
            );

        // Two-phase plan seed respecting immediate fk_brew_plan_user_id_id_frozen_revision_id
        await using var seedTx = await db.Database.BeginTransactionAsync();
        var planRow = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Slice 8A Recipe",
            Name = "Slice 8A Plan",
            Status = "Draft",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = planRevisionId,
            FrozenRevisionId = null,
            FrozenAt = null,
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 1L,
        };
        db.Set<BrewPlanRow>().Add(planRow);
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
                    NameSnapshot = "Slice 8A Plan",
                    TargetVolumeMl = 20000m,
                    TargetVolumeBasis = "IntoFermenter",
                    OperationId = proposalOpId,
                    CreatedAt = t0,
                }
            );
        await db.SaveChangesAsync();

        planRow.FrozenRevisionId = planRevisionId;
        planRow.FrozenAt = t0;
        planRow.Status = "Started";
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
                    Name = "Glass Hydrometer",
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
                    Kind = "Hydrometer",
                    RawOffset = -0.002m,
                    OffsetUnit = "SG",
                    CalibrationTemperatureC = 20m,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );

        await db.SaveChangesAsync();
        return new SeededMeasurementContext(sessionId, deviceId);
    }

    private sealed class FailOnMeasurementCurrentRevisionUpdateInterceptor : SaveChangesInterceptor
    {
        private int saveCount;

        public InvalidOperationException Failure { get; } =
            new("Simulated phase 2 failure after phase 1 flush.");

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            var entry = Assert.Single(
                eventData.Context!.ChangeTracker.Entries<BrewMeasurementRow>()
            );
            if (++this.saveCount == 1)
            {
                Assert.Equal(EntityState.Added, entry.State);
                Assert.Null(entry.Entity.CurrentRevisionId);
                return ValueTask.FromResult(result);
            }

            Assert.Equal(EntityState.Modified, entry.State);
            Assert.True(entry.Property(row => row.CurrentRevisionId).IsModified);
            Assert.NotNull(entry.Entity.CurrentRevisionId);
            throw this.Failure;
        }
    }

    private sealed class TestPostgresConfirmationContext : IBrewMeasurementConfirmationContext
    {
        public BrewMeasurementConfirmation? Current { get; set; }
    }

    private sealed record SeededMeasurementContext(Guid SessionId, Guid HydrometerDeviceId);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
