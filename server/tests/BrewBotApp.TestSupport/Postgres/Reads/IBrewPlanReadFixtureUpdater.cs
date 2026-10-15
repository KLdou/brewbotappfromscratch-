namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanReadFixtureUpdater
{
    Task<BrewPlanFixtureUpdateResult> UpdateAsync(
        BrewPlanFixtureUpdateOptions options,
        CancellationToken cancellationToken = default
    );
}
