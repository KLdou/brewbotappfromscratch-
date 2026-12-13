using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions;

internal sealed class BrewSessionRequestHashWriter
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

    public void WriteBool(bool value) => this.buffer.WriteByte(value ? (byte)1 : (byte)0);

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

    public void WriteNullableInt64(long? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteInt64(value.Value);
    }

    public void WriteGuid(Guid value) => this.WriteString(value.ToString("D"));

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

    public void WriteNullableUtcDateTimeOffset(DateTimeOffset? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        var truncated = BrewSessionValidation.NormalizeUtcToMicroseconds(value.Value);
        this.WriteInt64(truncated.Ticks);
    }

    public void WriteNullableStringPatch(BrewSessionFieldPatch<string?> patch)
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

    public void WriteDateTimeOffsetPatch(BrewSessionFieldPatch<DateTimeOffset> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        var truncated = BrewSessionValidation.NormalizeUtcToMicroseconds(patch.Value);
        this.WriteInt64(truncated.Ticks);
    }

    public string ComputeHexHash()
    {
        var hash = SHA256.HashData(this.buffer.ToArray());
        return Convert.ToHexStringLower(hash);
    }

    private static string FormatCanonicalDecimal(decimal value)
    {
        var normalized = value == 0m ? 0m : value;
        var raw = normalized.ToString(CultureInfo.InvariantCulture);
        if (!raw.Contains('.', StringComparison.Ordinal))
        {
            return raw;
        }

        var trimmed = raw.TrimEnd('0').TrimEnd('.');
        return trimmed.Length == 0 || trimmed == "-0" ? "0" : trimmed;
    }
}
