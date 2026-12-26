namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class SessionAnalysisFixtureIds
{
    public static readonly Guid KnowledgeDoc = Guid.Parse("00000051-0000-0000-0000-000000000001");
    public static readonly Guid KnowledgeDocVersion = Guid.Parse(
        "00000052-0000-0000-0000-000000000001"
    );

    public static readonly Guid RefPilsner1 = Guid.Parse("00000053-0000-0000-0000-000000000001");
    public static readonly Guid RefPilsner2 = Guid.Parse("00000053-0000-0000-0000-000000000002");

    public static readonly Guid OpNullCanonicalUsage = Guid.Parse(
        "00000054-0000-0000-0000-000000000001"
    );
    public static readonly Guid OpV1CorrectionEvent = Guid.Parse(
        "00000054-0000-0000-0000-000000000002"
    );

    public static readonly Guid UsageNullCanonical = Guid.Parse(
        "00000055-0000-0000-0000-000000000001"
    );
    public static readonly Guid UsageRevNullCanonical = Guid.Parse(
        "00000056-0000-0000-0000-000000000001"
    );
    public static readonly Guid UsageRevNullCanonicalV2 = Guid.Parse(
        "00000056-0000-0000-0000-000000000002"
    );

    public static readonly Guid EventLegacyCorrection = Guid.Parse(
        "00000057-0000-0000-0000-000000000001"
    );
    public static readonly Guid EventV1Correction = Guid.Parse(
        "00000057-0000-0000-0000-000000000002"
    );

    // Existing OwnerA usage 1 (BrewSessionDetailFixtureData) corrected by Op 2 (Rev 1 -> Rev 2)
    public static readonly Guid ExistingCorrectedUsage = Guid.Parse(
        "0000002f-0000-0000-0000-000000000001"
    );
    public static readonly Guid ExistingCorrectedUsageRev1 = Guid.Parse(
        "00000030-0000-0000-0000-000000000001"
    );
    public static readonly Guid ExistingCorrectedUsageRev2 = Guid.Parse(
        "00000030-0000-0000-0000-000000000002"
    );
    public static readonly Guid ExistingCorrectUsageOperation = Guid.Parse(
        "00000031-0000-0000-0000-000000000002"
    );
}
