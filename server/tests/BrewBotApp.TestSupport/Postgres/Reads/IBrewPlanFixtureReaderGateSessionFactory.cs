namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanFixtureReaderGateSessionFactory
{
    Task<IBrewPlanFixtureReaderGateSession> OpenFreshAsync(CancellationToken cancellationToken);
}
