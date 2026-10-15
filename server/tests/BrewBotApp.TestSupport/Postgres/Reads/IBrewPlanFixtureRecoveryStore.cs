namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanFixtureRecoveryStore
{
    Task<BrewPlanFixtureRecoveryRecord> PrepareAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        ReadDatabaseRegistryEntry baseline,
        CancellationToken cancellationToken = default
    );
    Task<BrewPlanFixtureRecoveryRecord> ReadValidatedAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    );
    Task PublishAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        BrewPlanFixtureDataState state,
        CancellationToken cancellationToken = default
    );
    Task CompleteAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        BrewPlanFixtureDataState state,
        CancellationToken cancellationToken = default
    );
}
