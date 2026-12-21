using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset committedAt = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RecalculateAsync_honors_cancellation_before_access_and_repository()
    {
        var repository = new RecordingActualResultWriteRepository();
        var sut = new BrewActualResultCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new RecalculateBrewActualResultCommand("recalc-1", sessionId, 7L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.RecalculateAsync(cmd, cts.Token)
        );
        Assert.Equal(0, repository.Calls);
    }

    [Theory]
    [InlineData(CommandFailureKind.AuthenticationRequired)]
    [InlineData(CommandFailureKind.PermissionDenied)]
    public async Task RecalculateAsync_enforces_access_before_validation_and_repository_including_viewer(
        CommandFailureKind failureKind
    )
    {
        var repository = new RecordingActualResultWriteRepository();
        var sut = new BrewActualResultCommands(
            new FakeCommandAccessService(Guid.Empty, new CommandError(failureKind, null)),
            repository
        );

        var result = await sut.RecalculateAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(failureKind, result.Error?.Kind);
        Assert.Null(result.Error?.Field);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task RecalculateAsync_normalizes_valid_inputs_including_256_byte_multibyte_key_and_computes_request_hash()
    {
        var repository = new RecordingActualResultWriteRepository();
        var sut = new BrewActualResultCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var multibyte256 = string.Concat(Enumerable.Repeat("🍺", 64)); // 64 * 4 = 256 UTF-8 bytes
        var res = await sut.RecalculateAsync(
            new RecalculateBrewActualResultCommand($"  {multibyte256}  ", sessionId, 7L)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(1, repository.Calls);
        Assert.Equal(ownerId, repository.LastOwnerId);
        Assert.Equal(multibyte256, repository.LastPrepared!.Command.IdempotencyKey);
        Assert.Equal(sessionId, repository.LastPrepared.Command.BrewSessionId);
        Assert.Equal(7L, repository.LastPrepared.Command.ExpectedSessionConcurrencyVersion);
        Assert.Equal(
            "c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4",
            repository.LastPrepared.RequestHash
        );
    }

    [Theory]
    [InlineData(null, "IdempotencyKey")]
    [InlineData("", "IdempotencyKey")]
    [InlineData("   ", "IdempotencyKey")]
    [InlineData("bad\0key", "IdempotencyKey")]
    public async Task RecalculateAsync_rejects_invalid_idempotency_key_without_repository_call(
        string? rawKey,
        string expectedField
    )
    {
        var repository = new RecordingActualResultWriteRepository();
        var sut = new BrewActualResultCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var res = await sut.RecalculateAsync(
            new RecalculateBrewActualResultCommand(rawKey!, sessionId, 7L)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, res.Error?.Kind);
        Assert.Equal(expectedField, res.Error?.Field);
        Assert.Equal(0, repository.Calls);
    }

    [Fact]
    public async Task RecalculateAsync_rejects_over_256_byte_multibyte_key_and_invalid_fields()
    {
        var repository = new RecordingActualResultWriteRepository();
        var sut = new BrewActualResultCommands(
            new FakeCommandAccessService(ownerId, null),
            repository
        );

        var over256Bytes = string.Concat(Enumerable.Repeat("🍺", 64)) + "a"; // 257 UTF-8 bytes
        var invalidCases = new (RecalculateBrewActualResultCommand? Cmd, string Field)[]
        {
            (null, "command"),
            (new(over256Bytes, sessionId, 7L), "IdempotencyKey"),
            (new("k", Guid.Empty, 7L), "BrewSessionId"),
            (new("k", sessionId, 0L), "ExpectedSessionConcurrencyVersion"),
            (new("k", sessionId, -1L), "ExpectedSessionConcurrencyVersion"),
            (new("k", sessionId, long.MinValue), "ExpectedSessionConcurrencyVersion"),
        };

        foreach (var (cmd, expectedField) in invalidCases)
        {
            var res = await sut.RecalculateAsync(cmd!);
            Assert.False(res.IsSuccess, $"Expected failure on {expectedField}");
            Assert.Equal(CommandFailureKind.InvalidRequest, res.Error?.Kind);
            Assert.Equal(expectedField, res.Error?.Field);
        }

        Assert.Equal(0, repository.Calls);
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

    private sealed class RecordingActualResultWriteRepository : IBrewActualResultWriteRepository
    {
        public int Calls { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public PreparedRecalculateBrewActualResult? LastPrepared { get; private set; }

        public Task<CommandResult<BrewActualResultCommandResult>> RecalculateAsync(
            Guid ownerId,
            PreparedRecalculateBrewActualResult command,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastOwnerId = ownerId;
            this.LastPrepared = command;
            var snapshot = new BrewActualResultSnapshot(
                EngineVersion: "1.0.0",
                EffectiveEfficiencyPercent: null,
                EffectiveEfficiencyBasis: null,
                EfficiencySource: "Unknown",
                PreBoilMl: null,
                PostBoilMl: null,
                IntoFermenterMl: null,
                PackagedMl: null,
                PredictedIntoFermenterMl: null,
                Ibu: null,
                IbuMethod: null,
                IbuFormulaVersion: null,
                ColorEbc: null,
                OgBrix: null,
                FgBrix: null,
                AbvPercent: null,
                AbvMethod: null,
                AbvFormulaVersion: null,
                BoilStepId: null,
                BoilStepVersion: null,
                BoilStepStatus: null,
                BoilStartedAt: null,
                BoilEndedAt: null,
                MissingInputCodes: [],
                MeasurementInputs: [],
                UsageInputs: []
            );

            return Task.FromResult(
                CommandResult<BrewActualResultCommandResult>.Success(
                    new BrewActualResultCommandResult(
                        command.Command.BrewSessionId,
                        command.Command.ExpectedSessionConcurrencyVersion + 1L,
                        Guid.NewGuid(),
                        committedAt,
                        WasReplayed: false,
                        CalculationId: Guid.NewGuid(),
                        PreviousCalculationId: null,
                        Snapshot: snapshot,
                        CreatedCorrectionIds: []
                    )
                )
            );
        }
    }
}
