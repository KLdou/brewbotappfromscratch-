using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Tests.Communication.BrewDay;

internal sealed class StubBrewDayActorContext(Guid userId, bool canMutateDomain)
    : IApplicationActorContext
{
    public Guid UserId { get; } = userId;

    public bool CanMutateDomain { get; } = canMutateDomain;
}

internal sealed class RecordingBrewSessionProgressQueries : IBrewSessionProgressQueries
{
    private readonly List<(BrewSessionProgressQuery Query, CancellationToken Token)> calls = [];

    public IReadOnlyList<(BrewSessionProgressQuery Query, CancellationToken Token)> Calls =>
        this.calls;

    public Func<
        BrewSessionProgressQuery,
        CancellationToken,
        Task<QueryResult<BrewSessionProgress>>
    >? Handler { get; set; }

    public Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
        BrewSessionProgressQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.calls.Add((query, cancellationToken));
        if (this.Handler is not null)
        {
            return this.Handler(query, cancellationToken);
        }

        throw new InvalidOperationException("Unexpected GetSessionProgressAsync call.");
    }
}

internal sealed class RecordingSessionReminderReadQueries : ISessionReminderReadQueries
{
    private readonly List<(SessionRemindersQuery Query, CancellationToken Token)> calls = [];

    public IReadOnlyList<(SessionRemindersQuery Query, CancellationToken Token)> Calls =>
        this.calls;

    public Func<
        SessionRemindersQuery,
        CancellationToken,
        Task<QueryResult<SessionRemindersPage>>
    >? Handler { get; set; }

    public Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
        SessionRemindersQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.calls.Add((query, cancellationToken));
        if (this.Handler is not null)
        {
            return this.Handler(query, cancellationToken);
        }

        throw new InvalidOperationException("Unexpected GetSessionRemindersAsync call.");
    }
}
