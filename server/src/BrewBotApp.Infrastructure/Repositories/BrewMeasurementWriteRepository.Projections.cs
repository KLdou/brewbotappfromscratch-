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
}
