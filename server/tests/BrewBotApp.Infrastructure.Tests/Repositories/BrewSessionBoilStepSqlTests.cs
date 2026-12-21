using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepSqlTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid stepAId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid stepBId = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static readonly Guid messageId = Guid.Parse("50000000-0000-0000-0000-000000000005");
    private static readonly Guid operationId = Guid.Parse("60000000-0000-0000-0000-000000000006");

    [Fact]
    public void Boil_step_queryables_translate_to_postgres_sql_with_composite_keys_narrow_projections_and_redacted_evidence()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var opSql = BrewSessionBoilStepWriteRepository
            .BuildExistingOperationQueryable(db.Set<DomainOperationRow>(), ownerId, "k1")
            .ToQueryString();
        Assert.Contains("domain_operation", opSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?idempotency_key""?\s*=\s*@idempotencyKey",
                RegexOptions.IgnoreCase
            ),
            opSql
        );
        Assert.DoesNotContain(
            "confirmation_callback_digest",
            opSql,
            StringComparison.OrdinalIgnoreCase
        );

        var stepsSql = BrewSessionBoilStepWriteRepository
            .BuildOwnedStepsBatchQueryable(
                db.Set<BrewSessionStepRow>(),
                ownerId,
                sessionId,
                [stepAId, stepBId]
            )
            .ToQueryString();
        Assert.Contains("brew_session_step", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?brew_session_id""?\s*=\s*@sessionId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*ANY\s*\(\s*@stepIds\s*\)",
                RegexOptions.IgnoreCase
            ),
            stepsSql
        );
        Assert.Contains("brew_plan_id", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("plan_revision_id", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("concurrency_version", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name_snapshot", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("actual_start_at", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("actual_end_at", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notes", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("estimated_start_at", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("estimated_end_at", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("parent_step_id", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("plan_step_id", stepsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("brew_plan\"", stepsSql, StringComparison.OrdinalIgnoreCase);

        var msgSql = BrewSessionBoilStepWriteRepository
            .BuildOwnedConfirmationMessageQueryable(
                db.Set<ConversationMessageRow>(),
                ownerId,
                messageId
            )
            .ToQueryString();
        Assert.Contains("conversation_message", msgSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*@messageId",
                RegexOptions.IgnoreCase
            ),
            msgSql
        );
        Assert.DoesNotContain("text", msgSql, StringComparison.OrdinalIgnoreCase);

        var auditsSql = BrewSessionBoilStepWriteRepository
            .BuildOperationAuditsQueryable(db.Set<DomainAuditRow>(), ownerId, operationId)
            .ToQueryString();
        Assert.Contains("domain_audit", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?operation_id""?\s*=\s*@operationId",
                RegexOptions.IgnoreCase
            ),
            auditsSql
        );
        Assert.DoesNotContain("entity_kind =", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("action =", auditsSql, StringComparison.OrdinalIgnoreCase);

        var evidenceSql = BrewSessionBoilStepWriteRepository
            .BuildOperationConfirmationEvidenceQueryable(
                db.Set<DomainOperationRow>(),
                ownerId,
                operationId
            )
            .ToQueryString();
        Assert.Contains("domain_operation", evidenceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*@operationId",
                RegexOptions.IgnoreCase
            ),
            evidenceSql
        );
        Assert.Contains("length(", evidenceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("= 32", evidenceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "00000000-0000-0000-0000-000000000000",
            evidenceSql,
            StringComparison.OrdinalIgnoreCase
        );

        var evSelectEnd = evidenceSql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase);
        Assert.True(evSelectEnd > 0);
        var evSelect = evidenceSql[..evSelectEnd];
        Assert.DoesNotMatch(
            new Regex(@"""?confirmation_callback_digest""?\s*(?:,|AS\b)", RegexOptions.IgnoreCase),
            evSelect
        );
        Assert.DoesNotMatch(
            new Regex(
                @"""?confirmation_source_message_id""?\s*(?:,|AS\b)",
                RegexOptions.IgnoreCase
            ),
            evSelect
        );
        Assert.DoesNotMatch(
            new Regex("(?<!confirmation_)source_message_id", RegexOptions.IgnoreCase),
            evidenceSql
        );
    }
}
