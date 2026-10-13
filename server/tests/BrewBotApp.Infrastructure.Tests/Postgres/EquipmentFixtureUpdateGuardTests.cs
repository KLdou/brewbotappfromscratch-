using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureUpdateGuardTests
{
    private static ReadDatabaseRegistryEntry CreateValidEntry(
        string stage = "Ready",
        string generation = EquipmentFixtureUpdateGuard.AuthorizedGeneration,
        string databaseName = EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
        string readerRoleName = EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
        uint databaseOid = 12345,
        uint readerRoleOid = 54321,
        string serverIdentity = "server-identity-1",
        string nonce = "0123456789abcdef0123456789abcdef0123456789abcdef",
        string schemaSha256 = EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
        string fixtureSha256 = EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
        DateTimeOffset? createdAtUtc = null
    ) =>
        new(
            generation,
            databaseName,
            databaseOid,
            readerRoleName,
            readerRoleOid,
            serverIdentity,
            nonce,
            stage,
            schemaSha256,
            fixtureSha256,
            createdAtUtc ?? DateTimeOffset.UtcNow
        );

    private static ReadTestDatabaseSettings CreateValidSettings(
        uint databaseOid = 12345,
        uint readerRoleOid = 54321,
        string serverIdentity = "server-identity-1",
        string nonce = "0123456789abcdef0123456789abcdef0123456789abcdef"
    ) =>
        ReadTestDatabaseSettings.Create(
            $"Host=localhost;Database={EquipmentFixtureUpdateGuard.AuthorizedDatabaseName};Username={EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName};Password=test",
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            databaseOid,
            readerRoleOid,
            serverIdentity,
            nonce
        );

    private static List<ReadTableManifest> CreateOriginalThirteenTables() =>
        [
            new("app_user", 2, "15e489a271b82ad4c35daaa6fe4cc1c9d32e5e8c72d7da4dbb3cb5b2ba6d8f90"),
            new(
                "beer_style",
                2,
                "eac2ab160f3a2b2fa0b7b6f788717bfab236ac6a66cf9847256b961709ceb342"
            ),
            new("brew_plan", 2, "e76f3724b6cd11a56844266ceddfaebbd6178b96ea2f50cb6e1e206fa517b187"),
            new(
                "brew_plan_ingredient",
                6,
                "49fa345de4c59ceb5ad942f79142a8b60038926d2ba130d299f8d0c26b80739a"
            ),
            new(
                "brew_plan_revision",
                2,
                "fd50e262362d118b6287ee1c071aa4cbcee5aa66fbfb2b93098f9a5e0b465680"
            ),
            new(
                "canonical_ingredient",
                369,
                "16ef86ea42ac48c5258e75254c96254206581016426e61439ec456ba21a311e7"
            ),
            new(
                "domain_operation",
                2,
                "deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11"
            ),
            new(
                "inventory_item",
                10,
                "324e0226400943e775c584e3dcbc5db6177ca683853e4afd5d67d353d0742cb4"
            ),
            new(
                "inventory_reservation",
                6,
                "b23442d132a8efe7fceb59a50e6bc9f87fc71e045c79b30bf8f9455c204e6d46"
            ),
            new("recipe", 9, "f2e25c888613abe2f3504cc1e774b15aa866d21377074758821182667dcebd62"),
            new(
                "recipe_ingredient",
                7,
                "6d7c372cd811818ca664974fe8df99d9efc121bfab9dcd43875a8a5f6a878145"
            ),
            new(
                "recipe_step",
                6,
                "4dce554c458068c60f7def4cac001ec5441b0816aafb97cbc377969b65289028"
            ),
            new(
                "recipe_version",
                11,
                "a9e04e024913b2585c7d80b521a84229fc55a55fa16de7b0326f4dd0228aef47"
            ),
        ];

    private static List<ReadTableManifest> CreateAllSixteenTables() =>
        [
            .. CreateOriginalThirteenTables(),
            new(
                "equipment",
                12,
                "8b1839e13057a312742c8e6621b4dccc11401d8b130d9d32dd727a4820b40c08"
            ),
            new(
                "equipment_power",
                6,
                "7ec57d4e87a15472bc633f733e0db349a30194eda3cb3e0a2de10afe92522223"
            ),
            new(
                "measurement_device",
                3,
                "a78f753a625d279b0b019fb695a77255c8b2afe791dd4292e80d16c1b3a6a71c"
            ),
        ];

    [Fact]
    public void ValidateTargetIdentity_accepts_authorized_target()
    {
        EquipmentFixtureUpdateGuard.ValidateTargetIdentity(
            EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName
        );
    }

    [Theory]
    [InlineData(
        "bbget_other",
        EquipmentFixtureUpdateGuard.AuthorizedGeneration,
        EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName
    )]
    [InlineData(
        EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
        "other_generation",
        EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName
    )]
    [InlineData(
        EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
        EquipmentFixtureUpdateGuard.AuthorizedGeneration,
        "bbgetr_other"
    )]
    public void ValidateTargetIdentity_rejects_unauthorized_target(
        string database,
        string generation,
        string readerRole
    )
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateTargetIdentity(database, generation, readerRole)
        );
        Assert.Contains("target", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateOwnershipMarkers_accepts_valid_matching_markers()
    {
        var gen = EquipmentFixtureUpdateGuard.AuthorizedGeneration;
        var nonce = "0123456789abcdef0123456789abcdef0123456789abcdef";
        var marker = $"BrewBotAppRead:v1:{gen}:{nonce}";

        EquipmentFixtureUpdateGuard.ValidateOwnershipMarkers(marker, marker, gen, nonce);
    }

    [Theory]
    [InlineData("wrong_db_marker", "BrewBotAppRead:v1:gen:nonce")]
    [InlineData("BrewBotAppRead:v1:gen:nonce", "wrong_role_marker")]
    [InlineData(null, "BrewBotAppRead:v1:gen:nonce")]
    [InlineData("BrewBotAppRead:v1:gen:nonce", null)]
    public void ValidateOwnershipMarkers_rejects_mismatched_or_null_markers(
        string? dbMarker,
        string? roleMarker
    )
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateOwnershipMarkers(
                dbMarker,
                roleMarker,
                "gen",
                "nonce"
            )
        );
        Assert.Contains("ownership marker", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateSettingsAndRegistry_accepts_matching_ready_entry()
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry();

        EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
            settings,
            entry,
            12345,
            54321,
            "server-identity-1",
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256
        );
    }

    [Fact]
    public void ValidateSettingsAndRegistry_rejects_null_settings()
    {
        var entry = CreateValidEntry();
        Assert.Throws<ArgumentNullException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                null!,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
    }

    [Fact]
    public void ValidateSettingsAndRegistry_rejects_missing_settings_fields()
    {
        var invalidSettings = ReadTestDatabaseSettings.Create(
            $"Host=localhost;Database={EquipmentFixtureUpdateGuard.AuthorizedDatabaseName};Username={EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName};Password=test",
            EquipmentFixtureUpdateGuard.AuthorizedGeneration
        // OIDs, serverIdentity, and nonce are omitted/null
        );
        var entry = CreateValidEntry();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                invalidSettings,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("must provide", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateSettingsAndRegistry_rejects_null_entry()
    {
        var settings = CreateValidSettings();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                settings,
                null,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("registry entry", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateSettingsAndRegistry_rejects_non_ready_stage()
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry(stage: "Migrated");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                settings,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("stage", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(99999, 54321, "server-identity-1", EquipmentFixtureUpdateGuard.PinnedSchemaSha256)]
    [InlineData(12345, 99999, "server-identity-1", EquipmentFixtureUpdateGuard.PinnedSchemaSha256)]
    [InlineData(12345, 54321, "wrong-server", EquipmentFixtureUpdateGuard.PinnedSchemaSha256)]
    [InlineData(
        12345,
        54321,
        "server-identity-1",
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
    )]
    public void ValidateSettingsAndRegistry_rejects_mismatched_server_or_catalog(
        uint dbOid,
        uint roleOid,
        string serverId,
        string schemaSha
    )
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry();

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                settings,
                entry,
                dbOid,
                roleOid,
                serverId,
                schemaSha
            )
        );
    }

    [Fact]
    public void ValidateSettingsAndRegistry_rejects_mismatched_nonce()
    {
        var settings = CreateValidSettings(
            nonce: "wrong-nonce-value-wrong-nonce-value-wrong-nonce-"
        );
        var entry = CreateValidEntry();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
                settings,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("nonce", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateEvidenceDirectory_accepts_valid_subfolder()
    {
        var repoRoot = "D:\\Projects\\brewbotappfromscratch";
        var validEvidenceDir = Path.Combine(
            repoRoot,
            ".artifacts",
            "equipment-fixtures-01",
            Guid.NewGuid().ToString("N")
        );

        EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(validEvidenceDir, repoRoot);
    }

    [Theory]
    [InlineData("D:\\Projects\\brewbotappfromscratch")]
    [InlineData("D:\\Projects\\brewbotappfromscratch\\.artifacts")]
    [InlineData("D:\\Projects\\brewbotappfromscratch\\.artifacts\\equipment-fixtures-01")]
    [InlineData("D:\\Projects\\brewbotappfromscratch\\.artifacts\\equipment-fixtures-01\\baseline")]
    [InlineData("D:\\Projects\\brewbotappfromscratch\\.artifacts\\other-folder\\run1")]
    [InlineData("C:\\Temp\\evidence")]
    public void ValidateEvidenceDirectory_rejects_outside_or_shared_path(string dir)
    {
        var repoRoot = "D:\\Projects\\brewbotappfromscratch";
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(dir, repoRoot)
        );
        Assert.Contains("evidence", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_accepts_valid_thirteen_table_baseline()
    {
        var prevManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            CreateOriginalThirteenTables()
        );

        var newExpectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        EquipmentFixtureUpdateGuard.ValidatePreviousManifest(prevManifest, newExpectedManifest);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_non_thirteen_tables()
    {
        var shortTables = CreateOriginalThirteenTables().Take(12).ToList();
        var prevManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            shortTables
        );

        var newExpectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(prevManifest, newExpectedManifest)
        );
        Assert.Contains("exactly 13 tables", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_unauthorized_baseline_hash()
    {
        var prevManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            "0000000000000000000000000000000000000000000000000000000000000000",
            CreateOriginalThirteenTables()
        );

        var newExpectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(prevManifest, newExpectedManifest)
        );
        Assert.Contains(
            "does not match authorized baseline",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void ValidatePreviousManifest_rejects_altered_original_table_hash()
    {
        var alteredTables = CreateOriginalThirteenTables();
        alteredTables[0] = alteredTables[0] with { ContentSha256 = "altered_hash" };

        var prevManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            alteredTables
        );

        var newExpectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidatePreviousManifest(prevManifest, newExpectedManifest)
        );
        Assert.Contains("content hash mismatch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateTableDataState_accepts_empty_tables_for_initial_mutation()
    {
        var expectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        var liveTables = CreateOriginalThirteenTables()
            .ToDictionary(t => t.TableName, t => t, StringComparer.Ordinal);
        liveTables["equipment"] = new("equipment", 0, "emptyhash1");
        liveTables["equipment_power"] = new("equipment_power", 0, "emptyhash2");
        liveTables["measurement_device"] = new("measurement_device", 0, "emptyhash3");

        var state = EquipmentFixtureUpdateGuard.ValidateTableDataState(
            liveTables,
            expectedManifest
        );
        Assert.Equal(EquipmentDataState.InitialEmpty, state);
    }

    [Fact]
    public void ValidateTableDataState_accepts_populated_tables_for_idempotent_retry()
    {
        var sixteen = CreateAllSixteenTables();
        var expectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            sixteen
        );

        var liveTables = sixteen.ToDictionary(t => t.TableName, StringComparer.Ordinal);

        var state = EquipmentFixtureUpdateGuard.ValidateTableDataState(
            liveTables,
            expectedManifest
        );
        Assert.Equal(EquipmentDataState.AlreadyPopulated, state);
    }

    [Fact]
    public void ValidateTableDataState_rejects_partial_or_mismatched_equipment_data()
    {
        var expectedManifest = ReadDatabaseManifest.Create(
            1,
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256,
            ["20261007192548_InitialFullSchema"],
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            CreateAllSixteenTables()
        );

        // Equipment has 5 rows (neither 0 nor 12)
        var liveTables = CreateOriginalThirteenTables()
            .ToDictionary(t => t.TableName, t => t, StringComparer.Ordinal);
        liveTables["equipment"] = new("equipment", 5, "partialhash");
        liveTables["equipment_power"] = new("equipment_power", 0, "emptyhash2");
        liveTables["measurement_device"] = new("measurement_device", 0, "emptyhash3");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateTableDataState(liveTables, expectedManifest)
        );
        Assert.Contains("equipment", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateMetadataTransition_returns_entry_with_new_fixture_sha()
    {
        var entry = CreateValidEntry();
        var updated = EquipmentFixtureUpdateGuard.ValidateMetadataTransition(
            entry,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256
        );

        Assert.Equal(EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256, updated.FixtureSha256);
        Assert.Equal(entry.Generation, updated.Generation);
        Assert.Equal(entry.DatabaseName, updated.DatabaseName);
        Assert.Equal(entry.DatabaseOid, updated.DatabaseOid);
        Assert.Equal(entry.ReaderRoleName, updated.ReaderRoleName);
        Assert.Equal(entry.ReaderRoleOid, updated.ReaderRoleOid);
        Assert.Equal(entry.ServerIdentity, updated.ServerIdentity);
        Assert.Equal(entry.OwnershipNonce, updated.OwnershipNonce);
        Assert.Equal(entry.Stage, updated.Stage);
        Assert.Equal(entry.SchemaSha256, updated.SchemaSha256);
    }

    [Fact]
    public void ValidateMetadataTransition_accepts_idempotent_already_updated_entry()
    {
        var entry = CreateValidEntry(
            fixtureSha256: EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256
        );
        var updated = EquipmentFixtureUpdateGuard.ValidateMetadataTransition(
            entry,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256
        );

        Assert.Equal(EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256, updated.FixtureSha256);
    }

    [Fact]
    public void ValidateMetadataTransition_rejects_non_ready_entry()
    {
        var entry = CreateValidEntry(stage: "Failed");
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateMetadataTransition(
                entry,
                EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256
            )
        );
        Assert.Contains("stage", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateMetadataTransition_rejects_unauthorized_target_hash()
    {
        var entry = CreateValidEntry();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateMetadataTransition(
                entry,
                "unauthorized_target_hash"
            )
        );
        Assert.Contains(
            "does not match authorized",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void ValidateRecoveryRecord_accepts_valid_matching_record()
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            Generation: EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            DatabaseName: EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            DatabaseOid: 12345,
            ReaderRoleName: EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            ReaderRoleOid: 54321,
            ServerIdentity: "server-identity-1",
            OwnershipNonce: "0123456789abcdef0123456789abcdef0123456789abcdef",
            PreviousFixtureSha256: EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            NewFixtureSha256: EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: true,
            Stage: "MarkerCreated",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
            record,
            settings,
            entry,
            12345,
            54321,
            "server-identity-1",
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256
        );
    }

    [Fact]
    public void ValidateRecoveryRecord_rejects_false_original_reader_can_login()
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            Generation: EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            DatabaseName: EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            DatabaseOid: 12345,
            ReaderRoleName: EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            ReaderRoleOid: 54321,
            ServerIdentity: "server-identity-1",
            OwnershipNonce: "0123456789abcdef0123456789abcdef0123456789abcdef",
            PreviousFixtureSha256: EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            NewFixtureSha256: EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: false,
            Stage: "MarkerCreated",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
                record,
                settings,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("OriginalReaderCanLogin", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateRecoveryRecord_rejects_mismatched_oid_or_identity()
    {
        var settings = CreateValidSettings();
        var entry = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            Generation: EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            DatabaseName: EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            DatabaseOid: 99999, // Mismatched DB OID
            ReaderRoleName: EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            ReaderRoleOid: 54321,
            ServerIdentity: "server-identity-1",
            OwnershipNonce: "0123456789abcdef0123456789abcdef0123456789abcdef",
            PreviousFixtureSha256: EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            NewFixtureSha256: EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: true,
            Stage: "MarkerCreated",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
                record,
                settings,
                entry,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("OID mismatch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateStopCondition_passes_when_stop_file_absent()
    {
        var repoRoot = FindRepositoryRoot();
        var scratchParent = Path.Combine(repoRoot, ".artifacts", "scratch");
        Directory.CreateDirectory(scratchParent);

        var tempDir = Path.Combine(scratchParent, "stop_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            EquipmentFixtureUpdateGuard.ValidateStopCondition(tempDir);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ValidateStopCondition_throws_when_stop_file_present()
    {
        var repoRoot = FindRepositoryRoot();
        var scratchParent = Path.Combine(repoRoot, ".artifacts", "scratch");
        Directory.CreateDirectory(scratchParent);

        var tempDir = Path.Combine(scratchParent, "stop_test_" + Guid.NewGuid().ToString("N"));
        var exchangeDir = Path.Combine(tempDir, ".agent-exchange");
        Directory.CreateDirectory(exchangeDir);
        var stopFile = Path.Combine(exchangeDir, "STOP");
        File.WriteAllText(stopFile, "stop now");
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                EquipmentFixtureUpdateGuard.ValidateStopCondition(tempDir)
            );
            Assert.Contains("STOP file detected", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ValidateRecoveryRecord_accepts_valid_record_and_live_fields()
    {
        var settings = CreateValidSettings();
        var candidate = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            12345,
            EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            54321,
            "server-identity-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: true,
            Stage: "BeforeLoginGate",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
            record,
            settings,
            candidate,
            12345,
            54321,
            "server-identity-1",
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256
        );
    }

    [Fact]
    public void ValidateRecoveryRecord_rejects_original_login_false()
    {
        var settings = CreateValidSettings();
        var candidate = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            12345,
            EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            54321,
            "server-identity-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: false,
            Stage: "BeforeLoginGate",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
                record,
                settings,
                candidate,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("OriginalReaderCanLogin", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateRecoveryRecord_rejects_unallowable_stage()
    {
        var settings = CreateValidSettings();
        var candidate = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            12345,
            EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            54321,
            "server-identity-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: true,
            Stage: "UnknownStage",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
                record,
                settings,
                candidate,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("allowable recovery phase", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateRecoveryRecord_rejects_live_oid_mismatch()
    {
        var settings = CreateValidSettings();
        var candidate = CreateValidEntry();
        var record = new EquipmentFixtureRecoveryRecord(
            EquipmentFixtureUpdateGuard.AuthorizedGeneration,
            EquipmentFixtureUpdateGuard.AuthorizedDatabaseName,
            12345,
            EquipmentFixtureUpdateGuard.AuthorizedReaderRoleName,
            54321,
            "server-identity-1",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            OriginalReaderCanLogin: true,
            Stage: "BeforeLoginGate",
            CreatedAtUtc: DateTimeOffset.UtcNow
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
                record,
                settings,
                candidate,
                99999, // Mismatched live database OID!
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("database OID mismatch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateRecoveryCandidateEntries_accepts_valid_candidates()
    {
        var settings = CreateValidSettings();
        var createdAt = DateTimeOffset.UtcNow;
        var stageEntry = CreateValidEntry(createdAtUtc: createdAt);
        var regEntry = CreateValidEntry(createdAtUtc: createdAt);

        EquipmentFixtureUpdateGuard.ValidateRecoveryCandidateEntries(
            stageEntry,
            regEntry,
            settings,
            12345,
            54321,
            "server-identity-1",
            EquipmentFixtureUpdateGuard.PinnedSchemaSha256
        );
    }

    [Fact]
    public void ValidateRecoveryCandidateEntries_rejects_illegal_stage_old_reg_new()
    {
        var settings = CreateValidSettings();
        var createdAt = DateTimeOffset.UtcNow;
        var stageEntry = CreateValidEntry(
            fixtureSha256: EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256,
            createdAtUtc: createdAt
        );
        var regEntry = CreateValidEntry(
            fixtureSha256: EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
            createdAtUtc: createdAt
        );

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryCandidateEntries(
                stageEntry,
                regEntry,
                settings,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("Illegal recovery state", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateRecoveryCandidateEntries_rejects_mismatched_timestamps()
    {
        var settings = CreateValidSettings();
        var stageEntry = CreateValidEntry(createdAtUtc: DateTimeOffset.UtcNow);
        var regEntry = CreateValidEntry(createdAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRecoveryCandidateEntries(
                stageEntry,
                regEntry,
                settings,
                12345,
                54321,
                "server-identity-1",
                EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            )
        );
        Assert.Contains("Created at UTC mismatch", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Could not locate repository root for tests.");
    }
}
