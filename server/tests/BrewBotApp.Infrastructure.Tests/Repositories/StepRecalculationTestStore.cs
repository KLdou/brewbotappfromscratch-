using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed record StepRecalcSessionSnap(
    Guid Id,
    string Status,
    long ConcurrencyVersion,
    Guid? CurrentCalculationId
);

internal sealed record StepRecalcStepSnap(
    Guid Id,
    string Status,
    DateTimeOffset? EstimatedStartAt,
    DateTimeOffset? EstimatedEndAt,
    DateTimeOffset? ActualStartAt,
    DateTimeOffset? ActualEndAt,
    DateTimeOffset? ConfirmedAt,
    long ConcurrencyVersion
);

internal sealed record StepRecalcOpSnap(Guid Id, string IdempotencyKey, string Kind, string Status);

internal sealed record StepRecalcAuditSnap(Guid Id, Guid OperationId, Guid EntityId, string Action);

internal sealed record StepRecalcEventSnap(Guid Id, Guid OperationId, string Kind, Guid? StepId);

internal sealed record StepRecalcCalcSnap(
    Guid Id,
    Guid UserId,
    Guid? BrewSessionId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    string Scope,
    long? SessionVersion,
    decimal? Ibu,
    decimal? AbvPercent
);

internal sealed record StepRecalcMeasurementInputSnap(
    Guid UserId,
    Guid BrewSessionId,
    Guid CalculationId,
    Guid MeasurementRevisionId,
    string? Role,
    Guid? CorrectionId
);

internal sealed record StepRecalcMeasurementCorrectionSnap(
    Guid Id,
    Guid UserId,
    Guid BrewSessionId,
    Guid MeasurementRevisionId
);

internal sealed record StepRecalcUsageInputSnap(
    Guid UserId,
    Guid BrewSessionId,
    Guid CalculationId,
    Guid UsageRevisionId
);

internal sealed record StepRecalcEquipmentUseSnap(
    Guid Id,
    Guid EquipmentId,
    string Role,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    long ConcurrencyVersion
);

// Snapshot arrays hold fresh scalar record copies (not immutable collections)
// with no references to mutable tracked rows or disposable JsonDocuments.
internal sealed record StepRecalcFrozenMeasurementExpectation(
    string Role,
    Guid MeasurementRevisionId,
    bool ExpectCorrection
);

internal sealed record StepRecalcFrozenExpectations(
    Guid UserId,
    Guid BrewSessionId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    StepRecalcFrozenMeasurementExpectation[] MeasurementInputs,
    Guid UsageRevisionId
);

internal sealed record StepRecalcSnapshot(
    StepRecalcSessionSnap[] Sessions,
    StepRecalcStepSnap[] Steps,
    StepRecalcOpSnap[] Operations,
    StepRecalcAuditSnap[] Audits,
    StepRecalcEventSnap[] Events,
    StepRecalcCalcSnap[] Calculations,
    StepRecalcMeasurementInputSnap[] CalculationMeasurementInputs,
    StepRecalcMeasurementCorrectionSnap[] MeasurementCorrections,
    StepRecalcUsageInputSnap[] CalculationUsageInputs,
    StepRecalcEquipmentUseSnap[] EquipmentUses
);

internal sealed class StepRecalculationTestStore
{
    public StepRecalcSnapshot? TentativeSnapshot { get; private set; }
    public StepRecalcSnapshot? DurableSnapshot { get; private set; }

    public void Begin(Func<StepRecalcSnapshot> capture)
    {
        this.DurableSnapshot ??= capture();
        this.TentativeSnapshot = null;
    }

    public void Flush(Func<StepRecalcSnapshot> capture) => this.TentativeSnapshot = capture();

    public void Commit()
    {
        if (this.TentativeSnapshot is not null)
        {
            this.DurableSnapshot = this.TentativeSnapshot;
        }

        this.TentativeSnapshot = null;
    }

    public void Rollback() => this.TentativeSnapshot = null;

    public StepRecalcSnapshot ReadDurable(Func<StepRecalcSnapshot> fallbackCapture) =>
        this.DurableSnapshot ?? fallbackCapture();

