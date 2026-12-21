using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    internal sealed record ExistingMeasurementOperationProjection(
        Guid Id,
        string Kind,
        string RequestHash,
        string Status,
        Guid? TargetSessionId,
        DateTimeOffset? CommittedAt
    );

    internal sealed record OwnerMeasurementSettingsProjection(
        string TimeZone,
        string DensityUnit,
        string? DensityMethod,
        Guid? DefaultDensityDeviceId
    );

    internal sealed record OwnedDeviceSnapshotProjection(
        Guid DeviceId,
        string Kind,
        string EquipmentName,
        decimal? RawOffset,
        string? OffsetUnit,
        decimal? CalibrationTemperatureC,
        decimal? WortCorrectionFactor,
        DateTimeOffset? DeviceArchivedAt,
        DateTimeOffset? EquipmentArchivedAt
    );

    internal static IQueryable<ExistingMeasurementOperationProjection> BuildExistingOperationQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        string idempotencyKey
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == idempotencyKey)
            .Select(op => new ExistingMeasurementOperationProjection(
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.TargetSessionId,
                op.CommittedAt
            ));

    internal static IQueryable<OwnerMeasurementSettingsProjection> BuildOwnerSettingsQueryable(
        IQueryable<UserSettingsRow> settings,
        Guid ownerId
    ) =>
        settings
            .AsNoTracking()
            .Where(s => s.UserId == ownerId)
            .Select(s => new OwnerMeasurementSettingsProjection(
                s.TimeZone,
                s.DensityUnit,
                s.DensityMethod,
                s.DefaultDensityDeviceId
            ));

    internal static IQueryable<OwnedDeviceSnapshotProjection> BuildOwnedDeviceQueryable(
        IQueryable<MeasurementDeviceRow> devices,
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        Guid deviceId
    ) =>
        from d in devices.AsNoTracking()
        join e in equipment.AsNoTracking()
            on new { d.UserId, Id = d.EquipmentId } equals new { e.UserId, e.Id }
        where d.UserId == ownerId && d.Id == deviceId
        select new OwnedDeviceSnapshotProjection(
            d.Id,
            d.Kind,
            e.Name,
            d.RawOffset,
            d.OffsetUnit,
            d.CalibrationTemperatureC,
            d.WortCorrectionFactor,
            d.ArchivedAt,
            e.ArchivedAt
        );

    internal sealed record OwnedSelectionStateProjection(
        Guid SelectionId,
        string Role,
        Guid MeasurementId,
        long ConcurrencyVersion
    );

    internal static IQueryable<OwnedSelectionStateProjection> BuildTargetSelectionStatesQueryable(
        IQueryable<BrewMeasurementSelectionRow> selections,
        Guid ownerId,
        Guid sessionId,
        Guid measurementId
    ) =>
        selections
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == sessionId
                && s.MeasurementId == measurementId
            )
            .OrderBy(s => s.Role)
            .Select(s => new OwnedSelectionStateProjection(
                s.Id,
                s.Role,
                s.MeasurementId,
                s.ConcurrencyVersion
            ));

    internal static IQueryable<OwnedSelectionStateProjection> BuildRoleSelectionStateQueryable(
        IQueryable<BrewMeasurementSelectionRow> selections,
        Guid ownerId,
        Guid sessionId,
        string role
    ) =>
        selections
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewSessionId == sessionId && s.Role == role)
            .Select(s => new OwnedSelectionStateProjection(
                s.Id,
                s.Role,
                s.MeasurementId,
                s.ConcurrencyVersion
            ));

    internal static IQueryable<Guid> BuildOwnedStepExistsQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid sessionId,
        Guid stepId
    ) =>
        steps
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewSessionId == sessionId && s.Id == stepId)
            .Select(s => s.Id);

    internal sealed record OwnedConfirmationMessageProjection(
        string Role,
        string Kind,
        Guid? BrewSessionId
    );

    internal static IQueryable<OwnedConfirmationMessageProjection> BuildOwnedConfirmationMessageQueryable(
        IQueryable<ConversationMessageRow> messages,
        Guid ownerId,
        Guid messageId
    ) =>
        messages
            .AsNoTracking()
            .Where(m => m.UserId == ownerId && m.Id == messageId)
            .Select(m => new OwnedConfirmationMessageProjection(m.Role, m.Kind, m.BrewSessionId));

    internal sealed record OwnedMeasurementCurrentRevisionProjection(
        Guid MeasurementId,
        long MeasurementConcurrencyVersion,
        string Kind,
        Guid RevisionId,
        int RevisionNumber,
        decimal RawValue,
        string RawUnit,
        string Stage,
        Guid? StepId,
        string Method,
        DateTimeOffset? ObservedAt,
        decimal? TemperatureC,
        decimal? InstrumentOffset,
        string? InstrumentOffsetUnit,
        decimal? CalibrationTemperatureC,
        decimal? WortCorrectionFactor,
        string FermentationContext,
        bool IsVoid
    );

    internal static IQueryable<OwnedMeasurementCurrentRevisionProjection> BuildOwnedMeasurementCurrentRevisionBatchQueryable(
        IQueryable<BrewMeasurementRow> measurements,
        IQueryable<MeasurementRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> measurementIds
    ) =>
        from m in measurements.AsNoTracking()
        join r in revisions.AsNoTracking()
            on new
            {
                m.UserId,
                m.BrewSessionId,
                MeasurementId = m.Id,
                RevisionId = m.CurrentRevisionId,
            } equals new
            {
                r.UserId,
                r.BrewSessionId,
                r.MeasurementId,
                RevisionId = (Guid?)r.Id,
            }
        where m.UserId == ownerId && m.BrewSessionId == sessionId && measurementIds.Contains(m.Id)
        select new OwnedMeasurementCurrentRevisionProjection(
            m.Id,
            m.ConcurrencyVersion,
            m.Kind,
            r.Id,
            r.RevisionNumber,
            r.RawValue,
            r.RawUnit,
            r.Stage,
            r.StepId,
            r.Method,
            r.ObservedAt,
            r.TemperatureC,
            r.InstrumentOffset,
            r.InstrumentOffsetUnit,
            r.CalibrationTemperatureC,
            r.WortCorrectionFactor,
            r.FermentationContext,
            r.IsVoid
        );

    internal sealed record CommittedOperationHistoryProjection(
        Guid RevisionId,
        Guid BrewSessionId,
        Guid MeasurementId,
        int RevisionNumber,
        Guid OperationId,
        DateTimeOffset CreatedAt,
        bool IsVoid,
        string? MeasurementKind,
        decimal RawValue,
        string RawUnit,
        string Stage,
        Guid? StepId,
        string Method,
        Guid? DeviceId,
        string? DeviceNameSnapshot,
        decimal? TemperatureC,
        DateOnly ObservedOn,
        DateTimeOffset? ObservedAt,
        string ObservedTimeZone,
        string TimePrecision,
        string FermentationContext,
        decimal? InstrumentOffset,
        string? InstrumentOffsetUnit,
        decimal? CalibrationTemperatureC,
        decimal? WortCorrectionFactor,
        string? Notes,
        string? ConfirmedPreviewHash,
        DateTimeOffset? ConfirmedAt,
        bool HasConfirmationSourceMessageId,
        bool HasEmptyConfirmationSourceMessageId,
        bool HasConfirmationCallbackDigest,
        bool HasValidConfirmationCallbackDigestLength
    );

    internal static IQueryable<CommittedOperationHistoryProjection> BuildCommittedOperationHistoryQueryable(
        IQueryable<MeasurementRevisionRow> revisions,
        IQueryable<BrewMeasurementRow> measurements,
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        Guid operationId
    ) =>
        from r in revisions.AsNoTracking()
        join op in operations.AsNoTracking()
            on new { r.UserId, Id = r.OperationId } equals new { op.UserId, op.Id }
        join m in measurements.AsNoTracking()
            on new
            {
                r.UserId,
                r.BrewSessionId,
                Id = r.MeasurementId,
            } equals new
            {
                m.UserId,
                m.BrewSessionId,
                m.Id,
            }
            into mg
        from m in mg.DefaultIfEmpty()
        where r.UserId == ownerId && r.OperationId == operationId
        select new CommittedOperationHistoryProjection(
            r.Id,
            r.BrewSessionId,
            r.MeasurementId,
            r.RevisionNumber,
            r.OperationId,
            r.CreatedAt,
            r.IsVoid,
            m != null ? m.Kind : null,
            r.RawValue,
            r.RawUnit,
            r.Stage,
            r.StepId,
            r.Method,
            r.DeviceId,
            r.DeviceNameSnapshot,
            r.TemperatureC,
            r.ObservedOn,
            r.ObservedAt,
            r.ObservedTimeZone,
            r.TimePrecision,
            r.FermentationContext,
            r.InstrumentOffset,
            r.InstrumentOffsetUnit,
            r.CalibrationTemperatureC,
            r.WortCorrectionFactor,
            r.Notes,
            op.ConfirmedPreviewHash,
            op.ConfirmedAt,
            op.ConfirmationSourceMessageId != null,
            op.ConfirmationSourceMessageId == Guid.Empty,
            op.ConfirmationCallbackDigest != null,
            op.ConfirmationCallbackDigest != null && op.ConfirmationCallbackDigest.Length == 32
        );

    internal static IQueryable<Guid> BuildHasLaterMeasurementRevisionQueryable(
        IQueryable<MeasurementRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        Guid measurementId,
        int currentRevisionNumber
    ) =>
        revisions
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewSessionId == sessionId
                && r.MeasurementId == measurementId
                && r.RevisionNumber > currentRevisionNumber
            )
            .Select(r => r.Id);

    internal sealed record OperationAuditRowProjection(
        Guid Id,
        Guid EntityId,
        string EntityKind,
        string Action,
        DateTimeOffset CreatedAt,
        System.Text.Json.JsonDocument? Details
    );

    internal sealed record OperationConfirmationEvidenceProjection(
        string? ConfirmedPreviewHash,
        DateTimeOffset? ConfirmedAt,
        bool HasConfirmationSourceMessageId,
        bool HasEmptyConfirmationSourceMessageId,
        bool HasConfirmationCallbackDigest,
        bool HasValidConfirmationCallbackDigestLength
    );

    internal sealed record HistoricalRevisionSnapshotProjection(
        Guid RevisionId,
        Guid BrewSessionId,
        Guid MeasurementId,
        int RevisionNumber,
        string? MeasurementKind,
        decimal RawValue,
        string RawUnit,
        string Stage,
        string Method,
        string FermentationContext,
        bool IsVoid
    );

    internal sealed record HistoricalCorrectionRowProjection(
        Guid Id,
        Guid MeasurementRevisionId,
        string FormulaKey,
        string FormulaVersion,
        string State,
        decimal? CorrectedValue,
        string? CorrectedUnit,
        Guid? OriginalExtractRevisionId,
        decimal? OriginalExtractBrix,
        string? UnavailableReason,
        DateTimeOffset CreatedAt
    );

    internal static IQueryable<OperationAuditRowProjection> BuildOperationAuditsQueryable(
        IQueryable<DomainAuditRow> audits,
        Guid ownerId,
        Guid operationId
    ) =>
        audits
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.OperationId == operationId)
            .Select(a => new OperationAuditRowProjection(
                a.Id,
                a.EntityId,
                a.EntityKind,
                a.Action,
                a.CreatedAt,
                a.Details
            ));

    internal static IQueryable<OperationConfirmationEvidenceProjection> BuildOperationConfirmationEvidenceQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        Guid operationId
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.Id == operationId)
            .Select(op => new OperationConfirmationEvidenceProjection(
                op.ConfirmedPreviewHash,
                op.ConfirmedAt,
                op.ConfirmationSourceMessageId != null,
                op.ConfirmationSourceMessageId == Guid.Empty,
                op.ConfirmationCallbackDigest != null,
                op.ConfirmationCallbackDigest != null && op.ConfirmationCallbackDigest.Length == 32
            ));

    internal static IQueryable<HistoricalRevisionSnapshotProjection> BuildHistoricalRevisionsBatchQueryable(
        IQueryable<MeasurementRevisionRow> revisions,
        IQueryable<BrewMeasurementRow> measurements,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> revisionIds
    ) =>
        from r in revisions.AsNoTracking()
        join m in measurements.AsNoTracking()
            on new
            {
                r.UserId,
                r.BrewSessionId,
                Id = r.MeasurementId,
            } equals new
            {
                m.UserId,
                m.BrewSessionId,
                m.Id,
            }
            into mg
        from m in mg.DefaultIfEmpty()
        where r.UserId == ownerId && r.BrewSessionId == sessionId && revisionIds.Contains(r.Id)
        select new HistoricalRevisionSnapshotProjection(
            r.Id,
            r.BrewSessionId,
            r.MeasurementId,
            r.RevisionNumber,
            m != null ? m.Kind : null,
            r.RawValue,
            r.RawUnit,
            r.Stage,
            r.Method,
            r.FermentationContext,
            r.IsVoid
        );

    internal static IQueryable<HistoricalCorrectionRowProjection> BuildHistoricalCorrectionsBatchQueryable(
        IQueryable<MeasurementCorrectionRow> corrections,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> correctionIds
    ) =>
        corrections
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId && c.BrewSessionId == sessionId && correctionIds.Contains(c.Id)
            )
            .Select(c => new HistoricalCorrectionRowProjection(
                c.Id,
                c.MeasurementRevisionId,
                c.FormulaKey,
                c.FormulaVersion,
                c.State,
                c.CorrectedValue,
                c.CorrectedUnit,
                c.OriginalExtractRevisionId,
                c.OriginalExtractBrix,
                c.UnavailableReason,
                c.CreatedAt
            ));

    internal sealed record CalculationInputCorrectionContentProjection(
        string? Role,
        Guid? MatchedCorrectionId,
        string? FormulaKey,
        string? FormulaVersion,
        string? State,
        decimal? CorrectedValue,
        string? CorrectedUnit,
        Guid? OriginalExtractRevisionId,
        decimal? OriginalExtractBrix,
        string? UnavailableReason
    );

    internal static IQueryable<string> BuildSelectedRolesForMeasurementQueryable(
        IQueryable<BrewMeasurementSelectionRow> selections,
        Guid ownerId,
        Guid sessionId,
        Guid measurementId
    ) =>
        selections
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == sessionId
                && s.MeasurementId == measurementId
            )
            .Select(s => s.Role);

    internal static IQueryable<string> BuildCalculationScopeQueryable(
        IQueryable<BrewCalculationRow> calculations,
        Guid ownerId,
        Guid sessionId,
        Guid calculationId
    ) =>
        calculations
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId && c.BrewSessionId == sessionId && c.Id == calculationId
            )
            .Select(c => c.Scope);

    internal static IQueryable<CalculationInputCorrectionContentProjection> BuildCalculationInputCorrectionsQueryable(
        IQueryable<CalculationMeasurementInputRow> inputs,
        IQueryable<MeasurementCorrectionRow> corrections,
        Guid ownerId,
        Guid sessionId,
        Guid calculationId,
        Guid revisionId,
        IReadOnlyCollection<string> roles
    ) =>
        from mi in inputs.AsNoTracking()
        join c in corrections.AsNoTracking()
            on new
            {
                mi.UserId,
                mi.BrewSessionId,
                mi.MeasurementRevisionId,
                Id = mi.CorrectionId,
            } equals new
            {
                c.UserId,
                c.BrewSessionId,
                c.MeasurementRevisionId,
                Id = (Guid?)c.Id,
            }
            into corrJoin
        from c in corrJoin.DefaultIfEmpty()
        where
            mi.UserId == ownerId
            && mi.BrewSessionId == sessionId
            && mi.CalculationId == calculationId
            && mi.MeasurementRevisionId == revisionId
            && mi.Role != null
            && roles.Contains(mi.Role)
        select new CalculationInputCorrectionContentProjection(
            mi.Role,
            c != null ? c.Id : null,
            c != null ? c.FormulaKey : null,
            c != null ? c.FormulaVersion : null,
            c != null ? c.State : null,
            c != null ? c.CorrectedValue : null,
            c != null ? c.CorrectedUnit : null,
            c != null ? c.OriginalExtractRevisionId : null,
            c != null ? c.OriginalExtractBrix : null,
            c != null ? c.UnavailableReason : null
        );
}
