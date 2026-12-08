using BrewBotApp.Application.Equipment.Models.Commands;

namespace BrewBotApp.Application.Equipment.Commands;

internal static class EquipmentUpdateRequestHash
{
    public static string Compute(
        Guid equipmentId,
        long expectedConcurrencyVersion,
        EquipmentFieldPatch<string> name,
        EquipmentFieldPatch<string> operationalStatus,
        EquipmentFieldPatch<string> statusNote,
        EquipmentFieldPatch<decimal?> capacityMl,
        EquipmentFieldPatch<decimal?> workingMinMl,
        EquipmentFieldPatch<decimal?> workingRecommendedMl,
        EquipmentFieldPatch<decimal?> workingMaxMl,
        EquipmentFieldPatch<decimal?> fermentationMaxMl,
        EquipmentFieldPatch<decimal?> boilOffMlPerHour,
        EquipmentFieldPatch<string> notes
    )
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("UpdateEquipment:v1");
        writer.WriteString(equipmentId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(name);
        writer.WriteStringPatch(operationalStatus);
        writer.WriteStringPatch(statusNote);
        writer.WriteDecimalPatch(capacityMl);
        writer.WriteDecimalPatch(workingMinMl);
        writer.WriteDecimalPatch(workingRecommendedMl);
        writer.WriteDecimalPatch(workingMaxMl);
        writer.WriteDecimalPatch(fermentationMaxMl);
        writer.WriteDecimalPatch(boilOffMlPerHour);
        writer.WriteStringPatch(notes);
        return writer.ComputeHexDigest();
    }
}