    public static StepRecalcSnapshot Capture(
        IReadOnlyList<BrewSessionRow> sessions,
        IReadOnlyList<BrewSessionStepRow> steps,
        IReadOnlyList<DomainOperationRow> operations,
        IReadOnlyList<DomainAuditRow> audits,
        IReadOnlyList<BrewEventRow> events,
        IReadOnlyList<BrewCalculationRow> calculations,
        IReadOnlyList<CalculationMeasurementInputRow> measurementInputs,
        IReadOnlyList<CalculationUsageInputRow> usageInputs,
        IReadOnlyList<BrewEquipmentUseRow>? equipmentUses = null,
        IReadOnlyList<MeasurementCorrectionRow>? measurementCorrections = null
    ) =>
        new(
            sessions
                .Select(s => new StepRecalcSessionSnap(
                    s.Id,
                    s.Status,
                    s.ConcurrencyVersion,
                    s.CurrentCalculationId
                ))
                .OrderBy(s => s.Id)
                .ToArray(),
            steps
                .Select(s => new StepRecalcStepSnap(
                    s.Id,
                    s.Status,
                    s.EstimatedStartAt,
                    s.EstimatedEndAt,
                    s.ActualStartAt,
                    s.ActualEndAt,
                    s.ConfirmedAt,
                    s.ConcurrencyVersion
                ))
                .OrderBy(s => s.Id)
                .ToArray(),
            operations
                .Select(o => new StepRecalcOpSnap(o.Id, o.IdempotencyKey, o.Kind, o.Status))
                .OrderBy(o => o.Id)
                .ToArray(),
            audits
                .Select(a => new StepRecalcAuditSnap(a.Id, a.OperationId, a.EntityId, a.Action))
                .OrderBy(a => a.Id)
                .ToArray(),
            events
                .Select(e => new StepRecalcEventSnap(e.Id, e.OperationId, e.Kind, e.StepId))
                .OrderBy(e => e.Id)
                .ToArray(),
            calculations
                .Select(c => new StepRecalcCalcSnap(
                    c.Id,
                    c.UserId,
                    c.BrewSessionId,
                    c.BrewPlanId,
                    c.PlanRevisionId,
                    c.Scope,
                    c.SessionVersion,
                    c.Ibu,
                    c.AbvPercent
                ))
                .OrderBy(c => c.Id)
                .ToArray(),
            measurementInputs
                .Select(i => new StepRecalcMeasurementInputSnap(
                    i.UserId,
                    i.BrewSessionId,
                    i.CalculationId,
                    i.MeasurementRevisionId,
                    i.Role,
                    i.CorrectionId
                ))
                .OrderBy(i => i.CalculationId)
                .ThenBy(i => i.MeasurementRevisionId)
                .ToArray(),
            (measurementCorrections ?? [])
                .Select(c => new StepRecalcMeasurementCorrectionSnap(
                    c.Id,
                    c.UserId,
                    c.BrewSessionId,
                    c.MeasurementRevisionId
                ))
                .OrderBy(c => c.Id)
                .ToArray(),
            usageInputs
                .Select(i => new StepRecalcUsageInputSnap(
                    i.UserId,
                    i.BrewSessionId,
                    i.CalculationId,
                    i.UsageRevisionId
                ))
                .OrderBy(i => i.CalculationId)
                .ThenBy(i => i.UsageRevisionId)
                .ToArray(),
            (equipmentUses ?? [])
                .Select(u => new StepRecalcEquipmentUseSnap(
                    u.Id,
                    u.EquipmentId,
                    u.Role,
                    u.StartedAt,
                    u.EndedAt,
                    u.ConcurrencyVersion
                ))
                .OrderBy(u => u.Id)
                .ToArray()
        );

