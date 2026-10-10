using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class IdentityRoundTripTests
{
    [Fact]
    public async Task AppUser_owned_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = IdentityGraph.Create();

        await using (var context = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(context);
            var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
            await unitOfWork.ExecuteAsync<object?>(
                (_, cancellationToken) =>
                {
                    context.AppUsers.Add(graph.User);
                    context.Set<UserIdentityRow>().Add(graph.Identity);
                    context.Set<TelegramAccessRow>().AddRange(graph.TelegramAccess);
                    context.Set<ApiSessionRow>().Add(graph.ApiSession);
                    context.Set<UserSettingsRow>().Add(graph.Settings);
                    return Task.FromResult<object?>(null);
                }
            );
        }

        var updateTime = new DateTimeOffset(2039, 3, 4, 5, 6, 7, TimeSpan.Zero);
        await using (var update = database.CreateContext(new FixedTimeProvider(updateTime)))
        {
            await database.AssertRuntimeIdentityAsync(update);
            var storedUser = await update.AppUsers.SingleAsync(row => row.Id == graph.User.Id);
            var originalCreatedAt = storedUser.CreatedAt;
            var originalVersion = storedUser.ConcurrencyVersion;
            storedUser.DisplayName = "Updated display name";
            var unitOfWork = new EfUnitOfWork(update, new FixedTimeProvider(updateTime));
            await unitOfWork.ExecuteAsync<object?>((_, _) => Task.FromResult<object?>(null));
            Assert.Equal(originalCreatedAt, storedUser.CreatedAt);
            Assert.Equal(originalVersion + 1, storedUser.ConcurrencyVersion);
            Assert.Equal(updateTime, storedUser.UpdatedAt);
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        Assert.Equal(
            "roundtrip-telegram-user",
            (
                await read.Set<UserIdentityRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Identity.Id)
            ).ExternalUserId
        );
        var accessRows = await read.Set<TelegramAccessRow>()
            .AsNoTracking()
            .Where(row => row.ChangedByUserId == graph.User.Id)
            .OrderBy(row => row.TelegramUserId)
            .ToListAsync();
        Assert.Equal(2, accessRows.Count);
        Assert.True(accessRows[0].Allowed);
        Assert.False(accessRows[1].Allowed);
        Assert.Equal(
            graph.ApiSession.TokenDigest,
            (
                await read.Set<ApiSessionRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.ApiSession.Id)
            ).TokenDigest
        );
        var settings = await read.Set<UserSettingsRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Settings.Id);
        Assert.Equal("Europe/Minsk", settings.TimeZone);
        Assert.True(settings.RemindersEnabled);
        Assert.Null(settings.DensityMethod);
        var user = await read.AppUsers.AsNoTracking().SingleAsync(row => row.Id == graph.User.Id);
        Assert.Equal("Updated display name", user.DisplayName);
        Assert.Equal(updateTime, user.UpdatedAt);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
