namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IEquipmentReadFixtureUpdater
{
    Task<EquipmentFixtureUpdateResult> UpdateAsync(
        EquipmentFixtureUpdateOptions options,
        CancellationToken cancellationToken = default
    );
}
