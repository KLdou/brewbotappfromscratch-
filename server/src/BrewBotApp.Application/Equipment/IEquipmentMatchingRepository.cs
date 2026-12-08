using BrewBotApp.Application.Equipment.Models.Queries;

namespace BrewBotApp.Application.Equipment;

public interface IEquipmentMatchingRepository
{
    Task<IReadOnlyList<EquipmentMatchCandidateRecord>> GetCandidatesAsync(
        Guid ownerId,
        string? kind,
        bool includeUnserviceable,
        CancellationToken cancellationToken = default
    );
}
