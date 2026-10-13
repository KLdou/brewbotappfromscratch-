namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IEquipmentFixtureMetadataStore
{
    Task<EquipmentFixtureValidatedRecovery> ReadValidatedRecoveryAsync(
        string registryDirectory,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    );

    Task TransitionAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry currentEntry,
        string newFixtureSha256,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    );

    Task<bool> RecoverInterruptedTransitionAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry currentEntry,
        string newFixtureSha256,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    );
}
