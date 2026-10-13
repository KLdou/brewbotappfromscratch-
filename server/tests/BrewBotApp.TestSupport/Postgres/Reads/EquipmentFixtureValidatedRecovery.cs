namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentFixtureValidatedRecovery(
    EquipmentFixtureRecoveryRecord Marker,
    ReadDatabaseRegistryEntry BaselineEntry,
    ReadDatabaseRegistryEntry StageEntry,
    ReadDatabaseRegistryEntry RegistryEntry
);
