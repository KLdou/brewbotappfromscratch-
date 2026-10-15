using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanResourcesFixtureBatchFactory
{
    NpgsqlBatch CreateBatch();
}
