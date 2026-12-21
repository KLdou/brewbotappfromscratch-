using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionBoilStepHashTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid stepId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid otherStepId = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid planId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planRevisionId = Guid.Parse(
        "33333333-3333-3333-3333-333333333333"
    );
    private static readonly Guid calcId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset issuedAt = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Request_hash_matches_independent_140_byte_sha256_vector_ignores_idempotency_key_and_distinguishes_every_field()
    {
        var cmd = new ChangeBrewSessionBoilStepCommand(
            "key-a",
            sessionId,
            7L,
            "Set",
            stepId,
            3L,
            ConfirmedPreviewHash: null
        );

        var actualHash = BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd);
        Assert.Equal(
            "21f93d4b011c29512d940dd9428de4a3b4430285d26a5b17ffc70a1c193e281a",
            actualHash
        );

        // Independent binary encoding verification (140 bytes)
        using var ms = new MemoryStream();
        WriteLengthPrefixedUtf8(ms, "brew-session-boil-step-change:v1");
        WriteLengthPrefixedUtf8(ms, sessionId.ToString("D"));
        WriteInt64BigEndian(ms, 7L);
        WriteLengthPrefixedUtf8(ms, "Set");
        WriteLengthPrefixedUtf8(ms, stepId.ToString("D"));
        WriteInt64BigEndian(ms, 3L);
        ms.WriteByte(0);
        Assert.Equal(140, ms.Length);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(ms.ToArray())), actualHash);

        // Ignores IdempotencyKey
        Assert.Equal(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd with { IdempotencyKey = "key-b" })
        );

        // Distinguishes every significant field
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(
                cmd with
                {
                    BrewSessionId = otherStepId,
                }
            )
        );
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(
                cmd with
                {
                    ExpectedSessionConcurrencyVersion = 8L,
                }
            )
        );
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd with { Action = "Clear" })
        );
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd with { StepId = otherStepId })
        );
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(
                cmd with
                {
                    ExpectedStepConcurrencyVersion = 4L,
                }
            )
        );
        Assert.NotEqual(
            actualHash,
            BrewSessionBoilStepHash.ComputeChangeBoilStepHash(
                cmd with
                {
                    ConfirmedPreviewHash = new string('a', 64),
                }
            )
        );
    }

    [Fact]
    public void Preview_hash_binds_owner_key_intent_plan_revision_both_snapshots_calc_consequences_and_timestamps()
    {
        var cmd = new ChangeBrewSessionBoilStepCommand(
            "boil-preview-1",
            sessionId,
            7L,
            "Set",
            otherStepId,
            4L
        );
        var current = new BrewSessionBoilStepSnapshot(
            stepId,
            3L,
            "Timed",
            "Boil 60m",
            "Completed",
            issuedAt.AddHours(-2),
            issuedAt.AddHours(-1)
        );
        var proposed = new BrewSessionBoilStepSnapshot(
            otherStepId,
            4L,
            "Timed",
            "Boil 90m",
            "Active",
            issuedAt.AddMinutes(-30),
            null
        );
        var expiresAt = issuedAt.AddMinutes(30);
        IReadOnlyList<string> codes =
        [
            "BoilStepReplaced",
            "CurrentCalculationCleared",
            "BoilIntervalChangedAffectsHopAdditionsAndTinsethIbu",
        ];

        var baseHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            cmd,
            7L,
            planId,
            planRevisionId,
            current,
            proposed,
            calcId,
            codes,
            issuedAt,
            expiresAt
        );
        Assert.Matches("^[0-9a-f]{64}$", baseHash);
        Assert.NotEqual(BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd), baseHash);

        // Equivalent UTC vs non-zero offset timestamps produce identical hash
        var offsetTime = issuedAt.ToOffset(TimeSpan.FromHours(3));
        var offsetCurrent = current with
        {
            ActualStartAt = current.ActualStartAt!.Value.ToOffset(TimeSpan.FromHours(3)),
            ActualEndAt = current.ActualEndAt!.Value.ToOffset(TimeSpan.FromHours(-5)),
        };
        Assert.Equal(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                offsetCurrent,
                proposed,
                calcId,
                codes,
                offsetTime,
                expiresAt.ToOffset(TimeSpan.FromHours(3))
            )
        );

        // Distinguishes every field
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                Guid.NewGuid(),
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd with
                {
                    IdempotencyKey = "other-key",
                },
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd with
                {
                    ExpectedSessionConcurrencyVersion = 8L,
                },
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                8L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                Guid.NewGuid(),
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                Guid.NewGuid(),
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current with
                {
                    NameSnapshot = "Boil 60m v2",
                },
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current with
                {
                    ActualEndAt = null,
                },
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                null,
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed with
                {
                    Status = "Completed",
                },
                calcId,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                null,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                [codes[1], codes[0], codes[2]],
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                [codes[0], codes[1]],
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt.AddMicroseconds(1),
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                cmd,
                7L,
                planId,
                planRevisionId,
                current,
                proposed,
                calcId,
                codes,
                issuedAt,
                expiresAt.AddMicroseconds(1)
            )
        );
    }

    private static void WriteLengthPrefixedUtf8(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, bytes.Length);
        stream.Write(len);
        stream.Write(bytes);
    }

    private static void WriteInt64BigEndian(Stream stream, long value)
    {
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buf, value);
        stream.Write(buf);
    }
}
