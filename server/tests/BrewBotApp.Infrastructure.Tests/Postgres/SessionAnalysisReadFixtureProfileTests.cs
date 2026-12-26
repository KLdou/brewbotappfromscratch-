using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisReadFixtureProfileTests
{
    private const string profileId = "session-analysis-v1";
    private const string manifestName = "session-analysis-fixtures.manifest.json";
    private const string schemaSha =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";

    private static readonly string[] expectedMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    private static readonly string[] expectedTables =
    [
        "app_user",
        "beer_style",
        "brew_calculation",
        "brew_event",
        "brew_ingredient_usage",
        "brew_measurement",
        "brew_measurement_selection",
        "brew_plan",
        "brew_plan_equipment",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_plan_water",
        "brew_plan_water_addition",
        "brew_session",
        "brew_session_step",
        "brew_usage_revision",
        "calculation_measurement_input",
        "calculation_usage_input",
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "ingredient_reference",
        "inventory_item",
        "inventory_reservation",
        "inventory_transaction",
        "measurement_correction",
        "measurement_device",
        "measurement_revision",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "usage_ledger_allocation",
        "water_profile",
    ];

    [Fact]
    public void Profile_is_registered_with_exact_id_and_manifest_filename()
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        Assert.Equal(profileId, ReadFixtureProfiles.SessionAnalysisId);
        Assert.Equal(profileId, profile.Id);
        Assert.Equal(manifestName, ReadFixtureProfiles.GetManifestFileName(profileId));
        Assert.Equal("baseline-v1", ReadFixtureProfiles.Resolve().Id);
        Assert.Equal("actual-results-v1", ReadFixtureProfiles.Resolve("actual-results-v1").Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("SESSION-ANALYSIS-V1")]
    [InlineData(" session-analysis-v1 ")]
    [InlineData("session-analysis-v1 ")]
    [InlineData("unknown-profile-v9")]
    public void Unknown_blank_or_case_variant_profile_ids_are_rejected(string candidate)
    {
        Assert.Throws<InvalidOperationException>(() => ReadFixtureProfiles.Resolve(candidate));
    }

    [Fact]
    public void Generated_manifest_has_exact_36_tables_pinned_migrations_and_preserves_untouched_predecessors()
    {
        var generated = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        Assert.Equal(schemaSha, generated.SchemaSha256);
        Assert.Equal(expectedMigrations, generated.Migrations);
        Assert.Equal(36, generated.Tables.Count);
        Assert.Equal(expectedTables, generated.Tables.Select(t => t.TableName).ToArray());
        Assert.Matches("^[0-9a-f]{64}$", generated.FixtureSha256);
        Assert.Matches("^[0-9a-f]{64}$", generated.FixtureSourceSha256);
        Assert.Matches("^[0-9a-f]{64}$", generated.MigrationSourceSha256);

        var predecessor = ReadFixtureProfiles.GenerateExpectedManifest(
            ReadFixtureProfiles.ActualResultsId
        );
        var updatedTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "domain_operation",
            "brew_ingredient_usage",
            "brew_usage_revision",
        };
        foreach (var prevTable in predecessor.Tables)
        {
            var currentTable = Assert.Single(
                generated.Tables,
                t => t.TableName == prevTable.TableName
            );
            if (!updatedTables.Contains(prevTable.TableName))
            {
                Assert.Equal(prevTable, currentTable);
            }
            else
            {
                Assert.True(currentTable.RowCount > prevTable.RowCount);
                Assert.NotEqual(prevTable.ContentSha256, currentTable.ContentSha256);
            }
        }

        // Empty usage ledger must still carry valid 0-row SHA-256 entry
        var ledger = Assert.Single(generated.Tables, t => t.TableName == "usage_ledger_allocation");
        Assert.Equal(0, ledger.RowCount);
        Assert.Equal(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            ledger.ContentSha256
        );
    }

    [Fact]
    public void Checked_in_manifest_matches_generated_snapshot_and_fails_closed_when_stale()
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        var loaded = profile.LoadExpectedManifest();
        var generated = ReadFixtureProfiles.GenerateExpectedManifest(profileId);
        Assert.True(loaded.Matches(generated, out var drift), drift);

        var stale = loaded with { FixtureSha256 = new string('0', 64) };
        Assert.False(stale.Matches(generated, out var staleReason));
        Assert.False(string.IsNullOrWhiteSpace(staleReason));
    }

    [Fact]
    public async Task Queries_translate_to_postgresql_with_explicit_untracked_projections_and_honor_cancellation()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused_sql_test;Username=u")
            .Options;
        await using var db = new BrewBotDbContext(options);

        var refSql = SessionAnalysisFixtureQueries.IngredientReferences(db).ToQueryString();
        Assert.Contains("ingredient_reference", refSql, StringComparison.Ordinal);
        Assert.Contains("source_document_version_id", refSql, StringComparison.Ordinal);
        Assert.Contains("extract_basis", refSql, StringComparison.Ordinal);
        Assert.DoesNotContain("WHERE false", refSql, StringComparison.OrdinalIgnoreCase);

        var eventSql = SessionAnalysisFixtureQueries.BrewEvents(db).ToQueryString();
        Assert.Contains("brew_event", eventSql, StringComparison.Ordinal);
        Assert.Contains("metadata", eventSql, StringComparison.Ordinal);
        Assert.DoesNotContain("WHERE false", eventSql, StringComparison.OrdinalIgnoreCase);

        var ledgerSql = SessionAnalysisFixtureQueries.UsageLedgerAllocations(db).ToQueryString();
        Assert.Contains("usage_ledger_allocation", ledgerSql, StringComparison.Ordinal);
        Assert.Contains("reverses_id", ledgerSql, StringComparison.Ordinal);
        Assert.DoesNotContain("WHERE false", ledgerSql, StringComparison.OrdinalIgnoreCase);

        // Ensure no knowledge tables are queried by reader projections
        Assert.DoesNotContain("knowledge_document", refSql, StringComparison.Ordinal);
        Assert.DoesNotContain("knowledge_document", eventSql, StringComparison.Ordinal);
        Assert.DoesNotContain("knowledge_document", ledgerSql, StringComparison.Ordinal);

        // Cancellation honored before opening/using connection
        var profile = ReadFixtureProfiles.Resolve(profileId);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using var unusedConn = new Npgsql.NpgsqlConnection();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            profile.ComputeLiveTableManifestsAsync(unusedConn, cts.Token)
        );
    }

    [Fact]
    public void Json_canonicalization_sorts_keys_normalizes_whitespace_and_distinguishes_sql_null_from_json_null()
    {
        Assert.Null(SessionAnalysisFixtureEncoder.CanonicalizeJson(null));

        using var jsonNull = JsonDocument.Parse("null");
        var encodedNull = SessionAnalysisFixtureEncoder.CanonicalizeJson(jsonNull);
        Assert.NotNull(encodedNull);
        Assert.Equal("JSON:null", encodedNull);

        using var docA = JsonDocument.Parse("""{ "b": 105.00, "a": { "y": true, "x": "hi" } }""");
        using var docB = JsonDocument.Parse("""{"a":{"x":"hi","y":true},"b":105}""");
        Assert.Equal(
            SessionAnalysisFixtureEncoder.CanonicalizeJson(docA),
            SessionAnalysisFixtureEncoder.CanonicalizeJson(docB)
        );

        using var docC = JsonDocument.Parse("""{"a":{"x":"hi","y":false},"b":105}""");
        Assert.NotEqual(
            SessionAnalysisFixtureEncoder.CanonicalizeJson(docA),
            SessionAnalysisFixtureEncoder.CanonicalizeJson(docC)
        );
    }
}
