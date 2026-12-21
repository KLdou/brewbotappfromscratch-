using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewActualResultHashTests
{
    private static readonly Guid sessionId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid otherSessionId = Guid.Parse(
        "00000000-0000-0000-0000-000000000002"
    );

    [Fact]
    public void ComputeRecalculateHash_matches_independent_85_byte_sha256_vector_ignores_idempotency_key_and_distinguishes_every_field()
    {
        var cmd = new RecalculateBrewActualResultCommand("key-a", sessionId, 7L);

        var actualHash = BrewActualResultHash.ComputeRecalculateHash(cmd);

        Assert.Equal(
            "c92ca27ae8293a0945bc69ff2334433aa771333cf75402acb9779622ecc836b4",
            actualHash
        );
        Assert.Matches("^[0-9a-f]{64}$", actualHash);

        // Independent 85-byte binary encoding verification
        using var ms = new MemoryStream();
        WriteLengthPrefixedUtf8(ms, "brew-actual-result-recalculate:v1");
        WriteLengthPrefixedUtf8(ms, sessionId.ToString("D"));
        WriteInt64BigEndian(ms, 7L);
        Assert.Equal(85, ms.Length);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(ms.ToArray())), actualHash);

        // Invariant to IdempotencyKey
        Assert.Equal(
            actualHash,
            BrewActualResultHash.ComputeRecalculateHash(cmd with { IdempotencyKey = "key-b" })
        );

        // Sensitive to BrewSessionId and ExpectedSessionConcurrencyVersion
        Assert.NotEqual(
            actualHash,
            BrewActualResultHash.ComputeRecalculateHash(cmd with { BrewSessionId = otherSessionId })
        );
        Assert.NotEqual(
            actualHash,
            BrewActualResultHash.ComputeRecalculateHash(
                cmd with
                {
                    ExpectedSessionConcurrencyVersion = 8L,
                }
            )
        );
        Assert.NotEqual(
            actualHash,
            BrewActualResultHash.ComputeRecalculateHash(
                cmd with
                {
                    ExpectedSessionConcurrencyVersion = long.MaxValue,
                }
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
