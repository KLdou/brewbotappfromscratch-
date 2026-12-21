using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewMeasurementCorrectionAuditLinks
{
    public const string EntityKind = "MeasurementCorrection";
    public const string CreatedAction = "Created";

    public static IReadOnlyList<DomainAuditRow> CreateLinkRows(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset createdAt,
        IReadOnlyList<MeasurementCorrectionRow> correctionRows
    )
    {
        ArgumentNullException.ThrowIfNull(correctionRows);
        if (correctionRows.Count == 0)
        {
            return [];
        }

        var links = new DomainAuditRow[correctionRows.Count];
        for (var i = 0; i < correctionRows.Count; i++)
        {
            links[i] = new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = EntityKind,
                EntityId = correctionRows[i].Id,
                Action = CreatedAction,
                Details = null,
                CreatedAt = createdAt,
            };
        }

        return links;
    }
}
