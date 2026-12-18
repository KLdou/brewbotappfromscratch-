using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureMismatchTests
{
    private const string invId = ReadFixtureProfiles.InventoryHistoryId;
    private const string actId = ReadFixtureProfiles.ActualResultsId;

    private static readonly ReadDatabaseManifest invManifest = ReadDatabaseManifest.Create(
        1,
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
        ["20261007192548_InitialFullSchema"],
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df",
        [new("app_user", 2, new string('1', 64)), new("recipe", 9, new string('2', 64))]
    );

    private static readonly ReadDatabaseManifest actManifest = ReadDatabaseManifest.Create(
        1,
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8",
        ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
        new string('a', 64),
        [
            new("app_user", 3, new string('3', 64)),
            new("brew_calculation", 7, new string('4', 64)),
            new("calculation_measurement_input", 7, new string('5', 64)),
            new("calculation_usage_input", 1, new string('6', 64)),
            new("recipe", 10, new string('7', 64)),
        ]
    );

    [Fact]
    public void Accepts_exact_structural_schema_hash_mismatch_for_both_directions()
    {
        var onA = new InvalidOperationException(
            $"Structural schema hash mismatch: expected '{actManifest.SchemaSha256}', live '{invManifest.SchemaSha256}'."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                onA
            )
        );

        var onB = new InvalidOperationException(
            $"Structural schema hash mismatch: expected '{invManifest.SchemaSha256}', live '{actManifest.SchemaSha256}'."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                actId,
                invId,
                actManifest,
                invManifest,
                onB
            )
        );
    }

    [Theory]
    [InlineData("brew_calculation")]
    [InlineData("calculation_measurement_input")]
    [InlineData("calculation_usage_input")]
    public void Accepts_select_refusal_without_dml_on_difference_table_when_actual_results_checked_against_a(
        string diffTable
    )
    {
        var error = new InvalidOperationException(
            $"Reader role has invalid privileges on table '{diffTable}' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False)."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                error
            )
        );
    }

    [Fact]
    public void Accepts_proven_pair_migration_table_or_fixture_drift()
    {
        var migrationDrift = new InvalidOperationException(
            "Persistent read database drift detected: Migrations count mismatch: expected 2, actual 1."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                migrationDrift
            )
        );

        var rowCountDrift = new InvalidOperationException(
            "Persistent read database drift detected: Table 'app_user' row count mismatch: expected 3, actual 2."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                rowCountDrift
            )
        );

        var fixtureShaDrift = new InvalidOperationException(
            $"Persistent read database drift detected: Fixture SHA256 mismatch: expected '{actManifest.FixtureSha256}', actual '{invManifest.FixtureSha256}'."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                fixtureShaDrift
            )
        );
    }

    [Theory]
    [InlineData("Some generic privileges error")]
    [InlineData("Some generic drift detected")]
    [InlineData(
        "Reader role has invalid database/schema privileges (Connect=True, DbCreate=True, Temp=False, SchemaUsage=True, SchemaCreate=False, PublicCreate=False)."
    )]
    [InlineData(
        "Reader role has mutation privileges or ownership on relation 'brew.brew_calculation'."
    )]
    [InlineData(
        "Reader role has invalid privileges on table 'brew_calculation' (SELECT=False, INSERT=True, UPDATE=False, DELETE=False, TRUNCATE=False)."
    )]
    [InlineData(
        "Reader role has invalid privileges on table 'brew_calculation' (SELECT=True, INSERT=False, UPDATE=True, DELETE=False, TRUNCATE=False)."
    )]
    [InlineData(
        "Reader role has invalid privileges on table 'app_user' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False)."
    )]
    [InlineData(
        "Structural schema hash mismatch: expected 'ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff', live '599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b'."
    )]
    [InlineData(
        "Structural schema hash mismatch: expected '599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b', live '3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8'."
    )]
    [InlineData(
        "Persistent read database drift detected: Table 'unknown_table' row count mismatch: expected 3, actual 2."
    )]
    public void Rejects_generic_text_whole_db_or_dml_privileges_shared_table_and_foreign_or_swapped_sha(
        string message
    )
    {
        var error = new InvalidOperationException(message);
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                error
            )
        );
    }

    [Fact]
    public void Rejects_arbitrary_exception_types_subclasses_unrelated_pairs_and_nulls()
    {
        var validMessage =
            $"Structural schema hash mismatch: expected '{actManifest.SchemaSha256}', live '{invManifest.SchemaSha256}'.";

        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                new Exception(validMessage)
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                new CustomInvalidOperationException(validMessage)
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                actId,
                invManifest,
                actManifest,
                null
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                ReadFixtureProfiles.BaselineId,
                ReadFixtureProfiles.BrewPlanId,
                invManifest,
                actManifest,
                new InvalidOperationException(validMessage)
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedPairRefusal(
                invId,
                invId,
                invManifest,
                invManifest,
                new InvalidOperationException(validMessage)
            )
        );
    }

    [Theory]
    [InlineData(ReadFixtureProfiles.BaselineId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.BrewPlanId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.BrewPlanResourcesId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.BrewSessionDetailId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.BrewMeasurementId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.InventoryHistoryId, ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.ActualResultsId, ReadFixtureProfiles.InventoryHistoryId)]
    public void ResolveUnselectedProfile_maps_all_seven_supported_profiles_deterministically(
        string activeProfileId,
        string expectedCandidateProfileId
    )
    {
        Assert.Equal(
            expectedCandidateProfileId,
            ActualResultFixtureMismatch.ResolveUnselectedProfile(activeProfileId)
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("unknown-profile-v1")]
    [InlineData("BASELINE-V1")]
    [InlineData("Brew-Plan-V1")]
    [InlineData("INVENTORY-HISTORY-V1")]
    [InlineData("ACTUAL-RESULTS-V1")]
    [InlineData(" baseline-v1")]
    [InlineData("actual-results-v1 ")]
    public void ResolveUnselectedProfile_rejects_unknown_or_noncanonical_profile_ids(
        string invalidProfileId
    )
    {
        Assert.Throws<InvalidOperationException>(() =>
            ActualResultFixtureMismatch.ResolveUnselectedProfile(invalidProfileId)
        );
    }

    [Theory]
    [InlineData(ReadFixtureProfiles.BaselineId)]
    [InlineData(ReadFixtureProfiles.BrewPlanId)]
    [InlineData(ReadFixtureProfiles.BrewPlanResourcesId)]
    [InlineData(ReadFixtureProfiles.BrewSessionDetailId)]
    [InlineData(ReadFixtureProfiles.BrewMeasurementId)]
    public void IsExpectedRefusal_accepts_exact_schema_mismatch_and_difference_table_select_refusal_for_legacy_profiles(
        string legacyProfileId
    )
    {
        var legacyManifest = ReadFixtureProfiles.Resolve(legacyProfileId).LoadExpectedManifest();
        var actualManifest = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.ActualResultsId)
            .LoadExpectedManifest();

        var schemaMismatch = new InvalidOperationException(
            $"Structural schema hash mismatch: expected '{actualManifest.SchemaSha256}', live '{legacyManifest.SchemaSha256}'."
        );
        Assert.True(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                legacyProfileId,
                actId,
                legacyManifest,
                actualManifest,
                schemaMismatch
            )
        );

        foreach (
            var diffTable in new[]
            {
                "brew_calculation",
                "calculation_measurement_input",
                "calculation_usage_input",
            }
        )
        {
            var selectRefusal = new InvalidOperationException(
                $"Reader role has invalid privileges on table '{diffTable}' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False)."
            );
            Assert.True(
                ActualResultFixtureMismatch.IsExpectedRefusal(
                    legacyProfileId,
                    actId,
                    legacyManifest,
                    actualManifest,
                    selectRefusal
                )
            );
        }
    }

    [Theory]
    [InlineData(ReadFixtureProfiles.BaselineId)]
    [InlineData(ReadFixtureProfiles.BrewPlanId)]
    [InlineData(ReadFixtureProfiles.BrewPlanResourcesId)]
    [InlineData(ReadFixtureProfiles.BrewSessionDetailId)]
    [InlineData(ReadFixtureProfiles.BrewMeasurementId)]
    public void IsExpectedRefusal_rejects_swapped_direction_case_drift_dml_shared_table_and_foreign_sha_for_legacy_profiles(
        string legacyProfileId
    )
    {
        var legacyManifest = ReadFixtureProfiles.Resolve(legacyProfileId).LoadExpectedManifest();
        var actualManifest = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.ActualResultsId)
            .LoadExpectedManifest();

        var validSchemaMismatch = new InvalidOperationException(
            $"Structural schema hash mismatch: expected '{actualManifest.SchemaSha256}', live '{legacyManifest.SchemaSha256}'."
        );

        // Swapped direction (actual-results-v1 active, legacy candidate) is forbidden
        var swappedSchemaMismatch = new InvalidOperationException(
            $"Structural schema hash mismatch: expected '{legacyManifest.SchemaSha256}', live '{actualManifest.SchemaSha256}'."
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                actId,
                legacyProfileId,
                actualManifest,
                legacyManifest,
                swappedSchemaMismatch
            )
        );

        // Noncanonical case
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                legacyProfileId.ToUpperInvariant(),
                actId,
                legacyManifest,
                actualManifest,
                validSchemaMismatch
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                legacyProfileId,
                actId.ToUpperInvariant(),
                legacyManifest,
                actualManifest,
                validSchemaMismatch
            )
        );

        // Unknown profile
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                "unknown-v1",
                actId,
                legacyManifest,
                actualManifest,
                validSchemaMismatch
            )
        );

        // Swapped or foreign SHA
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                legacyProfileId,
                actId,
                legacyManifest,
                actualManifest,
                swappedSchemaMismatch
            )
        );
        Assert.False(
            ActualResultFixtureMismatch.IsExpectedRefusal(
                legacyProfileId,
                actId,
                legacyManifest,
                actualManifest,
                new InvalidOperationException(
                    $"Structural schema hash mismatch: expected '{new string('f', 64)}', live '{legacyManifest.SchemaSha256}'."
                )
            )
        );

        // Generic error, DML privileges, shared table, or drift on legacy profile
        foreach (
            var badMessage in new[]
            {
                "Some generic privileges error",
                "Some generic drift detected",
                "Reader role has invalid privileges on table 'brew_calculation' (SELECT=False, INSERT=True, UPDATE=False, DELETE=False, TRUNCATE=False).",
                "Reader role has invalid privileges on table 'app_user' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False).",
                "Persistent read database drift detected: Migrations count mismatch: expected 2, actual 1.",
                $"Persistent read database drift detected: Fixture SHA256 mismatch: expected '{actualManifest.FixtureSha256}', actual '{legacyManifest.FixtureSha256}'.",
            }
        )
        {
            Assert.False(
                ActualResultFixtureMismatch.IsExpectedRefusal(
                    legacyProfileId,
                    actId,
                    legacyManifest,
                    actualManifest,
                    new InvalidOperationException(badMessage)
                )
            );
        }
    }

    private sealed class CustomInvalidOperationException(string message)
        : InvalidOperationException(message);
}
