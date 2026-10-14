using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanFixtureBatchFactory
{
    NpgsqlBatch CreateBatch();
}