    public static void AssertSnapshotsEqual(StepRecalcSnapshot expected, StepRecalcSnapshot actual)
    {
        Assert.Equal(expected.Sessions, actual.Sessions);
        Assert.Equal(expected.Steps, actual.Steps);
        Assert.Equal(expected.Operations, actual.Operations);
        Assert.Equal(expected.Audits, actual.Audits);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.Calculations, actual.Calculations);
        Assert.Equal(expected.CalculationMeasurementInputs, actual.CalculationMeasurementInputs);
        Assert.Equal(expected.MeasurementCorrections, actual.MeasurementCorrections);
        Assert.Equal(expected.CalculationUsageInputs, actual.CalculationUsageInputs);
        Assert.Equal(expected.EquipmentUses, actual.EquipmentUses);
    }

    public static StepRecalcFrozenExpectations FreezeSeededExpectations(
        Guid userId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        IReadOnlyList<BrewMeasurementSelectionRow> selections,
        IReadOnlyList<BrewMeasurementRow> measurements,
        IReadOnlyList<BrewUsageRevisionRow> usageRevisions,
        Func<string, bool> expectCorrectionForRole
    )
    {
        var measurementInputs = selections
            .Join(
                measurements,
                sel => sel.MeasurementId,
                m => m.Id,
                (sel, m) =>
                    new StepRecalcFrozenMeasurementExpectation(
                        sel.Role,
                        m.CurrentRevisionId!.Value,
                        expectCorrectionForRole(sel.Role)
                    )
            )
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ThenBy(x => x.MeasurementRevisionId)
            .ToArray();

        Assert.Equal(4, measurementInputs.Length);
        Assert.Equal(
            4,
            measurementInputs.Select(x => x.Role).Distinct(StringComparer.Ordinal).Count()
        );
        Assert.Equal(4, measurementInputs.Select(x => x.MeasurementRevisionId).Distinct().Count());

        var soleUsageRevisionId = Assert.Single(usageRevisions).Id;
        Assert.NotEqual(Guid.Empty, soleUsageRevisionId);

        return new StepRecalcFrozenExpectations(
            userId,
            brewSessionId,
            brewPlanId,
            planRevisionId,
            measurementInputs,
            soleUsageRevisionId
        );
    }

    public static void AssertDurableCalculationInputs(
        StepRecalcSnapshot durable,
        Guid expectedCalculationId,
        StepRecalcFrozenExpectations expected
    )
    {
        var calculation = Assert.Single(durable.Calculations, c => c.Id == expectedCalculationId);
        Assert.Equal(expected.UserId, calculation.UserId);
        Assert.Equal(expected.BrewSessionId, calculation.BrewSessionId);
        Assert.Equal(expected.BrewPlanId, calculation.BrewPlanId);
        Assert.Equal(expected.PlanRevisionId, calculation.PlanRevisionId);

        Assert.Equal(
            expected.MeasurementInputs.Length,
            durable.CalculationMeasurementInputs.Length
        );
        Assert.All(
            durable.CalculationMeasurementInputs,
            i => Assert.Equal(expectedCalculationId, i.CalculationId)
        );
        Assert.Equal(
            expected.MeasurementInputs.Select(x => (x.Role, x.MeasurementRevisionId)).ToArray(),
            durable
                .CalculationMeasurementInputs.Select(i => (i.Role!, i.MeasurementRevisionId))
                .OrderBy(x => x.Item1, StringComparer.Ordinal)
                .ThenBy(x => x.MeasurementRevisionId)
                .ToArray()
        );

        var matchedCorrectionIds = new HashSet<Guid>();
        foreach (var exp in expected.MeasurementInputs)
        {
            var input = Assert.Single(
                durable.CalculationMeasurementInputs,
                i => i.Role == exp.Role && i.MeasurementRevisionId == exp.MeasurementRevisionId
            );
            Assert.Equal(expected.UserId, input.UserId);
            Assert.Equal(expected.BrewSessionId, input.BrewSessionId);
            if (exp.ExpectCorrection)
            {
                Assert.True(
                    input.CorrectionId.HasValue && input.CorrectionId.Value != Guid.Empty,
                    $"Expected non-empty CorrectionId for role '{exp.Role}'."
                );
                var corrId = input.CorrectionId!.Value;
                Assert.True(
                    matchedCorrectionIds.Add(corrId),
                    $"Duplicate CorrectionId '{corrId}' linked across measurement inputs."
                );
                var corr = Assert.Single(durable.MeasurementCorrections, c => c.Id == corrId);
                Assert.Equal(expected.UserId, corr.UserId);
                Assert.Equal(expected.BrewSessionId, corr.BrewSessionId);
                Assert.Equal(exp.MeasurementRevisionId, corr.MeasurementRevisionId);
            }
            else
            {
                Assert.Null(input.CorrectionId);
            }
        }

        Assert.Equal(matchedCorrectionIds.Count, durable.MeasurementCorrections.Length);
        Assert.Equal(
            matchedCorrectionIds.OrderBy(id => id).ToArray(),
            durable.MeasurementCorrections.Select(c => c.Id).OrderBy(id => id).ToArray()
        );

        var dUsageInput = Assert.Single(durable.CalculationUsageInputs);
        Assert.Equal(expected.UserId, dUsageInput.UserId);
        Assert.Equal(expected.BrewSessionId, dUsageInput.BrewSessionId);
        Assert.Equal(expectedCalculationId, dUsageInput.CalculationId);
        Assert.Equal(expected.UsageRevisionId, dUsageInput.UsageRevisionId);
    }
}

internal sealed class StepRecalculationSpyWriter(
    IBrewActualResultWriter? inner,
    CommandError? failWith,
    Func<int> flushCountReader,
    Func<StepRecalcSnapshot?> tentativeReader
) : IBrewActualResultWriter
{
    public int CallCount { get; private set; }
    public List<int> FlushCountAtEntry { get; } = [];
    public List<StepRecalcSnapshot> TentativeAtEntry { get; } = [];

    public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
        BrewActualResultWriteContext context,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        this.FlushCountAtEntry.Add(flushCountReader());
        var tentative = tentativeReader();
        if (tentative is not null)
        {
            this.TentativeAtEntry.Add(tentative);
        }

        if (failWith is not null)
        {
            return Task.FromResult(CommandResult<BrewActualResultWriteReceipt>.Failure(failWith));
        }

        return inner!.StageAsync(context, cancellationToken);
    }
}
