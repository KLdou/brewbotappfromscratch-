using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewMeasurementFixtureBatchFactory
{
    NpgsqlBatch CreateBatch();
}
