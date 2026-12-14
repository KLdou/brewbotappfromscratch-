using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset committedAt = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RecordAsync_and_ReviseAsync_honor_cancellation_before_access_and_repository()
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var observation = new BrewObservationInput(
            "Density",
            1.020m,
            new DateOnly(2026, 12, 13),
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk"
        );
        var replacement = new BrewObservationReplacement(
            "Density",
            1.020m,
            new DateOnly(2026, 12, 13),
            "SG",
            "Hydrometer",
            null,
            "Europe/Minsk",
            null,
            "Unknown",
            null,
            "Unknown",
            null,
            null
        );
        var recordCommand = new RecordBrewMeasurementCommand("read-1", sessionId, 4, observation);
        var reviseCommand = new ReviseBrewMeasurementCommand(
            "rev-1",
            sessionId,
            5,
            measurementId,
            revisionId,
            replacement
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.RecordAsync(recordCommand, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ReviseAsync(reviseCommand, cts.Token)
        );
        Assert.Equal(0, repository.RecordCalls);
        Assert.Equal(0, repository.ReviseCalls);
    }

    [Theory]
    [InlineData(CommandFailureKind.AuthenticationRequired)]
    [InlineData(CommandFailureKind.PermissionDenied)]
    public async Task RecordAsync_and_ReviseAsync_enforce_access_before_validation_and_repository(
        CommandFailureKind failureKind
    )
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(Guid.Empty, new CommandError(failureKind, null)),
            repository
        );

        var recordResult = await sut.RecordAsync(null!);
        var reviseResult = await sut.ReviseAsync(null!);

        Assert.False(recordResult.IsSuccess);
        Assert.Equal(failureKind, recordResult.Error?.Kind);
        Assert.Null(recordResult.Error?.Field);
        Assert.False(reviseResult.IsSuccess);
        Assert.Equal(failureKind, reviseResult.Error?.Kind);
        Assert.Null(reviseResult.Error?.Field);
        Assert.Equal(0, repository.RecordCalls);
        Assert.Equal(0, repository.ReviseCalls);
    }

    [Fact]
    public async Task RecordAsync_forwards_normalized_command_with_owner_and_rejects_invalid_raw_value_without_repo_call()
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var observation = new BrewObservationInput(
            "  density ",
            1.020m,
            new DateOnly(2026, 12, 13),
            " sg ",
            " hydrometer ",
            ObservedTimeZone: " Europe/Minsk ",
            Stage: " fermentation ",
            FermentationContext: " alcoholpresent ",
            Notes: "  Yesterday reading  "
        );
        var command = new RecordBrewMeasurementCommand("  read-1  ", sessionId, 4, observation);

        var result = await sut.RecordAsync(command);

        Assert.True(result.IsSuccess);
        Assert.Equal(ownerId, repository.LastOwnerId);
        Assert.Equal(1, repository.RecordCalls);
        Assert.NotNull(repository.LastRecord);
        Assert.Equal("read-1", repository.LastRecord!.Command.IdempotencyKey);
        Assert.Equal("Density", repository.LastRecord.Command.Observation.Kind);
        Assert.Equal("SG", repository.LastRecord.Command.Observation.RawUnit);
        Assert.Equal("Hydrometer", repository.LastRecord.Command.Observation.Method);
        Assert.Equal("Europe/Minsk", repository.LastRecord.Command.Observation.ObservedTimeZone);
        Assert.Equal("Fermentation", repository.LastRecord.Command.Observation.Stage);
        Assert.Equal(
            "AlcoholPresent",
            repository.LastRecord.Command.Observation.FermentationContext
        );
        Assert.Equal("Yesterday reading", repository.LastRecord.Command.Observation.Notes);
        Assert.Equal(64, repository.LastRecord.RequestHash.Length);

        var invalid = command with { Observation = observation with { RawValue = 0m } };
        var failure = await sut.RecordAsync(invalid);

        Assert.False(failure.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, failure.Error?.Kind);
        Assert.Equal("RawValue", failure.Error?.Field);
        Assert.Equal(1, repository.RecordCalls);
    }

    [Fact]
    public async Task RecordAsync_allows_two_distinct_observations_on_same_date()
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        var date = new DateOnly(2026, 12, 13);

        var first = await sut.RecordAsync(
            new RecordBrewMeasurementCommand(
                "read-1",
                sessionId,
                4,
                new BrewObservationInput("Density", 1.020m, date, "SG", "Hydrometer")
            )
        );
        var second = await sut.RecordAsync(
            new RecordBrewMeasurementCommand(
                "read-2",
                sessionId,
                5,
                new BrewObservationInput("Density", 1.018m, date, "SG", "Hydrometer")
            )
        );

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(2, repository.RecordCalls);
    }

    [Fact]
    public async Task ReviseAsync_validates_identifiers_and_preview_hash_before_calling_repository()
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        var observation = new BrewObservationReplacement(
            "Density",
            1.018m,
            new DateOnly(2026, 12, 13),
            "SG",
            "Hydrometer",
            null,
            "Europe/Minsk",
            null,
            "Unknown",
            null,
            "Unknown",
            null,
            null
        );
        var validHash = new string('a', 64);

        var emptyMeasurement = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "rev-1",
                sessionId,
                5,
                Guid.Empty,
                revisionId,
                observation
            )
        );
        Assert.Equal("MeasurementId", emptyMeasurement.Error?.Field);

        var emptyRevision = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "rev-1",
                sessionId,
                5,
                measurementId,
                Guid.Empty,
                observation
            )
        );
        Assert.Equal("ExpectedCurrentRevisionId", emptyRevision.Error?.Field);

        var badPreviewHash = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "rev-1",
                sessionId,
                5,
                measurementId,
                revisionId,
                observation,
                "NOT-A-HEX-HASH"
            )
        );
        Assert.Equal("ConfirmedPreviewHash", badPreviewHash.Error?.Field);

        var uppercasePreviewHash = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "rev-1",
                sessionId,
                5,
                measurementId,
                revisionId,
                observation,
                new string('A', 64)
            )
        );
        Assert.Equal("ConfirmedPreviewHash", uppercasePreviewHash.Error?.Field);
        Assert.Equal(0, repository.ReviseCalls);

        var ok = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "rev-2",
                sessionId,
                5,
                measurementId,
                revisionId,
                observation,
                validHash
            )
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal(1, repository.ReviseCalls);
        Assert.Equal(validHash, repository.LastRevise!.Command.ConfirmedPreviewHash);
        Assert.Equal(64, repository.LastRevise.RequestHash.Length);
    }

    [Theory]
    [InlineData("Packaging")]
    [InlineData("Unknown")]
    public async Task RecordAsync_and_ReviseAsync_reject_ph_outside_mash_without_calling_repository(
        string stage
    )
    {
        var repository = new RecordingWriteRepository();
        var sut = new BrewMeasurementCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        var phObs = new BrewObservationInput(
            "PH",
            5.31m,
            new DateOnly(2026, 12, 13),
            "pH",
            "PhMeter",
            ObservedTimeZone: "Europe/Minsk",
            Stage: stage
        );
        var phReplacement = new BrewObservationReplacement(
            "PH",
            5.31m,
            new DateOnly(2026, 12, 13),
            "pH",
            "PhMeter",
            null,
            "Europe/Minsk",
            null,
            stage,
            null,
            "Unknown",
            null,
            null
        );

        var rec = await sut.RecordAsync(
            new RecordBrewMeasurementCommand("ph-1", sessionId, 1, phObs)
        );
        var rev = await sut.ReviseAsync(
            new ReviseBrewMeasurementCommand(
                "ph-2",
                sessionId,
                2,
                measurementId,
                revisionId,
                phReplacement
            )
        );

        Assert.Equal(CommandFailureKind.InvalidRequest, rec.Error?.Kind);
        Assert.Equal("Stage", rec.Error?.Field);
        Assert.Equal(CommandFailureKind.InvalidRequest, rev.Error?.Kind);
        Assert.Equal("Stage", rev.Error?.Field);
        Assert.Equal(0, repository.RecordCalls);
        Assert.Equal(0, repository.ReviseCalls);
    }

    private sealed class FakeCommandAccessService(Guid userId, CommandError? error)
        : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (userId, error);
        }
    }

    private sealed class RecordingWriteRepository : IBrewMeasurementWriteRepository
    {
        public int RecordCalls { get; private set; }
        public int ReviseCalls { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public PreparedRecordBrewMeasurement? LastRecord { get; private set; }
        public PreparedReviseBrewMeasurement? LastRevise { get; private set; }

        public Task<CommandResult<BrewMeasurementWriteResult>> RecordAsync(
            Guid ownerId,
            PreparedRecordBrewMeasurement command,
            CancellationToken cancellationToken = default
        )
        {
            this.RecordCalls++;
            this.LastOwnerId = ownerId;
            this.LastRecord = command;
            return Task.FromResult(
                CommandResult<BrewMeasurementWriteResult>.Success(
                    BuildResult(command.Command.BrewSessionId, measurementId, 5, 1)
                )
            );
        }

        public Task<CommandResult<BrewMeasurementWriteResult>> ReviseAsync(
            Guid ownerId,
            PreparedReviseBrewMeasurement command,
            CancellationToken cancellationToken = default
        )
        {
            this.ReviseCalls++;
            this.LastOwnerId = ownerId;
            this.LastRevise = command;
            return Task.FromResult(
                CommandResult<BrewMeasurementWriteResult>.Success(
                    BuildResult(command.Command.BrewSessionId, command.Command.MeasurementId, 6, 2)
                )
            );
        }

        private static BrewMeasurementWriteResult BuildResult(
            Guid brewSessionId,
            Guid id,
            long sessionVersion,
            int revNum
        ) =>
            new(
                brewSessionId,
                id,
                sessionVersion,
                Committed: true,
                WasReplayed: false,
                OperationId: Guid.NewGuid(),
                RevisionId: Guid.NewGuid(),
                RevisionNumber: revNum,
                CommittedAt: committedAt,
                Observation: new BrewObservationSnapshot(
                    "Density",
                    1.020m,
                    "SG",
                    "Unknown",
                    null,
                    "Hydrometer",
                    null,
                    null,
                    null,
                    new DateOnly(2026, 12, 13),
                    null,
                    "Europe/Minsk",
                    "Date",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null
                ),
                Preview: null
            );
    }
}
