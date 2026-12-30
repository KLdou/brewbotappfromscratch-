using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramIdentitySqlTests
{
    [Fact]
    public void Resolve_queryable_translates_to_bounded_postgres_sql_with_expected_filters_joins_and_scalar_projection()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var sql = TelegramIdentityReadRepository
            .BuildResolveQueryable(
                db.Set<UserIdentityRow>(),
                db.Set<AppUserRow>(),
                db.Set<TelegramAccessRow>(),
                123456789L
            )
            .ToQueryString();

        // Expected tables and joins
        Assert.Matches(new Regex(@"""?brew""?\.""?user_identity""?", RegexOptions.IgnoreCase), sql);
        Assert.Matches(new Regex(@"""?brew""?\.""?app_user""?", RegexOptions.IgnoreCase), sql);
        Assert.Matches(
            new Regex(@"""?brew""?\.""?telegram_access""?", RegexOptions.IgnoreCase),
            sql
        );
        Assert.Contains("INNER JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"ON\s+""?\w+""?\.""?user_id""?\s*=\s*""?\w+""?\.""?id""?",
                RegexOptions.IgnoreCase
            ),
            sql
        );

        // Exact provider, invariant canonical external ID, active identity & user, nonempty IDs, allowlist sender ID
        Assert.Contains("'Telegram'", sql, StringComparison.Ordinal);
        Assert.Contains("external_user_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("123456789", sql, StringComparison.Ordinal);
        Assert.Matches(
            new Regex(@"""?\w+""?\.""?archived_at""?\s+IS\s+NULL", RegexOptions.IgnoreCase),
            sql
        );
        Assert.Equal(
            2,
            Regex
                .Matches(sql, @"""?\w+""?\.""?archived_at""?\s+IS\s+NULL", RegexOptions.IgnoreCase)
                .Count
        );
        Assert.Contains("00000000-0000-0000-0000-000000000000", sql, StringComparison.Ordinal);
        Assert.Contains("telegram_user_id", sql, StringComparison.OrdinalIgnoreCase);

        // Scalar projection only (UserId, IdentityId, Allowed) — no PII, admin, chat or changed_by columns
        Assert.Contains("allowed", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("display_name", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("is_admin", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("telegram_chat_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("changed_by_user_id", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("note", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("created_at", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("updated_at", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("concurrency_version", sql, StringComparison.OrdinalIgnoreCase);

        // Deterministic ordering and bounded results (LIMIT 2)
        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(new Regex(@"LIMIT\s+(@\w+|2)\b", RegexOptions.IgnoreCase), sql);

        // No entities tracked in DbContext
        Assert.Empty(db.ChangeTracker.Entries());
    }
}
