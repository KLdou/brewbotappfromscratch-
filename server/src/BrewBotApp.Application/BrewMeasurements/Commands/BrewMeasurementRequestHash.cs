using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public static class BrewMeasurementRequestHash
{
    public static string ComputeRecordHash(RecordBrewMeasurementCommand normalizedCommand)
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementRecord:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        WriteObservation(writer, normalizedCommand.Observation);
        return writer.ComputeHexHash();
    }

    public static string ComputeReviseHash(ReviseBrewMeasurementCommand normalizedCommand)
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementRevise:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteGuid(normalizedCommand.MeasurementId);
        writer.WriteGuid(normalizedCommand.ExpectedCurrentRevisionId);
        WriteReplacement(writer, normalizedCommand.Observation);
        writer.WriteNullableString(normalizedCommand.ConfirmedPreviewHash);
        return writer.ComputeHexHash();
    }

    public static string ComputeRevisePreviewHash(
        Guid ownerId,
        ReviseBrewMeasurementCommand normalizedCommand,
        long currentSessionConcurrencyVersion,
        long currentMeasurementConcurrencyVersion,
        Guid currentRevisionId,
        int currentRevisionNumber,
        BrewObservationSnapshot currentSnapshot,
        BrewObservationSnapshot proposedSnapshot,
        IReadOnlyList<BrewMeasurementSelectedRoleState> sortedRoleStates,
        BrewMeasurementDependencyBinding dependency,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);
        ArgumentNullException.ThrowIfNull(currentSnapshot);
        ArgumentNullException.ThrowIfNull(proposedSnapshot);
        ArgumentNullException.ThrowIfNull(sortedRoleStates);
        ArgumentNullException.ThrowIfNull(dependency);
        ArgumentNullException.ThrowIfNull(consequenceCodes);

        var writer = new HashWriter();
        writer.WriteString("BrewMeasurementRevisePreview:v3");
        writer.WriteGuid(ownerId);
        writer.WriteString(normalizedCommand.IdempotencyKey);
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteGuid(normalizedCommand.MeasurementId);
        writer.WriteGuid(normalizedCommand.ExpectedCurrentRevisionId);
        WriteReplacement(writer, normalizedCommand.Observation);
        writer.WriteInt64(currentSessionConcurrencyVersion);
        writer.WriteInt64(currentMeasurementConcurrencyVersion);
        writer.WriteGuid(currentRevisionId);
        writer.WriteInt32(currentRevisionNumber);
        WriteSnapshot(writer, currentSnapshot);
        WriteSnapshot(writer, proposedSnapshot);
        writer.WriteInt32(sortedRoleStates.Count);
        foreach (var roleState in sortedRoleStates)
        {
            writer.WriteString(roleState.Role);
            writer.WriteGuid(roleState.SelectionId);
            writer.WriteInt64(roleState.SelectionConcurrencyVersion);
        }

        writer.WriteString(dependency.DependencyKind);
        writer.WriteNullableString(dependency.Role);
        writer.WriteNullableGuid(dependency.SelectionId);
        writer.WriteNullableInt64(dependency.SelectionConcurrencyVersion);
        writer.WriteNullableGuid(dependency.MeasurementId);
        writer.WriteNullableInt64(dependency.MeasurementConcurrencyVersion);
        writer.WriteNullableGuid(dependency.RevisionId);
        writer.WriteNullableInt32(dependency.RevisionNumber);
        writer.WriteNullableString(dependency.Method);
        writer.WriteNullableString(dependency.FermentationContext);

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

    private static void WriteReplacement(HashWriter writer, BrewObservationReplacement observation)
    {
        writer.WriteString(observation.Kind);
        writer.WriteDecimal(observation.RawValue);
        writer.WriteDateOnly(observation.ObservedOn);
        writer.WriteNullableString(observation.RawUnit);
        writer.WriteNullableString(observation.Method);
        writer.WriteNullableGuid(observation.DeviceId);
        writer.WriteNullableString(observation.ObservedTimeZone);
        writer.WriteNullableUtcDateTimeOffset(observation.ObservedAt);
        writer.WriteString(observation.Stage);
        writer.WriteNullableGuid(observation.StepId);
        writer.WriteString(observation.FermentationContext);
        writer.WriteNullableDecimal(observation.TemperatureC);
        writer.WriteNullableString(observation.Notes);
    }

    private static void WriteObservation(HashWriter writer, BrewObservationInput observation)
    {
        writer.WriteString(observation.Kind);
        writer.WriteDecimal(observation.RawValue);
        writer.WriteDateOnly(observation.ObservedOn);
        writer.WriteNullableString(observation.RawUnit);
        writer.WriteNullableString(observation.Method);
        writer.WriteNullableGuid(observation.DeviceId);
        writer.WriteNullableString(observation.ObservedTimeZone);
        writer.WriteNullableUtcDateTimeOffset(observation.ObservedAt);
        writer.WriteString(observation.Stage);
        writer.WriteNullableGuid(observation.StepId);
        writer.WriteString(observation.FermentationContext);
        writer.WriteNullableDecimal(observation.TemperatureC);
        writer.WriteNullableString(observation.Notes);
    }

    private static void WriteSnapshot(HashWriter writer, BrewObservationSnapshot snapshot)
    {
        writer.WriteString(snapshot.Kind);
        writer.WriteDecimal(snapshot.RawValue);
        writer.WriteString(snapshot.RawUnit);
        writer.WriteString(snapshot.Stage);
        writer.WriteNullableGuid(snapshot.StepId);
        writer.WriteString(snapshot.Method);
        writer.WriteNullableGuid(snapshot.DeviceId);
        writer.WriteNullableString(snapshot.DeviceNameSnapshot);
        writer.WriteNullableDecimal(snapshot.TemperatureC);
        writer.WriteDateOnly(snapshot.ObservedOn);
        writer.WriteNullableUtcDateTimeOffset(snapshot.ObservedAt);
        writer.WriteString(snapshot.ObservedTimeZone);
        writer.WriteString(snapshot.TimePrecision);
        writer.WriteString(snapshot.FermentationContext);
        writer.WriteNullableDecimal(snapshot.InstrumentOffset);
        writer.WriteNullableString(snapshot.InstrumentOffsetUnit);
        writer.WriteNullableDecimal(snapshot.CalibrationTemperatureC);
        writer.WriteNullableDecimal(snapshot.WortCorrectionFactor);
        writer.WriteNullableString(snapshot.Notes);
    }

    private sealed class HashWriter
    {
        private readonly MemoryStream buffer = new();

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

        public void WriteDateOnly(DateOnly value) => this.WriteInt32(value.DayNumber);

        public void WriteDecimal(decimal value) => this.WriteString(FormatCanonicalDecimal(value));

        public void WriteNullableDecimal(decimal? value)
        {
            if (!value.HasValue)
            {
                this.buffer.WriteByte(0);
                return;
            }

            this.buffer.WriteByte(1);
            this.WriteDecimal(value.Value);
        }

        public void WriteNullableUtcDateTimeOffset(DateTimeOffset? value)
        {
            if (!value.HasValue)
            {
                this.buffer.WriteByte(0);
                return;
            }

            this.buffer.WriteByte(1);
            var utc = value.Value.ToUniversalTime();
            this.WriteInt64(utc.Ticks);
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
}
