namespace BrewBotApp.TestSupport.Postgres.Reads;

public interface IActualResultGetSelection
{
    Task<ActualResultGetSelectionResult> ActivateAsync(
        CancellationToken cancellationToken = default
    );

    Task<ActualResultGetSelectionResult> RollbackAsync(
        CancellationToken cancellationToken = default
    );
}
