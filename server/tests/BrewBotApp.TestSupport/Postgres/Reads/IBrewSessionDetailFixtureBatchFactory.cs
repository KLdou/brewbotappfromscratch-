using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewSessionDetailFixtureBatchFactory
{
    NpgsqlBatch CreateBatch();
}
