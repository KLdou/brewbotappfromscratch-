using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IInventoryHistoryFixtureBatchFactory
{
    NpgsqlBatch CreateBatch();
}
