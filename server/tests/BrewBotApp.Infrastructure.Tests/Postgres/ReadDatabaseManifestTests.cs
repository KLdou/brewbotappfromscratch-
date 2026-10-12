using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadDatabaseManifestTests
{
    private static readonly IReadOnlyList<string> sampleMigrations =
    [
        "20261007_Initial",
        "20261008_AddIndexes",
        "20261009_CanonicalIngredients",
    ];

    private static readonly IReadOnlyList<ReadTableManifest> sampleTables =
    [
        new("app_users", 2, "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2"),
        new(
            "canonical_ingredients",
            10,
            "11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff"
        ),
        new(
            "inventory_items",
            5,
            "ffeeddccbbaa00998877665544332211ffeeddccbbaa00998877665544332211"
        ),
    ];

    [Fact]
    public void Identical_manifests_match_without_drift()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        Assert.True(m1.Matches(m2, out var driftReason));
        Assert.Null(driftReason);
    }

    [Fact]
    public void Altered_schema_hash_detects_drift()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_2",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        Assert.False(m1.Matches(m2, out var driftReason));
        Assert.NotNull(driftReason);
        Assert.Contains("schema", driftReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Altered_migrations_detects_drift()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            ["20261007_Initial"],
            "fixture_hash_1",
            sampleTables
        );

        Assert.False(m1.Matches(m2, out var driftReason));
        Assert.NotNull(driftReason);
        Assert.Contains("migration", driftReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Altered_fixture_hash_detects_drift()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_altered",
            sampleTables
        );

        Assert.False(m1.Matches(m2, out var driftReason));
        Assert.NotNull(driftReason);
        Assert.Contains("fixture", driftReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Altered_table_count_or_hash_detects_drift()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            [
                new(
                    "app_users",
                    2,
                    "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2"
                ),
                new(
                    "canonical_ingredients",
                    11,
                    "11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff"
                ),
            ]
        );

        Assert.False(m1.Matches(m2, out var driftReason));
        Assert.NotNull(driftReason);
        Assert.Contains("table", driftReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deterministic_ordering_is_enforced()
    {
        var m1 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            ["20261009_CanonicalIngredients", "20261007_Initial", "20261008_AddIndexes"],
            "fixture_hash_1",
            [
                new("inventory_items", 5, "hash_c"),
                new("app_users", 2, "hash_a"),
                new("canonical_ingredients", 10, "hash_b"),
            ]
        );

        var m2 = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            ["20261007_Initial", "20261008_AddIndexes", "20261009_CanonicalIngredients"],
            "fixture_hash_1",
            [
                new("app_users", 2, "hash_a"),
                new("canonical_ingredients", 10, "hash_b"),
                new("inventory_items", 5, "hash_c"),
            ]
        );

        Assert.True(m1.Matches(m2, out var driftReason));
        Assert.Null(driftReason);
        Assert.Equal(m1.ToJson(), m2.ToJson());
    }

    [Fact]
    public void Json_roundtrip_preserves_equality()
    {
        var original = ReadDatabaseManifest.Create(
            1,
            "schema_hash_1",
            sampleMigrations,
            "fixture_hash_1",
            sampleTables
        );

        var json = original.ToJson();
        var deserialized = ReadDatabaseManifest.FromJson(json);

        Assert.True(original.Matches(deserialized, out var driftReason));
        Assert.Null(driftReason);
        Assert.Equal(original.ManifestVersion, deserialized.ManifestVersion);
        Assert.Equal(original.SchemaSha256, deserialized.SchemaSha256);
        Assert.Equal(original.FixtureSha256, deserialized.FixtureSha256);
        Assert.Equal(original.Migrations.Count, deserialized.Migrations.Count);
        Assert.Equal(original.Tables.Count, deserialized.Tables.Count);
    }

    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public ReadDatabaseManifestTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void ReadFixtureData_builds_expected_manifest()
    {
        var manifest = BrewBotApp.TestSupport.Fixtures.Reads.ReadFixtureData.BuildExpectedManifest(
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            ["20261007192548_InitialFullSchema"]
        );
        Assert.NotNull(manifest);
        Assert.Equal(10, manifest.Tables.Count);
        Assert.Equal(
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            manifest.SchemaSha256
        );
        Assert.Single(manifest.Migrations);
        Assert.Equal("20261007192548_InitialFullSchema", manifest.Migrations[0]);

        this.output.WriteLine(manifest.ToJson());
        var manifestPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "read-fixtures.manifest.json"
        );
        if (File.Exists(manifestPath))
        {
            var json = File.ReadAllText(manifestPath);
            var loaded = ReadDatabaseManifest.FromJson(json);
            Assert.True(manifest.Matches(loaded, out var driftReason), driftReason);
        }
    }

    [Fact]
    public void DeterministicRowEncoder_aliases_with_commas_and_lists_do_not_collide()
    {
        var rowA = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            "id1",
            new[] { "foo,bar" }
        );
        var rowB = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            "id1",
            new[] { "foo", "bar" }
        );
        var rowC = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            "id1",
            new[] { "foo\nbar" }
        );

        Assert.NotEqual(rowA, rowB);
        Assert.NotEqual(rowA, rowC);
        Assert.NotEqual(rowB, rowC);
    }

    [Fact]
    public void DeterministicRowEncoder_preserves_row_boundaries_with_newline_values()
    {
        var rowsA = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            new object?[] { "a\nb", "c" }
        );
        var rowsB = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            new object?[] { "a", "b\nc" }
        );

        Assert.NotEqual(rowsA, rowsB);
    }

    [Fact]
    public void DeterministicRowEncoder_null_and_empty_string_do_not_collide()
    {
        var rowNull = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            "id1",
            null
        );
        var rowEmpty = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            "id1",
            ""
        );

        Assert.NotEqual(rowNull, rowEmpty);
        Assert.Contains("-1:", rowNull);
        Assert.Contains("0:", rowEmpty);
    }

    [Fact]
    public void DeterministicRowEncoder_culture_invariance_for_decimals_and_dates()
    {
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(
                "fr-FR"
            );
            var fr = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
                123.456m,
                new DateOnly(2026, 10, 11)
            );

            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(
                "en-US"
            );
            var us = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
                123.456m,
                new DateOnly(2026, 10, 11)
            );

            Assert.Equal(us, fr);
            Assert.Contains("123.456", fr);
            Assert.DoesNotContain("123,456", fr);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void DeterministicRowEncoder_detects_omitted_field_differences()
    {
        var itemId = Guid.Parse("f1111111-1111-4111-8111-111111111111");
        var baseRow = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            itemId,
            "Original",
            100m,
            "g",
            14.5m, // AlphaAcid
            "DryBasis", // ExtractBasis
            "Sealed",
            new DateOnly(2026, 12, 31)
        );

        var changedAlpha = BrewBotApp.TestSupport.Fixtures.Reads.DeterministicRowEncoder.EncodeRow(
            itemId,
            "Original",
            100m,
            "g",
            15.0m, // Changed
            "DryBasis",
            "Sealed",
            new DateOnly(2026, 12, 31)
        );

        Assert.NotEqual(baseRow, changedAlpha);
    }

    [Fact]
    public void Source_manifest_changes_are_rejected()
    {
        var current = BrewBotApp.TestSupport.Fixtures.Reads.ReadFixtureData.BuildExpectedManifest(
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            ["20261007192548_InitialFullSchema"]
        );

        Assert.False(
            current.Matches(
                current with
                {
                    MigrationSourceSha256 = new string('0', 64),
                },
                out var migrationReason
            )
        );
        Assert.Contains("migration source", migrationReason, StringComparison.OrdinalIgnoreCase);
        Assert.False(
            current.Matches(
                current with
                {
                    FixtureSourceSha256 = new string('0', 64),
                },
                out var fixtureReason
            )
        );
        Assert.Contains("fixture source", fixtureReason, StringComparison.OrdinalIgnoreCase);
    }
}
