using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.Infrastructure.Persistence.Models.Communication;

public sealed class AiQuotaReservationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid CorrelationId { get; set; }
    public DateOnly UsageDay { get; set; }
    public string Resource { get; set; } = null!;
    public int ReservedUnits { get; set; }
    public long? ChargedUnits { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
}
