namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record BrewPlanFixtureUpdateResult(
    string DatabaseName,
    string Generation,
    string ReaderRoleName,
    string FixtureSha256,
    bool Recovered
);
