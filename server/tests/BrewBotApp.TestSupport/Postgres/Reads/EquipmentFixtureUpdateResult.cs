namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentFixtureUpdateResult(
    string DatabaseName,
    string Generation,
    string ReaderRoleName,
    string NewFixtureSha256,
    int EquipmentCount,
    int PowerCount,
    int DeviceCount,
    bool AlreadyCurrent,
    bool Recovered = false
);
