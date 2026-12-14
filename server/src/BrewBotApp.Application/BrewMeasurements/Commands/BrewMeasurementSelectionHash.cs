using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public static class BrewMeasurementSelectionHash
{
    public static string ComputeChangeSelectionHash(
        ChangeBrewMeasurementSelectionCommand normalizedCommand
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementSelectionChange:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteString(normalizedCommand.Role);
        writer.WriteString(normalizedCommand.Action);
        writer.WriteGuid(normalizedCommand.MeasurementId);
        writer.WriteGuid(normalizedCommand.ExpectedCurrentRevisionId);
        writer.WriteNullableString(normalizedCommand.ConfirmedPreviewHash);
        return writer.ComputeHexHash();
    }

    public static string ComputeCorrectHash(CorrectBrewMeasurementCommand normalizedCommand)
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementCorrect:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteGuid(normalizedCommand.MeasurementId);
        writer.WriteGuid(normalizedCommand.ExpectedCurrentRevisionId);
        return writer.ComputeHexHash();
    }

    public static string ComputeSelectionPreviewHash(
        Guid ownerId,
        ChangeBrewMeasurementSelectionCommand normalizedCommand,
        long currentSessionConcurrencyVersion,
        Guid currentSelectionId,
        long currentSelectionConcurrencyVersion,
        long currentMeasurementConcurrencyVersion,
        BrewMeasurementSelectionSnapshot currentSelection,
        long? proposedMeasurementConcurrencyVersion,
        BrewMeasurementSelectionSnapshot? proposedSelection,
        Guid? dependentSelectionId,
        long? dependentSelectionConcurrencyVersion,
        Guid? dependentMeasurementId,
        long? dependentMeasurementConcurrencyVersion,
        Guid? dependentRevisionId,
        int? dependentRevisionNumber,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);
        ArgumentNullException.ThrowIfNull(currentSelection);
        ArgumentNullException.ThrowIfNull(consequenceCodes);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementSelectionPreview:v2");
        writer.WriteGuid(ownerId);
        writer.WriteString(normalizedCommand.IdempotencyKey);
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteString(normalizedCommand.Role);
        writer.WriteString(normalizedCommand.Action);
        writer.WriteGuid(normalizedCommand.MeasurementId);
        writer.WriteGuid(normalizedCommand.ExpectedCurrentRevisionId);
        writer.WriteInt64(currentSessionConcurrencyVersion);
        writer.WriteGuid(currentSelectionId);
        writer.WriteInt64(currentSelectionConcurrencyVersion);
        writer.WriteInt64(currentMeasurementConcurrencyVersion);
        WriteSelectionSnapshot(writer, currentSelection);
        writer.WriteNullableInt64(proposedMeasurementConcurrencyVersion);
        if (proposedSelection is null)
        {
            writer.WriteByte(0);
        }
        else
        {
            writer.WriteByte(1);
            WriteSelectionSnapshot(writer, proposedSelection);
        }

        writer.WriteNullableGuid(dependentSelectionId);
        writer.WriteNullableInt64(dependentSelectionConcurrencyVersion);
        writer.WriteNullableGuid(dependentMeasurementId);
        writer.WriteNullableInt64(dependentMeasurementConcurrencyVersion);
        writer.WriteNullableGuid(dependentRevisionId);
        writer.WriteNullableInt32(dependentRevisionNumber);

        writer.WriteNullableGuid(currentCalculationId);
        writer.WriteInt32(consequenceCodes.Count);
        foreach (var code in consequenceCodes)
        {
            writer.WriteString(code);
        }

        writer.WriteInt64(issuedAtUtc.ToUniversalTime().Ticks);
        writer.WriteInt64(expiresAtUtc.ToUniversalTime().Ticks);
        return writer.ComputeHexHash();
    }

    private static void WriteSelectionSnapshot(
        HashWriter writer,
        BrewMeasurementSelectionSnapshot snapshot
    )
    {
        writer.WriteGuid(snapshot.MeasurementId);
        writer.WriteGuid(snapshot.RevisionId);
        writer.WriteInt32(snapshot.RevisionNumber);
        writer.WriteString(snapshot.Kind);
        writer.WriteDecimal(snapshot.RawValue);
        writer.WriteString(snapshot.RawUnit);
        writer.WriteString(snapshot.Method);
        writer.WriteString(snapshot.Stage);
        writer.WriteString(snapshot.FermentationContext);
    }

    private sealed class HashWriter
    {
        private readonly MemoryStream buffer = new();

        public void WriteByte(byte value) => this.buffer.WriteByte(value);

        public void WriteString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            this.WriteInt32(bytes.Length);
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

        public void WriteNullableInt32(int? value)
        {
            if (!value.HasValue)
            {
                this.buffer.WriteByte(0);
                return;
            }

            this.buffer.WriteByte(1);
            this.WriteInt32(value.Value);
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

        public void WriteNullableGuid(Guid? value)
        {
            if (!value.HasValue)
            {
                this.buffer.WriteByte(0);
                return;
            }

            this.buffer.WriteByte(1);
            this.WriteGuid(value.Value);
        }

        public void WriteDecimal(decimal value) => this.WriteString(FormatCanonicalDecimal(value));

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
}
