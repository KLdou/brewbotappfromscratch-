using BrewBotApp.Application.Equipment.Models.Commands;

namespace BrewBotApp.Application.Equipment.Commands;

internal static class MeasurementDeviceUpdateRequestHash
{
    public static string Compute(
        Guid measurementDeviceId,
        long expectedConcurrencyVersion,
        EquipmentFieldPatch<string> kind,
        EquipmentFieldPatch<decimal?> rawOffset,
        EquipmentFieldPatch<string> offsetUnit,
        EquipmentFieldPatch<decimal?> calibrationTemperatureC,
        EquipmentFieldPatch<decimal?> wortCorrectionFactor,
        EquipmentFieldPatch<string> notes
    )
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("UpdateMeasurementDevice:v1");
        writer.WriteString(measurementDeviceId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(kind);
        writer.WriteDecimalPatch(rawOffset);
        writer.WriteStringPatch(offsetUnit);
        writer.WriteDecimalPatch(calibrationTemperatureC);
        writer.WriteDecimalPatch(wortCorrectionFactor);
        writer.WriteStringPatch(notes);
        return writer.ComputeHexDigest();
    }
}
