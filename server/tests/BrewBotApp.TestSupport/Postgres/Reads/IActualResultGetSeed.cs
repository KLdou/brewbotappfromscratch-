using BrewBotApp.Infrastructure.Persistence;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IActualResultGetSeed
{
    IReadOnlyList<string> GetExpectedMigrations();

    void VerifyAssemblyMigrations(IEnumerable<string> assemblyMigrations);

    IReadOnlyList<NpgsqlBatch> CreateExtensionBatches();

    NpgsqlBatch CreateOwnerCBatch();

    Task SeedExtensionsAsync(
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    );

    Task SeedAllAsync(
        BrewBotDbContext context,
        NpgsqlConnection adminConnection,
        CancellationToken cancellationToken = default
    );
}
