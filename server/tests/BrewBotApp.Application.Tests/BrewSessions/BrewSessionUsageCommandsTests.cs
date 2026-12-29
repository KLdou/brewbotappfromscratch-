using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionUsageCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid packageId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    private static readonly Guid usageId = Guid.Parse("22222222-2222-2222-2222-222222222203");
    private static readonly Guid txId = Guid.Parse("22222222-2222-2222-2222-222222222204");

    [Fact]
    public async Task Usage_commands_enforce_cancellation_auth_and_mutation_permission_before_validation()
    {
        var repo = new FakeUsageWriteRepo();
        var authed = CreateSut(ownerId, repo);
        var unauthed = CreateSut(Guid.Empty, repo);
        var viewer = CreateSut(ownerId, repo, canMutateDomain: false);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var recordCmd = new RecordBrewIngredientUsageCommand(
            "k1",
            sessionId,
            1L,
            "Tracked",
            packageId,
            20m,
            "g"
        );
        var correctCmd = new CorrectBrewIngredientUsageCommand(
            "k2",
            sessionId,
            usageId,
            1L,
            NewAmount: 15m
        );
        var assocCmd = new AssociateBrewUsageTransactionCommand("k3", sessionId, 1L, txId, 100m);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.RecordIngredientUsageAsync(recordCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.CorrectIngredientUsageAsync(correctCmd, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            authed.AssociateStandaloneTransactionAsync(assocCmd, cts.Token)
        );

        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.RecordIngredientUsageAsync(recordCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.CorrectIngredientUsageAsync(correctCmd)).Error!.Kind
        );
        Assert.Equal(
            CommandFailureKind.AuthenticationRequired,
            (await unauthed.AssociateStandaloneTransactionAsync(assocCmd)).Error!.Kind
        );

        var viewerRes1 = await viewer.RecordIngredientUsageAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes1.Error!.Kind);
        Assert.Null(viewerRes1.Error.Field);

        var viewerRes2 = await viewer.CorrectIngredientUsageAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes2.Error!.Kind);
        Assert.Null(viewerRes2.Error.Field);

        var viewerRes3 = await viewer.AssociateStandaloneTransactionAsync(null!);
        Assert.Equal(CommandFailureKind.PermissionDenied, viewerRes3.Error!.Kind);
        Assert.Null(viewerRes3.Error.Field);

        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task RecordIngredientUsageAsync_validates_inputs_and_normalizes_request_hash()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var badUnit = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "kg"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badUnit.Error!.Kind);
        Assert.Equal("Unit", badUnit.Error.Field);

        var badEach = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                1.5m,
                "each"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badEach.Error!.Kind);
        Assert.Equal("Amount", badEach.Error.Field);

        var badAssumedPkg = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "AssumedAvailable",
                packageId,
                10m,
                "g",
                OriginalName: "Sugar"
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badAssumedPkg.Error!.Kind);
        Assert.Equal("InventoryItemId", badAssumedPkg.Error.Field);

        var badExtractBasis = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ExtractPercent: 80m,
                ExtractBasis: null
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, badExtractBasis.Error!.Kind);
        Assert.Equal("ExtractBasis", badExtractBasis.Error.Field);

        var ok = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                20m,
                "g",
                Notes: "  boil addition  "
            )
        );
        Assert.True(ok.IsSuccess);
        Assert.Equal("boil addition", repo.LastRecord!.Notes);
        Assert.Equal(64, repo.LastRecord.RequestHash.Length);
    }

    [Fact]
    public async Task CorrectIngredientUsageAsync_rejects_empty_patch_and_conflicting_void()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);

        var empty = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand("k1", sessionId, usageId, 1L)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, empty.Error!.Kind);
        Assert.Equal("command", empty.Error.Field);

        var conflictVoid = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k1",
                sessionId,
                usageId,
                1L,
                VoidUsage: true,
                NewAmount: 10m
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, conflictVoid.Error!.Kind);
        Assert.Equal("NewAmount", conflictVoid.Error.Field);

        var partialExtractOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k2",
                sessionId,
                usageId,
                1L,
                ExtractPercent: BrewSessionFieldPatch<decimal?>.Of(81.5m)
            )
        );
        Assert.True(partialExtractOk.IsSuccess);
    }

    private static BrewSessionUsageCommands CreateSut(
        Guid userId,
        FakeUsageWriteRepo repo,
        bool canMutateDomain = true
    ) => new(new CommandAccessService(new ActorFake(userId, canMutateDomain)), repo);

    private sealed class ActorFake(Guid userId, bool canMutateDomain = true)
        : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;
        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class FakeUsageWriteRepo : IBrewSessionUsageWriteRepository
    {
        public int CallCount { get; private set; }
        public PreparedRecordBrewIngredientUsage? LastRecord { get; private set; }
        public PreparedCorrectBrewIngredientUsage? LastCorrect { get; private set; }
        public PreparedAssociateBrewUsageTransaction? LastAssociate { get; private set; }

        public Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
            Guid ownerId,
            PreparedRecordBrewIngredientUsage command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastRecord = command;
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Success(
                    new BrewIngredientUsageOperationResult(
                        BrewIngredientUsageOperationStatus.Committed,
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        2L,
                        null,
                        null,
                        command.InventoryItemId,
                        2L,
                        80m,
                        -command.Amount,
                        command.Unit,
                        null,
                        null,
                        false,
                        false,
                        false,
                        false,
                        null,
                        [],
                        null,
                        [],
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<CommandResult<BrewIngredientUsageOperationResult>> CorrectIngredientUsageAsync(
            Guid ownerId,
            PreparedCorrectBrewIngredientUsage command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastCorrect = command;
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Success(
                    new BrewIngredientUsageOperationResult(
                        BrewIngredientUsageOperationStatus.Committed,
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        2L,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false,
                        false,
                        false,
                        false,
                        null,
                        [],
                        null,
                        [],
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }

        public Task<
            CommandResult<BrewIngredientUsageOperationResult>
        > AssociateStandaloneTransactionAsync(
            Guid ownerId,
            PreparedAssociateBrewUsageTransaction command,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.LastAssociate = command;
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Success(
                    new BrewIngredientUsageOperationResult(
                        BrewIngredientUsageOperationStatus.Committed,
                        Guid.NewGuid(),
                        command.BrewSessionId,
                        "Brewing",
                        2L,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false,
                        false,
                        false,
                        false,
                        null,
                        [],
                        null,
                        [],
                        DateTimeOffset.UtcNow,
                        false
                    )
                )
            );
        }
    }

    [Fact]
    public async Task OutsidePlan_validates_exclusivity_preserves_v1_default_hash_and_hashes_true_distinctly()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);
        var planLineId = Guid.NewGuid();

        // Record: OutsidePlan=true + PlanIngredientId -> InvalidRequest("OutsidePlan")
        var recConflict = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-rec-bad",
                sessionId,
                1L,
                "Tracked",
                packageId,
                20m,
                "g",
                PlanIngredientId: planLineId,
                OutsidePlan: true
            )
        );
        Assert.False(recConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, recConflict.Error!.Kind);
        Assert.Equal("OutsidePlan", recConflict.Error.Field);

        // Associate: OutsidePlan=true + PlanIngredientId -> InvalidRequest("OutsidePlan")
        var assocConflict = await sut.AssociateStandaloneTransactionAsync(
            new AssociateBrewUsageTransactionCommand(
                "k-assoc-bad",
                sessionId,
                1L,
                txId,
                20m,
                PlanIngredientId: planLineId,
                OutsidePlan: true
            )
        );
        Assert.False(assocConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, assocConflict.Error!.Kind);
        Assert.Equal("OutsidePlan", assocConflict.Error.Field);
        Assert.Equal(0, repo.CallCount);

        // Record: OutsidePlan=false preserves exact v1 hash bytes; true produces distinct hash
        var recDefault = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-rec-false",
                sessionId,
                1L,
                "Tracked",
                packageId,
                20m,
                "g"
            )
        );
        Assert.True(recDefault.IsSuccess);
        var recFalseHash = repo.LastRecord!.RequestHash;
        Assert.False(repo.LastRecord.OutsidePlan);
        var expectedRecV1 = ComputeExpectedRecordV1Hash(
            sessionId,
            1L,
            "Tracked",
            packageId,
            20m,
            "g"
        );
        Assert.Equal(expectedRecV1, recFalseHash);

        var recOutside = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-rec-true",
                sessionId,
                1L,
                "Tracked",
                packageId,
                20m,
                "g",
                OutsidePlan: true
            )
        );
        Assert.True(recOutside.IsSuccess);
        Assert.True(repo.LastRecord!.OutsidePlan);
        Assert.NotEqual(recFalseHash, repo.LastRecord.RequestHash);

        // Associate: OutsidePlan=false preserves exact v1 hash bytes; true produces distinct hash
        var assocDefault = await sut.AssociateStandaloneTransactionAsync(
            new AssociateBrewUsageTransactionCommand("k-assoc-false", sessionId, 1L, txId, 20m)
        );
        Assert.True(assocDefault.IsSuccess);
        var assocFalseHash = repo.LastAssociate!.RequestHash;
        Assert.False(repo.LastAssociate.OutsidePlan);
        var expectedAssocV1 = ComputeExpectedAssociateV1Hash(sessionId, 1L, txId, 20m);
        Assert.Equal(expectedAssocV1, assocFalseHash);

        var assocOutside = await sut.AssociateStandaloneTransactionAsync(
            new AssociateBrewUsageTransactionCommand(
                "k-assoc-true",
                sessionId,
                1L,
                txId,
                20m,
                OutsidePlan: true
            )
        );
        Assert.True(assocOutside.IsSuccess);
        Assert.True(repo.LastAssociate!.OutsidePlan);
        Assert.NotEqual(assocFalseHash, repo.LastAssociate.RequestHash);
    }

    [Fact]
    public async Task Record_validates_scoped_choices_preview_hash_defensive_copy_and_v3_hashes()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);
        var poolId = Guid.NewGuid();
        var planA = Guid.NewGuid();
        var planB = Guid.NewGuid();
        var pool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            poolId,
            "g"
        );
        var validHash = new string('a', 64);

        var badChoices = new IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>[]
        {
            [null!],
            [new(null!, planA)],
            [
                new(
                    new((BrewSessionUsageProjection.UsageReservationPoolScope)99, poolId, "g"),
                    planA
                ),
            ],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        Guid.Empty,
                        "g"
                    ),
                    planA
                ),
            ],
            [new(pool, Guid.Empty)],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        poolId,
                        "kg"
                    ),
                    planA
                ),
            ],
            [new(pool, planA), new(pool, planA)],
        };

        foreach (var choices in badChoices)
        {
            var r = await sut.RecordIngredientUsageAsync(
                new RecordBrewIngredientUsageCommand(
                    "k-bad-choice",
                    sessionId,
                    1L,
                    "Tracked",
                    packageId,
                    10m,
                    "g",
                    ExplicitAffectedPlanChoices: choices
                )
            );
            Assert.False(r.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, r.Error!.Kind);
            Assert.Equal("ExplicitAffectedPlanChoices", r.Error.Field);
        }

        // Mixed legacy TargetAffectedPlanId + ExplicitAffectedPlanChoices rejected
        var mixed = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-mixed",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                TargetAffectedPlanId: planA,
                ExplicitAffectedPlanChoices: [new(pool, planA)]
            )
        );
        Assert.False(mixed.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, mixed.Error!.Kind);
        Assert.Equal("ExplicitAffectedPlanChoices", mixed.Error.Field);

        // Invalid ConfirmedPreviewHash values rejected
        foreach (
            var badHash in new[]
            {
                "",
                "   ",
                "abc",
                new string('A', 64),
                new string('a', 63) + "\0",
            }
        )
        {
            var rh = await sut.RecordIngredientUsageAsync(
                new RecordBrewIngredientUsageCommand(
                    "k-bad-hash",
                    sessionId,
                    1L,
                    "Tracked",
                    packageId,
                    10m,
                    "g",
                    ConfirmedPreviewHash: badHash
                )
            );
            Assert.False(rh.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, rh.Error!.Kind);
            Assert.Equal("ConfirmedPreviewHash", rh.Error.Field);
        }

        Assert.Equal(0, repo.CallCount);

        // Proof is NOT identity: default v1 hash unchanged when ConfirmedPreviewHash supplied
        var baseOk = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-v1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g"
            )
        );
        Assert.True(baseOk.IsSuccess);
        var baseHash = repo.LastRecord!.RequestHash;

        var withHashOk = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-v1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ConfirmedPreviewHash: "  " + validHash + "  "
            )
        );
        Assert.True(withHashOk.IsSuccess);
        Assert.Equal(baseHash, repo.LastRecord!.RequestHash);
        Assert.Equal(validHash, repo.LastRecord.ConfirmedPreviewHash);

        // v3 hash triggered by sibling flag or explicit choices; sensitive to choice order; defensive copy
        var siblingOk = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-v3-sib",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ConfirmSiblingReservationImpact: true
            )
        );
        Assert.True(siblingOk.IsSuccess);
        Assert.NotEqual(baseHash, repo.LastRecord!.RequestHash);

        var mutableList = new List<BrewSessionUsageProjection.ScopedPlanChoice>
        {
            new(pool, planA),
            new(pool, planB),
        };
        var abOk = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-v3-ab",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ExplicitAffectedPlanChoices: mutableList
            )
        );
        Assert.True(abOk.IsSuccess);
        var abHash = repo.LastRecord!.RequestHash;
        var captured = repo.LastRecord.ExplicitAffectedPlanChoices!;
        mutableList.Clear();
        Assert.Equal(2, captured.Count);
        Assert.Equal(planA, captured[0].BrewPlanId);

        var baOk = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-v3-ba",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ExplicitAffectedPlanChoices: [new(pool, planB), new(pool, planA)]
            )
        );
        Assert.True(baOk.IsSuccess);
        Assert.NotEqual(abHash, repo.LastRecord!.RequestHash);
        Assert.NotEqual(baseHash, abHash);
    }

    private static string ComputeExpectedRecordV1Hash(
        Guid brewSessionId,
        long version,
        string stockMode,
        Guid itemId,
        decimal amount,
        string unit
    )
    {
        using var ms = new MemoryStream();
        WriteStr(ms, "RecordBrewIngredientUsage:v1");
        WriteStr(ms, brewSessionId.ToString("D"));
        WriteI64(ms, version);
        WriteStr(ms, stockMode);
        WriteNullStr(ms, itemId.ToString("D"));
        ms.WriteByte(0); // expectedPackageConcurrencyVersion
        ms.WriteByte(0); // canonicalIngredientId
        ms.WriteByte(0); // originalName
        ms.WriteByte(0); // planIngredientId
        WriteNullStr(ms, amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        WriteStr(ms, unit);
        for (var i = 0; i < 16; i++)
        {
            ms.WriteByte(0); // 14 ingredient props + occurredAt + notes
        }
        ms.WriteByte(0); // confirmCrossPlan
        ms.WriteByte(0); // targetAffectedPlanId
        ms.WriteByte(0); // confirmTerminal
        return Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
    }

    private static string ComputeExpectedAssociateV1Hash(
        Guid brewSessionId,
        long version,
        Guid transactionId,
        decimal amount
    )
    {
        using var ms = new MemoryStream();
        WriteStr(ms, "AssociateBrewUsageTransaction:v1");
        WriteStr(ms, brewSessionId.ToString("D"));
        WriteI64(ms, version);
        WriteStr(ms, transactionId.ToString("D"));
        WriteNullStr(ms, amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ms.WriteByte(0); // planIngredientId
        ms.WriteByte(0); // notes
        ms.WriteByte(0); // confirmAssociation
        ms.WriteByte(0); // confirmTerminal
        return Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
    }

    [Fact]
    public async Task Correct_validates_options_preserves_v1_bytes_versions_v2_order_and_ignores_proof_for_replay()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);
        var poolId = Guid.NewGuid();
        var planA = Guid.NewGuid();
        var planB = Guid.NewGuid();
        var pool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            poolId,
            "g"
        );
        var validHash = new string('b', 64);

        var badChoices = new IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>[]
        {
            [null!],
            [new(null!, planA)],
            [
                new(
                    new((BrewSessionUsageProjection.UsageReservationPoolScope)99, poolId, "g"),
                    planA
                ),
            ],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        Guid.Empty,
                        "g"
                    ),
                    planA
                ),
            ],
            [new(pool, Guid.Empty)],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        poolId,
                        "kg"
                    ),
                    planA
                ),
            ],
            [new(pool, planA), new(pool, planA)],
        };

        foreach (var choices in badChoices)
        {
            var r = await sut.CorrectIngredientUsageAsync(
                new CorrectBrewIngredientUsageCommand(
                    "k-corr-bad-choice",
                    sessionId,
                    usageId,
                    1L,
                    NewAmount: 15m,
                    ExplicitAffectedPlanChoices: choices
                )
            );
            Assert.False(r.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, r.Error!.Kind);
            Assert.Equal("ExplicitAffectedPlanChoices", r.Error.Field);
        }

        // Mixed legacy TargetAffectedPlanId + ExplicitAffectedPlanChoices rejected
        var mixed = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-mixed",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m,
                TargetAffectedPlanId: planA,
                ExplicitAffectedPlanChoices: [new(pool, planA)]
            )
        );
        Assert.False(mixed.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, mixed.Error!.Kind);
        Assert.Equal("ExplicitAffectedPlanChoices", mixed.Error.Field);

        // Malformed ConfirmedPreviewHash rejected
        foreach (
            var badHash in new[]
            {
                "",
                "   ",
                "abc",
                new string('A', 64),
                new string('a', 63) + "\0",
            }
        )
        {
            var rh = await sut.CorrectIngredientUsageAsync(
                new CorrectBrewIngredientUsageCommand(
                    "k-corr-bad-hash",
                    sessionId,
                    usageId,
                    1L,
                    NewAmount: 15m,
                    ConfirmedPreviewHash: badHash
                )
            );
            Assert.False(rh.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, rh.Error!.Kind);
            Assert.Equal("ConfirmedPreviewHash", rh.Error.Field);
        }

        Assert.Equal(0, repo.CallCount);

        // Exact legacy v1 bytes preserved when new options are absent/default
        var baseOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-v1",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m
            )
        );
        Assert.True(baseOk.IsSuccess);
        var baseHash = repo.LastCorrect!.RequestHash;
        Assert.Equal(ComputeExpectedCorrectV1Hash(sessionId, usageId, 1L, 15m), baseHash);
        Assert.False(repo.LastCorrect.ConfirmSiblingReservationImpact);
        Assert.Null(repo.LastCorrect.ExplicitAffectedPlanChoices);
        Assert.Null(repo.LastCorrect.ConfirmedPreviewHash);

        // Explicit null vs omitted PlanIngredientId produce distinct hashes
        var explicitNull = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-null-line",
                sessionId,
                usageId,
                1L,
                PlanIngredientId: BrewSessionFieldPatch<Guid?>.Of(null)
            )
        );
        Assert.True(explicitNull.IsSuccess);
        Assert.True(repo.LastCorrect!.PlanIngredientId.IsSpecified);
        Assert.Null(repo.LastCorrect.PlanIngredientId.Value);

        // Proof is NOT identity: trimmed ConfirmedPreviewHash preserved, RequestHash unchanged
        var withProof = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-v1",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m,
                ConfirmedPreviewHash: "  " + validHash + "  "
            )
        );
        Assert.True(withProof.IsSuccess);
        Assert.Equal(baseHash, repo.LastCorrect!.RequestHash);
        Assert.Equal(validHash, repo.LastCorrect.ConfirmedPreviewHash);

        // v2 hash triggered by sibling flag or ordered choices; defensive copy
        var sibOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-v2-sib",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m,
                ConfirmSiblingReservationImpact: true
            )
        );
        Assert.True(sibOk.IsSuccess);
        Assert.NotEqual(baseHash, repo.LastCorrect!.RequestHash);

        var mutableList = new List<BrewSessionUsageProjection.ScopedPlanChoice>
        {
            new(pool, planA),
            new(pool, planB),
        };
        var abOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-v2-ab",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m,
                ExplicitAffectedPlanChoices: mutableList
            )
        );
        Assert.True(abOk.IsSuccess);
        var abHash = repo.LastCorrect!.RequestHash;
        var captured = repo.LastCorrect.ExplicitAffectedPlanChoices!;
        mutableList.Clear();
        Assert.Equal(2, captured.Count);
        Assert.Equal(planA, captured[0].BrewPlanId);

        var baOk = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-v2-ba",
                sessionId,
                usageId,
                1L,
                NewAmount: 15m,
                ExplicitAffectedPlanChoices: [new(pool, planB), new(pool, planA)]
            )
        );
        Assert.True(baOk.IsSuccess);
        Assert.NotEqual(abHash, repo.LastCorrect!.RequestHash);
        Assert.NotEqual(baseHash, abHash);
    }

    [Fact]
    public async Task Application_forwards_ConfirmOwnReservationImpact_preserves_unaffected_hashes_and_binds_preview_hash()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);

        // 1. Record: default-false keeps legacy hash unchanged; true forwards flag and changes hash
        var recDefault = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-rec-own-0",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g"
            )
        );
        Assert.True(recDefault.IsSuccess);
        Assert.False(repo.LastRecord!.ConfirmOwnReservationImpact);
        var recDefaultHash = repo.LastRecord.RequestHash;

        var recOwnTrue = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "k-rec-own-1",
                sessionId,
                1L,
                "Tracked",
                packageId,
                10m,
                "g",
                ConfirmOwnReservationImpact: true
            )
        );
        Assert.True(recOwnTrue.IsSuccess);
        Assert.True(repo.LastRecord!.ConfirmOwnReservationImpact);
        Assert.NotEqual(recDefaultHash, repo.LastRecord.RequestHash);

        // 2. Correct: default-false preserves exact v1 hash; true forwards flag and changes hash
        var corrDefault = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-own-0",
                sessionId,
                usageId,
                1L,
                NewAmount: 10m
            )
        );
        Assert.True(corrDefault.IsSuccess);
        Assert.False(repo.LastCorrect!.ConfirmOwnReservationImpact);
        Assert.Equal(
            ComputeExpectedCorrectV1Hash(sessionId, usageId, 1L, 10m),
            repo.LastCorrect.RequestHash
        );

        var corrOwnTrue = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "k-corr-own-1",
                sessionId,
                usageId,
                1L,
                NewAmount: 10m,
                ConfirmOwnReservationImpact: true
            )
        );
        Assert.True(corrOwnTrue.IsSuccess);
        Assert.True(repo.LastCorrect!.ConfirmOwnReservationImpact);
        Assert.NotEqual(
            ComputeExpectedCorrectV1Hash(sessionId, usageId, 1L, 10m),
            repo.LastCorrect.RequestHash
        );

        // 3. Preview hash: false matches omitted (unrelated prior previews remain valid); true differs
        var issued = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var expires = issued.AddMinutes(30);
        var hashOmitted = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewHash(
            ownerId,
            "k-prev",
            "CorrectBrewIngredientUsage",
            "intent-hash",
            sessionId,
            "Brewing",
            1L,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            null,
            false,
            true,
            false,
            [],
            [],
            [],
            issued,
            expires
        );
        var hashFalse = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewHash(
            ownerId,
            "k-prev",
            "CorrectBrewIngredientUsage",
            "intent-hash",
            sessionId,
            "Brewing",
            1L,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            null,
            false,
            true,
            false,
            [],
            [],
            [],
            issued,
            expires,
            requiresOwnReservationConfirmation: false
        );
        var hashTrue = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewHash(
            ownerId,
            "k-prev",
            "CorrectBrewIngredientUsage",
            "intent-hash",
            sessionId,
            "Brewing",
            1L,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            null,
            false,
            true,
            false,
            [],
            [],
            [],
            issued,
            expires,
            requiresOwnReservationConfirmation: true
        );
        Assert.Equal(hashOmitted, hashFalse);
        Assert.NotEqual(hashFalse, hashTrue);
    }

    private static string ComputeExpectedCorrectV1Hash(
        Guid brewSessionId,
        Guid targetUsageId,
        long version,
        decimal newAmount
    )
    {
        using var ms = new MemoryStream();
        WriteStr(ms, "CorrectBrewIngredientUsage:v1");
        WriteStr(ms, brewSessionId.ToString("D"));
        WriteStr(ms, targetUsageId.ToString("D"));
        WriteI64(ms, version);
        ms.WriteByte(0); // expectedUsageConcurrencyVersion
        ms.WriteByte(0); // expectedPackageConcurrencyVersion
        ms.WriteByte(0); // voidUsage
        WriteNullStr(ms, newAmount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ms.WriteByte(0); // replacementInventoryItemId
        ms.WriteByte(0); // expectedReplacementPackageConcurrencyVersion
        Span<byte> zero = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(zero, 0);
        ms.Write(zero); // PlanIngredientId (WriteNullableGuidPatch)
        for (var i = 0; i < 5; i++)
        {
            ms.WriteByte(0); // OriginalName, IngredientKind, ManufacturerName, CountryOfOrigin, Form
        }
        for (var i = 0; i < 4; i++)
        {
            ms.Write(zero); // CropYear, AlphaAcidPercent, ColorEbc, ExtractPercent
        }
        ms.WriteByte(0); // ExtractBasis
        ms.Write(zero); // MoisturePercent
        ms.Write(zero); // ConcentrationPercent
        ms.WriteByte(0); // ConcentrationBasis
        ms.Write(zero); // DensityGPerMl
        ms.WriteByte(0); // GrainState
        ms.Write(zero); // OccurredAt
        ms.WriteByte(0); // Notes
        ms.WriteByte(0); // reason
        ms.WriteByte(0); // confirmCrossPlan
        ms.WriteByte(0); // targetAffectedPlanId
        ms.WriteByte(0); // confirmTerminal
        return Convert.ToHexStringLower(SHA256.HashData(ms.ToArray()));
    }

    private static void WriteStr(MemoryStream ms, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, bytes.Length);
        ms.Write(len);
        ms.Write(bytes);
    }

    private static void WriteNullStr(MemoryStream ms, string value)
    {
        ms.WriteByte(1);
        WriteStr(ms, value);
    }

    [Fact]
    public async Task ExplicitSiblingLineChoices_validates_copies_and_versions_request_hash_for_record_and_correct()
    {
        var repo = new FakeUsageWriteRepo();
        var sut = CreateSut(ownerId, repo);
        var sessionId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var lineA = Guid.NewGuid();
        var lineB = Guid.NewGuid();
        var pool = new BrewSessionUsageProjection.ReservationPoolKey(
            BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
            canonicalId,
            "g"
        );

        // Invalid choices rejected for both Record and Correct
        BrewSessionUsageProjection.ScopedSiblingLineChoice[][] badSets =
        [
            [null!],
            [new(null!, lineA)],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.Package,
                        Guid.Empty,
                        "g"
                    ),
                    lineA
                ),
            ],
            [new(pool, Guid.Empty)],
            [
                new(
                    new(
                        BrewSessionUsageProjection.UsageReservationPoolScope.CanonicalPool,
                        canonicalId,
                        "kg"
                    ),
                    lineA
                ),
            ],
            [new(pool, lineA), new(pool, lineA)],
        ];

        foreach (var bad in badSets)
        {
            var recBad = await sut.RecordIngredientUsageAsync(
                new RecordBrewIngredientUsageCommand(
                    "sib-bad-rec",
                    sessionId,
                    1L,
                    "Tracked",
                    pkgId,
                    10m,
                    "g",
                    ExplicitSiblingLineChoices: bad
                )
            );
            Assert.False(recBad.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, recBad.Error!.Kind);
            Assert.Equal("ExplicitSiblingLineChoices", recBad.Error.Field);

            var corBad = await sut.CorrectIngredientUsageAsync(
                new CorrectBrewIngredientUsageCommand(
                    "sib-bad-cor",
                    sessionId,
                    usageId,
                    1L,
                    NewAmount: 10m,
                    ExplicitSiblingLineChoices: bad
                )
            );
            Assert.False(corBad.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidRequest, corBad.Error!.Kind);
            Assert.Equal("ExplicitSiblingLineChoices", corBad.Error.Field);
        }

        // Empty vs null preserves historical request hash; non-empty changes hash and copies defensively
        var recNull = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "sib-rec-1",
                sessionId,
                1L,
                "Tracked",
                pkgId,
                10m,
                "g"
            )
        );
        Assert.True(recNull.IsSuccess);
        var hashRecNull = repo.LastRecord!.RequestHash;

        var recEmpty = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "sib-rec-1",
                sessionId,
                1L,
                "Tracked",
                pkgId,
                10m,
                "g",
                ExplicitSiblingLineChoices: []
            )
        );
        Assert.True(recEmpty.IsSuccess);
        Assert.Equal(hashRecNull, repo.LastRecord!.RequestHash);

        var mutableList = new List<BrewSessionUsageProjection.ScopedSiblingLineChoice>
        {
            new(pool, lineA),
        };
        var recA = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "sib-rec-2",
                sessionId,
                1L,
                "Tracked",
                pkgId,
                10m,
                "g",
                ExplicitSiblingLineChoices: mutableList
            )
        );
        Assert.True(recA.IsSuccess);
        var hashRecA = repo.LastRecord!.RequestHash;
        mutableList.Add(new(pool, lineB));
        Assert.Single(repo.LastRecord.ExplicitSiblingLineChoices!);
        Assert.NotEqual(hashRecNull, hashRecA);

        var recB = await sut.RecordIngredientUsageAsync(
            new RecordBrewIngredientUsageCommand(
                "sib-rec-2",
                sessionId,
                1L,
                "Tracked",
                pkgId,
                10m,
                "g",
                ExplicitSiblingLineChoices: [new(pool, lineB)]
            )
        );
        Assert.True(recB.IsSuccess);
        Assert.NotEqual(hashRecA, repo.LastRecord!.RequestHash);

        // Correct hash parity and differentiation
        var corNull = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "sib-cor-1",
                sessionId,
                usageId,
                1L,
                NewAmount: 10m
            )
        );
        Assert.True(corNull.IsSuccess);
        var hashCorNull = repo.LastCorrect!.RequestHash;

        var corA = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "sib-cor-2",
                sessionId,
                usageId,
                1L,
                NewAmount: 10m,
                ExplicitSiblingLineChoices: [new(pool, lineA)]
            )
        );
        Assert.True(corA.IsSuccess);
        var hashCorA = repo.LastCorrect!.RequestHash;
        Assert.NotEqual(hashCorNull, hashCorA);

        var corB = await sut.CorrectIngredientUsageAsync(
            new CorrectBrewIngredientUsageCommand(
                "sib-cor-2",
                sessionId,
                usageId,
                1L,
                NewAmount: 10m,
                ExplicitSiblingLineChoices: [new(pool, lineB)]
            )
        );
        Assert.True(corB.IsSuccess);
        Assert.NotEqual(hashCorA, repo.LastCorrect!.RequestHash);
    }

    private static void WriteI64(MemoryStream ms, long value)
    {
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buf, value);
        ms.Write(buf);
    }
}
