using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IReadTestDatabase : IAsyncDisposable
{
    NpgsqlDataSource DataSource { get; }

    Task<ReadDatabaseIdentity> ValidateAsync(CancellationToken cancellationToken = default);
}
