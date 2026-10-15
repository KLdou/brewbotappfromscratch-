namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IBrewPlanFixtureReaderGateSession : IAsyncDisposable
{
    Task<EquipmentFixtureOwnershipSnapshot> ReadOwnershipAsync(CancellationToken cancellationToken);
    Task SetCanLoginAsync(bool canLogin, CancellationToken cancellationToken);
}
