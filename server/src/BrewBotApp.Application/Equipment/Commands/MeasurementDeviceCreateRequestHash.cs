namespace BrewBotApp.Application.Equipment.Commands;

internal static class MeasurementDeviceCreateRequestHash
{
    public static string Compute(
        string kind,
        Guid? equipmentId,
        string? name,
        string? operationalStatus,
        string? statusNote,
        string? equipmentNotes,
        decimal? rawOffset,
        string? offsetUnit,
        decimal? calibrationTemperatureC,
        decimal? wortCorrectionFactor,
        string? notes
    )
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("CreateMeasurementDevice:v1");
        writer.WriteString(kind);
        writer.WriteNullableString(equipmentId?.ToString("D"));
        writer.WriteNullableString(name);
        writer.WriteNullableString(operationalStatus);
        writer.WriteNullableString(statusNote);
        writer.WriteNullableString(equipmentNotes);
        writer.WriteNullableDecimal(rawOffset);
        writer.WriteNullableString(offsetUnit);
        writer.WriteNullableDecimal(calibrationTemperatureC);
        writer.WriteNullableDecimal(wortCorrectionFactor);
        writer.WriteNullableString(notes);
        return writer.ComputeHexDigest();
    }
}
