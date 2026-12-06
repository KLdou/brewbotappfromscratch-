using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Account.Models.Commands;

namespace BrewBotApp.Application.Account;

internal sealed class AccountRequestHashWriter
{
    private readonly MemoryStream buffer = new();

    public void WriteString(string value)
    {
        var byteCount = Encoding.UTF8.GetByteCount(value);
        this.WriteInt32(byteCount);
        var bytes = Encoding.UTF8.GetBytes(value);
        this.buffer.Write(bytes, 0, bytes.Length);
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

    public void WriteStringPatch(AccountFieldPatch<string> patch)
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

    public void WriteGuidPatch(AccountFieldPatch<Guid?> patch)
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

    public void WriteBoolPatch(AccountFieldPatch<bool?> patch)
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
        this.buffer.WriteByte(patch.Value.Value ? (byte)1 : (byte)0);
    }

    public void WriteInt32Patch(AccountFieldPatch<int?> patch)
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
        this.WriteInt32(patch.Value.Value);
    }

    public string ComputeHexDigest()
    {
        var hash = SHA256.HashData(this.buffer.ToArray());
        return Convert.ToHexStringLower(hash);
    }

    private void WriteInt32(int value)
    {
        Span<byte> scratch = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(scratch, value);
        this.buffer.Write(scratch);
    }
}
