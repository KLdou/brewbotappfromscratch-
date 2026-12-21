using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriter(
    IUnitOfWork unitOfWork,
    IBrewActualResultCalculator calculator
) : IBrewActualResultWriter
{
    private static readonly HashSet<string> writableSessionStatuses = new(StringComparer.Ordinal)
    {
        "Brewing",
        "Fermenting",
        "Packaging",
        "Completed",
    };

    private readonly IUnitOfWork unitOfWork =
        unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IBrewActualResultCalculator calculator =
        calculator ?? throw new ArgumentNullException(nameof(calculator));

    public async Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
        BrewActualResultWriteContext context,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var contextError = ValidateContext(context);
        if (contextError is not null)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(contextError);
        }

        var session = await BuildSessionQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                context.OwnerId,
                context.BrewSessionId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(
                new CommandError(CommandFailureKind.NotFound, "BrewSessionId")
            );
        }

        if (session.UserId != context.OwnerId || session.Id != context.BrewSessionId)
        {
            return InvalidData<BrewActualResultWriteReceipt>("BrewSessionId");
        }

        if (
            session.ArchivedAt.HasValue
            || string.Equals(session.Status, "Cancelled", StringComparison.Ordinal)
        )
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(
                new CommandError(CommandFailureKind.Conflict, "BrewSessionId")
            );
        }

        if (!writableSessionStatuses.Contains(session.Status))
        {
            return InvalidData<BrewActualResultWriteReceipt>("Status");
        }

        if (session.ConcurrencyVersion < 1)
        {
            return InvalidData<BrewActualResultWriteReceipt>("SessionConcurrencyVersion");
        }

        if (session.ConcurrencyVersion != context.SessionConcurrencyVersion)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(
                new CommandError(CommandFailureKind.Conflict, "SessionConcurrencyVersion")
            );
        }

        if (session.BrewPlanId == Guid.Empty || session.PlanRevisionId == Guid.Empty)
        {
            return InvalidData<BrewActualResultWriteReceipt>("BrewPlanId");
        }

        var planChain = await BuildFrozenPlanChainQueryable(
                this.unitOfWork.GetTable<BrewPlanRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                context.OwnerId,
                session.BrewPlanId,
                session.PlanRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (
            planChain is null
            || planChain.PlanUserId != context.OwnerId
            || planChain.PlanId != session.BrewPlanId
            || planChain.PlanConcurrencyVersion < 1
            || planChain.FrozenRevisionId != session.PlanRevisionId
            || planChain.RevisionUserId != context.OwnerId
            || planChain.RevisionPlanId != session.BrewPlanId
            || planChain.PlanRevisionId != session.PlanRevisionId
            || planChain.RevisionNumber < 1
        )
        {
            return InvalidData<BrewActualResultWriteReceipt>("BrewPlanId");
        }

        BrewActualResultBoilStep? boilStepFact = null;
        if (session.BoilStepId.HasValue)
        {
            if (session.BoilStepId.Value == Guid.Empty)
            {
                return InvalidData<BrewActualResultWriteReceipt>("BoilStepId");
            }

            var boilStep = await BuildBoilStepQueryable(
                    this.unitOfWork.GetTable<BrewSessionStepRow>(),
                    context.OwnerId,
                    context.BrewSessionId,
                    session.BoilStepId.Value
                )
                .FirstOrDefaultAsync(cancellationToken);

            if (
                boilStep is null
                || boilStep.UserId != context.OwnerId
                || boilStep.BrewSessionId != context.BrewSessionId
                || boilStep.Id != session.BoilStepId.Value
                || boilStep.BrewPlanId != session.BrewPlanId
                || boilStep.PlanRevisionId != session.PlanRevisionId
                || boilStep.ConcurrencyVersion < 1
                || !string.Equals(boilStep.Kind, "Timed", StringComparison.Ordinal)
            )
            {
                return InvalidData<BrewActualResultWriteReceipt>("BoilStepId");
            }

            boilStepFact = new BrewActualResultBoilStep(
                UserId: boilStep.UserId,
                BrewSessionId: boilStep.BrewSessionId,
                StepId: boilStep.Id,
                ConcurrencyVersion: boilStep.ConcurrencyVersion,
                Kind: boilStep.Kind,
                Status: boilStep.Status,
                ActualStartAt: boilStep.ActualStartAt,
                ActualEndAt: boilStep.ActualEndAt
            );
        }

        var previousCorrectionPrefs = new Dictionary<(string Role, Guid RevisionId), Guid>();
        if (session.CurrentCalculationId.HasValue)
        {
            var prevCalcResult = await this.LoadPreviousCalculationPreferencesAsync(
                context,
                session,
                previousCorrectionPrefs,
                cancellationToken
            );
            if (prevCalcResult is not null)
            {
                return CommandResult<BrewActualResultWriteReceipt>.Failure(prevCalcResult);
            }
        }

        var loadedMeasurementsRes = await this.LoadSelectionFactsAsync(
            context,
            previousCorrectionPrefs,
            cancellationToken
        );
        if (!loadedMeasurementsRes.IsSuccess || loadedMeasurementsRes.Value is null)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(
                loadedMeasurementsRes.Error!
            );
        }

        var loadedUsagesRes = await this.LoadUsageFactsAsync(context, session, cancellationToken);
        if (!loadedUsagesRes.IsSuccess || loadedUsagesRes.Value is null)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(loadedUsagesRes.Error!);
        }

        var facts = new BrewActualResultFacts(
            UserId: context.OwnerId,
            BrewSessionId: context.BrewSessionId,
            Selections: loadedMeasurementsRes.Value.Selections,
            BoilStep: boilStepFact,
            Usages: loadedUsagesRes.Value.Usages
        );

        var calcResult = this.calculator.Calculate(facts);
        if (!calcResult.IsSuccess || calcResult.Value is null)
        {
            return CommandResult<BrewActualResultWriteReceipt>.Failure(
                calcResult.Error ?? new CommandError(CommandFailureKind.InvalidData, "Calculation")
            );
        }

        return this.ValidateSnapshotAndStage(
            context,
            session,
            planChain,
            boilStepFact,
            loadedMeasurementsRes.Value,
            loadedUsagesRes.Value,
            calcResult.Value,
            cancellationToken
        );
    }

    private async Task<CommandError?> LoadPreviousCalculationPreferencesAsync(
        BrewActualResultWriteContext context,
        SessionRootProjection session,
        Dictionary<(string Role, Guid RevisionId), Guid> preferences,
        CancellationToken cancellationToken
    )
    {
        var prevCalcId = session.CurrentCalculationId!.Value;
        if (prevCalcId == Guid.Empty)
        {
            return new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId");
        }

        var prevCalc = await BuildPreviousCalculationQueryable(
                this.unitOfWork.GetTable<BrewCalculationRow>(),
                context.OwnerId,
                prevCalcId
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (
            prevCalc is null
            || prevCalc.UserId != context.OwnerId
            || prevCalc.Id != prevCalcId
            || prevCalc.BrewSessionId != context.BrewSessionId
            || prevCalc.BrewPlanId != session.BrewPlanId
            || prevCalc.PlanRevisionId != session.PlanRevisionId
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId");
        }

        if (string.Equals(prevCalc.Scope, "ActualForecast", StringComparison.Ordinal))
        {
            return null;
        }

        if (!string.Equals(prevCalc.Scope, "ActualResult", StringComparison.Ordinal))
        {
            return new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId");
        }

        var prevInputs = await BuildPreviousCalculationMeasurementInputsQueryable(
                this.unitOfWork.GetTable<CalculationMeasurementInputRow>(),
                this.unitOfWork.GetTable<MeasurementRevisionRow>(),
                this.unitOfWork.GetTable<MeasurementCorrectionRow>(),
                context.OwnerId,
                prevCalcId
            )
            .ToListAsync(cancellationToken);

        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pi in prevInputs)
        {
            if (
                pi.Id == Guid.Empty
                || pi.UserId != context.OwnerId
                || pi.CalculationId != prevCalcId
                || pi.BrewSessionId != context.BrewSessionId
                || pi.MeasurementRevisionId == Guid.Empty
                || pi.MatchedRevisionId != pi.MeasurementRevisionId
                || (
                    pi.CorrectionId.HasValue
                    && (
                        pi.CorrectionId.Value == Guid.Empty
                        || pi.MatchedCorrectionId != pi.CorrectionId.Value
                    )
                )
            )
            {
                return new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId");
            }

            if (pi.Role is null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(pi.Role) || !seenRoles.Add(pi.Role))
            {
                return new CommandError(CommandFailureKind.InvalidData, "CurrentCalculationId");
            }

            if (pi.CorrectionId.HasValue)
            {
                preferences[(pi.Role, pi.MeasurementRevisionId)] = pi.CorrectionId.Value;
            }
        }

        return null;
    }

    private static CommandError? ValidateContext(BrewActualResultWriteContext context)
    {
        if (context.OwnerId == Guid.Empty)
        {
            return new CommandError(CommandFailureKind.InvalidData, "UserId");
        }

        if (context.BrewSessionId == Guid.Empty)
        {
            return new CommandError(CommandFailureKind.InvalidData, "BrewSessionId");
        }

        if (context.SessionConcurrencyVersion < 1)
        {
            return new CommandError(CommandFailureKind.InvalidData, "SessionConcurrencyVersion");
        }

        if (
            context.OperationAtUtc == default
            || context.OperationAtUtc.Offset != TimeSpan.Zero
            || context.OperationAtUtc.Ticks % 10 != 0
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "OperationAtUtc");
        }

        if (context.OperationCreatedCorrectionIdsByRevisionId is not null)
        {
            foreach (var kvp in context.OperationCreatedCorrectionIdsByRevisionId)
            {
                if (kvp.Key == Guid.Empty || kvp.Value == Guid.Empty)
                {
                    return new CommandError(
                        CommandFailureKind.InvalidData,
                        "OperationCreatedCorrectionIds"
                    );
                }
            }
        }

        return null;
    }

    private static CommandResult<T> InvalidData<T>(string field)
        where T : class =>
        CommandResult<T>.Failure(new CommandError(CommandFailureKind.InvalidData, field));
}
