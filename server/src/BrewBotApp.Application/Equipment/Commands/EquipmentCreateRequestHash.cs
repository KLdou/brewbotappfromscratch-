namespace BrewBotApp.Application.Equipment.Commands;

internal static class EquipmentCreateRequestHash
{
    public static string Compute(
        string kind,
        string name,
        string operationalStatus,
        string? statusNote,
        decimal? capacityMl,
        decimal? workingMinMl,
        decimal? workingRecommendedMl,
        decimal? workingMaxMl,
        decimal? fermentationMaxMl,
        decimal? boilOffMlPerHour,
        string? notes,
        IReadOnlyList<int> powerWatts
    )
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("CreateEquipment:v1");
        writer.WriteString(kind);
        writer.WriteString(name);
        writer.WriteString(operationalStatus);
        writer.WriteNullableString(statusNote);
        writer.WriteNullableDecimal(capacityMl);
        writer.WriteNullableDecimal(workingMinMl);
        writer.WriteNullableDecimal(workingRecommendedMl);
        writer.WriteNullableDecimal(workingMaxMl);
        writer.WriteNullableDecimal(fermentationMaxMl);
        writer.WriteNullableDecimal(boilOffMlPerHour);
        writer.WriteNullableString(notes);
        writer.WriteInt32List(powerWatts);
        return writer.ComputeHexDigest();
    }
}
