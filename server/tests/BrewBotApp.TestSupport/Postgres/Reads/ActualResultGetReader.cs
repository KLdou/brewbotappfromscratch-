namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class ActualResultGetReader : IActualResultGetReader
{
    public async Task<ReadDatabaseIdentity> ValidateAsync(
        ReadTestDatabaseSettings settings,
        ReadDatabaseManifest expectedManifest,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(expectedManifest);

        await using var readDb = new ReadTestDatabase(settings, expectedManifest);
        return await readDb.ValidateAsync(cancellationToken);
    }
}
