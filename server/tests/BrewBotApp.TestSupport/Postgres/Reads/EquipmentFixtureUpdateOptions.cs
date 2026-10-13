namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentFixtureUpdateOptions(
    string EnvFile,
    string SettingsFile,
    string PreviousManifestPath,
    string EvidenceDirectory,
    string? RegistryDirectory = null,
    bool Recover = false
);
