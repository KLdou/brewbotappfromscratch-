using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSqlTranslationTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid measurementId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid deviceId = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static readonly Guid stepId = Guid.Parse("50000000-0000-0000-0000-000000000005");

    [Fact]
    public void Write_projection_queryables_translate_to_postgres_sql_without_client_evaluation()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var opSql = BrewMeasurementWriteRepository
            .BuildExistingOperationQueryable(db.Set<DomainOperationRow>(), ownerId, "k1")
            .ToQueryString();
        Assert.Contains("domain_operation", opSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", opSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("idempotency_key", opSql, StringComparison.OrdinalIgnoreCase);

        var settingsSql = BrewMeasurementWriteRepository
            .BuildOwnerSettingsQueryable(db.Set<UserSettingsRow>(), ownerId)
            .ToQueryString();
        Assert.Contains("user_settings", settingsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", settingsSql, StringComparison.OrdinalIgnoreCase);

        var deviceSql = BrewMeasurementWriteRepository
            .BuildOwnedDeviceQueryable(
                db.Set<MeasurementDeviceRow>(),
                db.Set<EquipmentRow>(),
                ownerId,
                deviceId
            )
            .ToQueryString();
        Assert.Contains("measurement_device", deviceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("equipment", deviceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", deviceSql, StringComparison.OrdinalIgnoreCase);

        var targetSelStatesSql = BrewMeasurementWriteRepository
            .BuildTargetSelectionStatesQueryable(
                db.Set<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                measurementId
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            targetSelStatesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "concurrency_version",
            targetSelStatesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("user_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_id", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", targetSelStatesSql, StringComparison.OrdinalIgnoreCase);

        var roleSelStateSql = BrewMeasurementWriteRepository
            .BuildRoleSelectionStateQueryable(
                db.Set<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                "FG"
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            roleSelStateSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("concurrency_version", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", roleSelStateSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role", roleSelStateSql, StringComparison.OrdinalIgnoreCase);

        var stepSql = BrewMeasurementWriteRepository
            .BuildOwnedStepExistsQueryable(db.Set<BrewSessionStepRow>(), ownerId, sessionId, stepId)
            .ToQueryString();
        Assert.Contains("brew_session_step", stepSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", stepSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", stepSql, StringComparison.OrdinalIgnoreCase);

        var msgSql = BrewMeasurementWriteRepository
            .BuildOwnedConfirmationMessageQueryable(
                db.Set<ConversationMessageRow>(),
                ownerId,
                stepId
            )
            .ToQueryString();
        Assert.Contains("conversation_message", msgSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", msgSql, StringComparison.OrdinalIgnoreCase);

        var batchSql = BrewMeasurementWriteRepository
            .BuildOwnedMeasurementCurrentRevisionBatchQueryable(
                db.Set<BrewMeasurementRow>(),
                db.Set<MeasurementRevisionRow>(),
                ownerId,
                sessionId,
                [measurementId]
            )
            .ToQueryString();
        Assert.Contains("brew_measurement", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_revision", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("current_revision_id", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wort_correction_factor", batchSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notes", batchSql, StringComparison.OrdinalIgnoreCase);

        var historySql = BrewMeasurementWriteRepository
            .BuildCommittedOperationHistoryQueryable(
                db.Set<MeasurementRevisionRow>(),
                db.Set<BrewMeasurementRow>(),
                db.Set<DomainOperationRow>(),
                ownerId,
                stepId
            )
            .ToQueryString();
        Assert.Contains("measurement_revision", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_measurement", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("domain_operation", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LEFT JOIN", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("operation_id", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_id", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "confirmation_source_message_id",
            historySql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "confirmation_callback_digest",
            historySql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("confirmed_preview_hash", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("confirmed_at", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("length(", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("= 32", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "00000000-0000-0000-0000-000000000000",
            historySql,
            StringComparison.OrdinalIgnoreCase
        );
        // Verify exact JOIN and WHERE predicates, not just column names in SELECT
        var fromAndJoins = historySql[
            historySql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase)..
        ];
        var revAliasMatch = System.Text.RegularExpressions.Regex.Match(
            fromAndJoins,
            @"FROM\s+""?brew""?\.""?measurement_revision""?\s+AS\s+""?(?<rev>\w+)""?",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
        );
        Assert.True(
            revAliasMatch.Success,
            $"Missing FROM brew.measurement_revision in:\n{historySql}"
        );
        var revAlias = revAliasMatch.Groups["rev"].Value;

        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                fromAndJoins,
                $@"INNER\s+JOIN\s+""?brew""?\.""?domain_operation""?\s+AS\s+""?(?<op>\w+)""?\s+ON\s+""?{revAlias}""?\.""?user_id""?\s*=\s*""?\k<op>""?\.""?user_id""?\s+AND\s+""?{revAlias}""?\.""?operation_id""?\s*=\s*""?\k<op>""?\.""?id""?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact INNER JOIN brew.domain_operation predicate in:\n{historySql}"
        );
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                fromAndJoins,
                $@"LEFT\s+JOIN\s+""?brew""?\.""?brew_measurement""?\s+AS\s+""?(?<meas>\w+)""?\s+ON\s+""?{revAlias}""?\.""?user_id""?\s*=\s*""?\k<meas>""?\.""?user_id""?\s+AND\s+""?{revAlias}""?\.""?brew_session_id""?\s*=\s*""?\k<meas>""?\.""?brew_session_id""?\s+AND\s+""?{revAlias}""?\.""?measurement_id""?\s*=\s*""?\k<meas>""?\.""?id""?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact LEFT JOIN brew.brew_measurement predicate in:\n{historySql}"
        );
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                fromAndJoins,
                $@"WHERE\s+""?{revAlias}""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?{revAlias}""?\.""?operation_id""?\s*=\s*@operationId",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact WHERE predicate in:\n{historySql}"
        );
        // Ensure raw confirmation evidence bytes / message GUID are never directly projected in SELECT
        ConfirmationEvidenceSqlGuard.AssertNoRawConfirmationEvidence(historySql);
        Assert.DoesNotContain(
            "current_revision_id",
            historySql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotMatch(
            new System.Text.RegularExpressions.Regex(
                "(?<!confirmation_)source_message_id",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            historySql
        );
        Assert.DoesNotContain(
            "brew_measurement_selection",
            historySql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("user_settings", historySql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("measurement_device", historySql, StringComparison.OrdinalIgnoreCase);

        var laterRevSql = BrewMeasurementWriteRepository
            .BuildHasLaterMeasurementRevisionQueryable(
                db.Set<MeasurementRevisionRow>(),
                ownerId,
                sessionId,
                measurementId,
                1
            )
            .ToQueryString();
        Assert.Contains("measurement_revision", laterRevSql, StringComparison.OrdinalIgnoreCase);
        var laterFromAndWhere = laterRevSql[
            laterRevSql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase)..
        ];
        var laterAliasMatch = System.Text.RegularExpressions.Regex.Match(
            laterFromAndWhere,
            @"FROM\s+""?brew""?\.""?measurement_revision""?\s+AS\s+""?(?<rev>\w+)""?",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
        );
        Assert.True(
            laterAliasMatch.Success,
            $"Missing FROM brew.measurement_revision in:\n{laterRevSql}"
        );
        var laterAlias = laterAliasMatch.Groups["rev"].Value;
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                laterFromAndWhere,
                $@"WHERE\s+""?{laterAlias}""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?{laterAlias}""?\.""?brew_session_id""?\s*=\s*@sessionId\s+AND\s+""?{laterAlias}""?\.""?measurement_id""?\s*=\s*@measurementId\s+AND\s+""?{laterAlias}""?\.""?revision_number""?\s*>\s*@currentRevisionNumber",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact WHERE predicate in:\n{laterRevSql}"
        );
        Assert.DoesNotContain("is_void", laterRevSql, StringComparison.OrdinalIgnoreCase);

        // Selection/Correction replay projections (v1/v2 audit + links + evidence + batch revisions + batch corrections)
        var auditsSql = BrewMeasurementWriteRepository
            .BuildOperationAuditsQueryable(db.Set<DomainAuditRow>(), ownerId, stepId)
            .ToQueryString();
        Assert.Contains("domain_audit", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new System.Text.RegularExpressions.Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?operation_id""?\s*=\s*@operationId",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            auditsSql
        );
        Assert.DoesNotContain("entity_kind =", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("action =", auditsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("entity_id =", auditsSql, StringComparison.OrdinalIgnoreCase);

        var evidenceSql = BrewMeasurementWriteRepository
            .BuildOperationConfirmationEvidenceQueryable(
                db.Set<DomainOperationRow>(),
                ownerId,
                stepId
            )
            .ToQueryString();
        Assert.Contains("domain_operation", evidenceSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new System.Text.RegularExpressions.Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*@operationId",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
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
        ConfirmationEvidenceSqlGuard.AssertNoRawConfirmationEvidence(evidenceSql);
        Assert.DoesNotMatch(
            new System.Text.RegularExpressions.Regex(
                "(?<!confirmation_)source_message_id",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            evidenceSql
        );

        var histRevsSql = BrewMeasurementWriteRepository
            .BuildHistoricalRevisionsBatchQueryable(
                db.Set<MeasurementRevisionRow>(),
                db.Set<BrewMeasurementRow>(),
                ownerId,
                sessionId,
                [stepId]
            )
            .ToQueryString();
        var hrFrom = histRevsSql[
            histRevsSql.IndexOf("FROM ", StringComparison.OrdinalIgnoreCase)..
        ];
        var hrRevAlias = System
            .Text.RegularExpressions.Regex.Match(
                hrFrom,
                @"FROM\s+""?brew""?\.""?measurement_revision""?\s+AS\s+""?(?<rev>\w+)""?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            )
            .Groups["rev"]
            .Value;
        Assert.False(
            string.IsNullOrEmpty(hrRevAlias),
            $"Missing FROM brew.measurement_revision:\n{histRevsSql}"
        );
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                hrFrom,
                $@"LEFT\s+JOIN\s+""?brew""?\.""?brew_measurement""?\s+AS\s+""?(?<m>\w+)""?\s+ON\s+""?{hrRevAlias}""?\.""?user_id""?\s*=\s*""?\k<m>""?\.""?user_id""?\s+AND\s+""?{hrRevAlias}""?\.""?brew_session_id""?\s*=\s*""?\k<m>""?\.""?brew_session_id""?\s+AND\s+""?{hrRevAlias}""?\.""?measurement_id""?\s*=\s*""?\k<m>""?\.""?id""?",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact LEFT JOIN brew.brew_measurement:\n{histRevsSql}"
        );
        Assert.True(
            System.Text.RegularExpressions.Regex.IsMatch(
                hrFrom,
                $@"WHERE\s+""?{hrRevAlias}""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?{hrRevAlias}""?\.""?brew_session_id""?\s*=\s*@sessionId\s+AND\s+""?{hrRevAlias}""?\.""?id""?\s*=\s*ANY\s*\(\s*@revisionIds\s*\)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            $"Missing exact WHERE owner/session/revisionIds:\n{histRevsSql}"
        );
        Assert.DoesNotContain(
            "current_revision_id",
            histRevsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("notes", histRevsSql, StringComparison.OrdinalIgnoreCase);

        var histCorrsSql = BrewMeasurementWriteRepository
            .BuildHistoricalCorrectionsBatchQueryable(
                db.Set<MeasurementCorrectionRow>(),
                ownerId,
                sessionId,
                [stepId]
            )
            .ToQueryString();
        Assert.Contains("measurement_correction", histCorrsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(
            new System.Text.RegularExpressions.Regex(
                @"WHERE\s+""?\w+""?\.""?user_id""?\s*=\s*@ownerId\s+AND\s+""?\w+""?\.""?brew_session_id""?\s*=\s*@sessionId\s+AND\s+""?\w+""?\.""?id""?\s*=\s*ANY\s*\(\s*@correctionIds\s*\)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
            ),
            histCorrsSql
        );
        Assert.Contains("original_extract_brix", histCorrsSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ORDER BY", histCorrsSql, StringComparison.OrdinalIgnoreCase);

        var selectedRolesSql = BrewMeasurementWriteRepository
            .BuildSelectedRolesForMeasurementQueryable(
                db.Set<BrewMeasurementSelectionRow>(),
                ownerId,
                sessionId,
                measurementId
            )
            .ToQueryString();
        Assert.Contains(
            "brew_measurement_selection",
            selectedRolesSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("user_id", selectedRolesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", selectedRolesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("measurement_id", selectedRolesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("role", selectedRolesSql, StringComparison.OrdinalIgnoreCase);

        var calcScopeSql = BrewMeasurementWriteRepository
            .BuildCalculationScopeQueryable(
                db.Set<BrewCalculationRow>(),
                ownerId,
                sessionId,
                stepId
            )
            .ToQueryString();
        Assert.Contains("brew_calculation", calcScopeSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("user_id", calcScopeSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_session_id", calcScopeSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("scope", calcScopeSql, StringComparison.OrdinalIgnoreCase);

        var calcInputCorrsSql = BrewMeasurementWriteRepository
            .BuildCalculationInputCorrectionsQueryable(
                db.Set<CalculationMeasurementInputRow>(),
                db.Set<MeasurementCorrectionRow>(),
                ownerId,
                sessionId,
                stepId,
                deviceId,
                ["OG", "FG"]
            )
            .ToQueryString();
        Assert.Contains(
            "calculation_measurement_input",
            calcInputCorrsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "measurement_correction",
            calcInputCorrsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains("LEFT JOIN", calcInputCorrsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("formula_key", calcInputCorrsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("formula_version", calcInputCorrsSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "original_extract_revision_id",
            calcInputCorrsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "original_extract_brix",
            calcInputCorrsSql,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.Contains(
            "unavailable_reason",
            calcInputCorrsSql,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Raw_confirmation_evidence_select_guard_catches_direct_projections_and_allows_derived_expressions()
    {
        var forbiddenCases = new (string Sql, string Column)[]
        {
            (
                "SELECT d.id, d.confirmation_callback_digest FROM brew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.\"confirmation_callback_digest\"\nFROM brew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.\"confirmation_callback_digest\"  \r\nFROM brew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.confirmation_source_message_id FROM brew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
            (
                "SELECT d.id, d.\"confirmation_source_message_id\"\nFROM brew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
            (
                "SELECT d.id, d.\"confirmation_source_message_id\"\r\nFROM brew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
            (
                "SELECT d.confirmation_callback_digest, d.id FROM brew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.\"confirmation_source_message_id\", d.id FROM brew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
            (
                "SELECT d.id, d.confirmation_callback_digest AS digest FROM brew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.\"confirmation_source_message_id\" AS \"msg_id\"\nFROM brew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
            (
                "SELECT d.id, d.\"confirmation_callback_digest\"\nFROM\nbrew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.confirmation_callback_digest\r\nFROM\r\nbrew.domain_operation AS d",
                "confirmation_callback_digest"
            ),
            (
                "SELECT d.id, d.confirmation_source_message_id\r\nFROM\r\nbrew.domain_operation AS d",
                "confirmation_source_message_id"
            ),
        };

        foreach (var (sql, column) in forbiddenCases)
        {
            Assert.True(
                ConfirmationEvidenceSqlGuard.TryExtractSelectList(sql, out var selectList),
                $"Expected SELECT list extraction to succeed for:\n{sql}"
            );
            Assert.True(
                ConfirmationEvidenceSqlGuard.ContainsDirectColumnProjection(selectList, column),
                $"Expected '{column}' to be classified as direct projection in:\n{selectList}"
            );
        }

        var allowedSqls = new[]
        {
            "SELECT d.id, length(d.\"confirmation_callback_digest\") = 32 AS has_digest FROM brew.domain_operation AS d",
            "SELECT d.id, d.\"confirmation_callback_digest\" IS NOT NULL AS has_digest\nFROM brew.domain_operation AS d",
            "SELECT d.id, d.\"confirmation_source_message_id\" IS NOT NULL AND d.\"confirmation_source_message_id\" <> '00000000-0000-0000-0000-000000000000' AS has_msg\nFROM\nbrew.domain_operation AS d",
            "SELECT d.id, length(d.confirmation_callback_digest) = 32 AS has_digest\r\nFROM\r\nbrew.domain_operation AS d",
            "-- @ownerId='10000000-0000-0000-0000-000000000001'\r\nSELECT d.id, d.confirmation_callback_digest IS NOT NULL AS has_digest\nFROM brew.domain_operation AS d",
        };

        foreach (var sql in allowedSqls)
        {
            Assert.True(
                ConfirmationEvidenceSqlGuard.TryExtractSelectList(sql, out var selectList),
                $"Expected SELECT list extraction to succeed for:\n{sql}"
            );
            Assert.False(
                ConfirmationEvidenceSqlGuard.ContainsDirectColumnProjection(
                    selectList,
                    "confirmation_callback_digest"
                ),
                $"Unexpected direct digest classification in:\n{selectList}"
            );
            Assert.False(
                ConfirmationEvidenceSqlGuard.ContainsDirectColumnProjection(
                    selectList,
                    "confirmation_source_message_id"
                ),
                $"Unexpected direct source message id classification in:\n{selectList}"
            );
        }

        var invalidBoundarySqls = new[]
        {
            "",
            "   \r\n\t ",
            "FROM brew.domain_operation AS d",
            "SELECT d.id",
            "SELECT   FROM brew.domain_operation AS d",
            "SELECT d.id FROM",
            "SELECT d.id FROM   \r\n",
            "-- SELECT d.id FROM brew.domain_operation AS d",
        };

        foreach (var badSql in invalidBoundarySqls)
        {
            Assert.False(
                ConfirmationEvidenceSqlGuard.TryExtractSelectList(badSql, out _),
                $"Expected SELECT list extraction to fail for invalid boundary SQL:\n{badSql}"
            );
            Assert.Throws<Xunit.Sdk.TrueException>(() =>
                ConfirmationEvidenceSqlGuard.ExtractSelectListOrFail(badSql)
            );
        }
    }
}
