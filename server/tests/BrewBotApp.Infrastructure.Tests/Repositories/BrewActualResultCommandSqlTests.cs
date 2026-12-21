using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandSqlTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid operationId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid calculationId = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static readonly Guid corrAId = Guid.Parse("50000000-0000-0000-0000-000000000005");
    private static readonly Guid corrBId = Guid.Parse("60000000-0000-0000-0000-000000000006");

    [Fact]
    public void Recalculate_queryables_translate_to_postgres_sql_with_composite_owner_keys_narrow_projections_and_no_digest_bytes()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        // 1. Existing operation lookup (no callback digest bytes selected)
        var opSql = BrewActualResultWriteRepository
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
        var opSelectEnd = opSql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase);
        Assert.True(opSelectEnd > 0);
        var opSelect = opSql[..opSelectEnd];
        Assert.DoesNotMatch(
            new Regex(@"""?confirmation_callback_digest""?\s*(?:,|AS\b)", RegexOptions.IgnoreCase),
            opSelect
        );

        // 2. Operation audits lookup (unfiltered by entity_kind / action)
        var auditsSql = BrewActualResultWriteRepository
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

        // 3. Replay calculation lookup
        var calcSql = BrewActualResultWriteRepository
            .BuildReplayCalculationQueryable(db.Set<BrewCalculationRow>(), ownerId, calculationId)
            .ToQueryString();
        Assert.Contains("brew_calculation", calcSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*@calculationId",
                RegexOptions.IgnoreCase
            ),
            calcSql
        );
        Assert.Contains("missing_input_codes", calcSql, StringComparison.OrdinalIgnoreCase);

        // 4. Replay measurement inputs batch (LEFT JOIN revision + correction with composite keys)
        var measSql = BrewActualResultWriteRepository
            .BuildReplayMeasurementInputsBatchQueryable(
                db.Set<CalculationMeasurementInputRow>(),
                db.Set<MeasurementRevisionRow>(),
                db.Set<MeasurementCorrectionRow>(),
                ownerId,
                calculationId
            )
            .ToQueryString();
        Assert.Contains(
            "calculation_measurement_input",
            measSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("LEFT JOIN", measSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_revision", measSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_correction", measSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?calculation_id""?\s*=\s*@calculationId",
                RegexOptions.IgnoreCase
            ),
            measSql
        );
        Assert.DoesNotContain("notes", measSql, StringComparison.OrdinalIgnoreCase);

        // 5. Replay usage inputs batch (LEFT JOIN brew_usage_revision with composite keys)
        var usageSql = BrewActualResultWriteRepository
            .BuildReplayUsageInputsBatchQueryable(
                db.Set<CalculationUsageInputRow>(),
                db.Set<BrewUsageRevisionRow>(),
                ownerId,
                calculationId
            )
            .ToQueryString();
        Assert.Contains("calculation_usage_input", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LEFT JOIN", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_usage_revision", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?calculation_id""?\s*=\s*@calculationId",
                RegexOptions.IgnoreCase
            ),
            usageSql
        );
        Assert.DoesNotContain("notes", usageSql, StringComparison.OrdinalIgnoreCase);

        // 6. Created corrections existence batch
        var corrSql = BrewActualResultWriteRepository
            .BuildCreatedCorrectionsBatchQueryable(
                db.Set<MeasurementCorrectionRow>(),
                ownerId,
                sessionId,
                [corrAId, corrBId]
            )
            .ToQueryString();
        Assert.Contains("measurement_correction", corrSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?brew_session_id""?\s*=\s*@sessionId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*ANY\s*\(\s*@correctionIds\s*\)",
                RegexOptions.IgnoreCase
            ),
            corrSql
        );
    }
}
