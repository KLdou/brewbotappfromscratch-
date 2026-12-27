using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewActualResultAutoRecalculator(
    IUnitOfWork unitOfWork,
    BrewBotDbContext dbContext,
    IBrewActualResultWriter actualResultWriter
) : IBrewActualResultAutoRecalculator
{
    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly BrewBotDbContext dbContext =
        dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    private readonly IBrewActualResultWriter actualResultWriter =
        actualResultWriter ?? throw new ArgumentNullException(nameof(actualResultWriter));

    public async Task<
        CommandResult<BrewActualResultAutoRecalculationResult>
    > ApplyAfterDomainFlushAsync(
        BrewSessionRow session,
        BrewActualResultWriteContext context,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);

        if (string.Equals(session.Status, "Cancelled", StringComparison.Ordinal))
        {
            session.CurrentCalculationId = null;
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                await BrewMeasurementFlush.SaveChangesAsync(
                    this.dbContext,
                    this.unitOfWork,
                    cancellationToken
                );
            }

            return CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                new BrewActualResultAutoRecalculationResult(Receipt: null)
            );
        }

        var stageResult = await this.actualResultWriter.StageAsync(context, cancellationToken);
        if (!stageResult.IsSuccess || stageResult.Value is null)
        {
            return CommandResult<BrewActualResultAutoRecalculationResult>.Failure(
                stageResult.Error ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
            );
        }

        // Phase 2: Flush new BrewCalculationRow, input links, and corrections before updating CurrentCalculationId.
        await BrewMeasurementFlush.SaveChangesAsync(
            this.dbContext,
            this.unitOfWork,
            cancellationToken
        );

        // Phase 3: Atomically update CurrentCalculationId without a second ConcurrencyVersion advance.
        session.CurrentCalculationId = stageResult.Value.CalculationId;
        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            await BrewMeasurementFlush.SaveChangesAsync(
                this.dbContext,
                this.unitOfWork,
                cancellationToken
            );
        }

        return CommandResult<BrewActualResultAutoRecalculationResult>.Success(
            new BrewActualResultAutoRecalculationResult(stageResult.Value)
        );
    }
}
