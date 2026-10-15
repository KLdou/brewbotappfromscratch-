namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record BrewPlanFixtureUpdateOptions(
    string SettingsFile,
    string EnvFile,
    string EvidenceDirectory,
    string? RegistryDirectory = null,
    bool Recover = false
);
