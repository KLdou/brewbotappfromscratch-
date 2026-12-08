using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.WaterChemistry.Models.Commands;

namespace BrewBotApp.Application.WaterChemistry;

internal sealed class WaterProfileRequestHashWriter
{
    private readonly MemoryStream buffer = new();

    public void WriteString(string value)
    {
        var byteCount = Encoding.UTF8.GetByteCount(value);
        this.WriteInt32(byteCount);
        var bytes = Encoding.UTF8.GetBytes(value);
        this.buffer.Write(bytes, 0, bytes.Length);
    }

    public void WriteNullableString(string? value)
    {
        if (value is null)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteString(value);
    }

    public void WriteInt32(int value)
    {
        Span<byte> scratch = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(scratch, value);
        this.buffer.Write(scratch);
    }

    public void WriteInt64(long value)
    {
        Span<byte> scratch = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(scratch, value);
        this.buffer.Write(scratch);
    }

    public void WriteNullableDecimal(decimal? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteString(FormatCanonicalDecimal(value.Value));
    }

    public void WriteNullableGuid(Guid? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteString(value.Value.ToString("D"));
    }

    public void WriteStringPatch(WaterProfileFieldPatch<string> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (patch.Value is null)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteString(patch.Value);
    }

    public void WriteDecimalPatch(WaterProfileFieldPatch<decimal?> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteString(FormatCanonicalDecimal(patch.Value.Value));
    }

    public void WriteGuidPatch(WaterProfileFieldPatch<Guid?> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteString(patch.Value.Value.ToString("D"));
    }

    public string ComputeHexDigest()
    {
        var hash = SHA256.HashData(this.buffer.ToArray());
        return Convert.ToHexStringLower(hash);
    }

    private static string FormatCanonicalDecimal(decimal value)
    {
        var rounded = Math.Round(value, 6, MidpointRounding.AwayFromZero);
        return rounded.ToString("0.######", CultureInfo.InvariantCulture);
    }
}
