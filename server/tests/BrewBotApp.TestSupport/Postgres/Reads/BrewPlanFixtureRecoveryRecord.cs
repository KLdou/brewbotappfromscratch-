namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record BrewPlanFixtureRecoveryRecord(
    ReadDatabaseRegistryEntry Baseline,
    string TargetFixtureSha256,
    string EvidenceDirectory,
    bool OriginalReaderCanLogin,
    IReadOnlyDictionary<string, string> ImageSha256
);
