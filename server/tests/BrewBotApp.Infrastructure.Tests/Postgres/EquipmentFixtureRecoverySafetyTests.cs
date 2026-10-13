using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentFixtureRecoverySafetyTests
{
    private const string generation = "3569b40545ab702eed6149f26a7fb217";
    private const string database = "bbget_3569b40545ab702eed6149f26a7fb217";
    private const string role = "bbgetr_3569b40545ab702eed6149f26a7fb217";
    private const string nonce = "0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string serverIdentity = "controlled-test-server";
    private const string marker = "BrewBotAppRead:v1:" + generation + ":" + nonce;

    [Fact]
    public void Login_restoration_accepts_fresh_connection_with_exact_owned_identity()
    {
        EquipmentFixtureUpdateGuard.ValidateLoginRestoration(Settings(), Baseline(), Ownership());
    }

    [Theory]
    [InlineData("database-name")]
    [InlineData("database-oid")]
    [InlineData("role-name")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("database-marker")]
    [InlineData("role-marker")]
    [InlineData("missing-database-marker")]
    [InlineData("missing-role-marker")]
    public void Login_restoration_rejects_unowned_fresh_connection(string mismatch)
    {
        var live = AlterOwnership(Ownership(), mismatch);

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateLoginRestoration(Settings(), Baseline(), live)
        );
    }

    [Fact]
    public void Login_restoration_rejects_missing_independent_settings_identity()
    {
        var settings = ReadTestDatabaseSettings.Create(
            $"Host=localhost;Database={database};Username={role};Password=synthetic",
            generation
        );

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateLoginRestoration(settings, Baseline(), Ownership())
        );
    }

    [Fact]
    public void Login_restoration_rejects_registry_identity_disagreeing_with_settings()
    {
        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                Settings(),
                Baseline() with
                {
                    ReaderRoleOid = 99999,
                },
                Ownership()
            )
        );
    }

    [Fact]
    public void Rollback_accepts_original_metadata_and_exact_thirteen_read_only_tables()
    {
        var baseline = Baseline();
        var snapshot = ReaderSnapshot();
        Assert.Equal(13, snapshot.TableRowCounts.Count);
        Assert.DoesNotContain("equipment", snapshot.SelectableTables);
        Assert.DoesNotContain("equipment_power", snapshot.SelectableTables);
        Assert.DoesNotContain("measurement_device", snapshot.SelectableTables);

        EquipmentFixtureUpdateGuard.ValidateRollbackState(
            Settings(),
            baseline,
            baseline,
            baseline,
            ReadDatabaseManifest.LoadPredecessor(),
            snapshot
        );
    }

    [Theory]
    [InlineData("inherit")]
    [InlineData("replication")]
    [InlineData("bypass-rls")]
    [InlineData("superuser")]
    [InlineData("create-role")]
    [InlineData("create-database")]
    [InlineData("nologin")]
    [InlineData("membership")]
    [InlineData("database-owner")]
    [InlineData("schema-create-or-owner")]
    [InlineData("table-column-mutation-or-owner")]
    [InlineData("sequence-usage-update-or-owner")]
    [InlineData("application-routine-execute")]
    [InlineData("no-connect")]
    [InlineData("no-schema-usage")]
    [InlineData("session-user")]
    [InlineData("current-user")]
    [InlineData("missing-select")]
    [InlineData("missing-table-count")]
    [InlineData("changed-table-count")]
    [InlineData("equipment-was-read")]
    public void Rollback_rejects_unsafe_or_incomplete_reader_state(string defect)
    {
        var snapshot = ReaderSnapshot();
        var counts = new Dictionary<string, long>(snapshot.TableRowCounts, StringComparer.Ordinal);
        var selectable = snapshot.SelectableTables.ToHashSet(StringComparer.Ordinal);
        var firstTable = counts.Keys.Order(StringComparer.Ordinal).First();
        snapshot = defect switch
        {
            "inherit" => snapshot with { CanInherit = true },
            "replication" => snapshot with { CanReplicate = true },
            "bypass-rls" => snapshot with { CanBypassRls = true },
            "superuser" => snapshot with { IsSuperuser = true },
            "create-role" => snapshot with { CanCreateRole = true },
            "create-database" => snapshot with { CanCreateDatabase = true },
            "nologin" => snapshot with { CanLogin = false },
            "membership" => snapshot with { HasMemberships = true },
            "database-owner" => snapshot with { OwnsDatabase = true },
            "schema-create-or-owner" => snapshot with { HasUnsafeSchemaPrivileges = true },
            "table-column-mutation-or-owner" => snapshot with { HasMutationPrivileges = true },
            "sequence-usage-update-or-owner" => snapshot with { HasSequencePrivileges = true },
            "application-routine-execute" => snapshot with { HasRoutinePrivileges = true },
            "no-connect" => snapshot with { CanConnect = false },
            "no-schema-usage" => snapshot with { CanUseBrewSchema = false },
            "session-user" => snapshot with { SessionUser = "another-user" },
            "current-user" => snapshot with { CurrentUser = "another-user" },
            "missing-select" => snapshot with { SelectableTables = selectable },
            "missing-table-count" or "changed-table-count" or "equipment-was-read" => snapshot with
            {
                TableRowCounts = counts,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        if (defect == "missing-select")
        {
            selectable.Remove(firstTable);
        }
        if (defect == "missing-table-count")
        {
            counts.Remove(firstTable);
        }
        if (defect == "changed-table-count")
        {
            counts[firstTable]++;
        }
        if (defect == "equipment-was-read")
        {
            counts.Add("equipment", 0);
        }

        Assert.Throws<InvalidOperationException>(() => ValidateRollback(snapshot));
    }

    [Theory]
    [InlineData("database-name")]
    [InlineData("database-oid")]
    [InlineData("role-name")]
    [InlineData("role-oid")]
    [InlineData("server")]
    [InlineData("database-marker")]
    [InlineData("role-marker")]
    public void Rollback_rejects_reader_identity_drift(string mismatch)
    {
        var snapshot = ReaderSnapshot();
        snapshot = snapshot with { Ownership = AlterOwnership(snapshot.Ownership, mismatch) };

        Assert.Throws<InvalidOperationException>(() => ValidateRollback(snapshot));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Rollback_rejects_successor_metadata_even_when_equipment_is_empty(
        bool stageNew,
        bool registryNew
    )
    {
        var baseline = Baseline();
        var successor = baseline with
        {
            FixtureSha256 = "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8",
        };

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRollbackState(
                Settings(),
                baseline,
                stageNew ? successor : baseline,
                registryNew ? successor : baseline,
                ReadDatabaseManifest.LoadPredecessor(),
                ReaderSnapshot()
            )
        );
    }

    [Fact]
    public void Rollback_rejects_jointly_changed_metadata_timestamps_against_saved_baseline()
    {
        var baseline = Baseline();
        var altered = baseline with { CreatedAtUtc = baseline.CreatedAtUtc.AddMinutes(1) };

        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateRollbackState(
                Settings(),
                baseline,
                altered,
                altered,
                ReadDatabaseManifest.LoadPredecessor(),
                ReaderSnapshot()
            )
        );
    }

    private static void ValidateRollback(EquipmentRollbackReaderSnapshot snapshot)
    {
        var baseline = Baseline();
        EquipmentFixtureUpdateGuard.ValidateRollbackState(
            Settings(),
            baseline,
            baseline,
            baseline,
            ReadDatabaseManifest.LoadPredecessor(),
            snapshot
        );
    }

    private static EquipmentFixtureOwnershipSnapshot AlterOwnership(
        EquipmentFixtureOwnershipSnapshot source,
        string mismatch
    ) =>
        mismatch switch
        {
            "database-name" => source with { DatabaseName = "another-database" },
            "database-oid" => source with { DatabaseOid = 99999 },
            "role-name" => source with { ReaderRoleName = "another-role" },
            "role-oid" => source with { ReaderRoleOid = 99999 },
            "server" => source with { ServerIdentity = "another-server" },
            "database-marker" => source with { DatabaseMarker = "foreign-marker" },
            "role-marker" => source with { ReaderRoleMarker = "foreign-marker" },
            "missing-database-marker" => source with { DatabaseMarker = null },
            "missing-role-marker" => source with { ReaderRoleMarker = null },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch)),
        };

    private static EquipmentFixtureOwnershipSnapshot Ownership() =>
        new(database, 11111, role, 22222, serverIdentity, marker, marker);

    private static ReadTestDatabaseSettings Settings() =>
        ReadTestDatabaseSettings.Create(
            $"Host=localhost;Database={database};Username={role};Password=synthetic",
            generation,
            11111,
            22222,
            serverIdentity,
            nonce
        );

    private static ReadDatabaseRegistryEntry Baseline() =>
        new(
            generation,
            database,
            11111,
            role,
            22222,
            serverIdentity,
            nonce,
            "Ready",
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            "96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9",
            new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero)
        );

    private static EquipmentRollbackReaderSnapshot ReaderSnapshot()
    {
        var counts = ReadDatabaseManifest
            .LoadPredecessor()
            .Tables.ToDictionary(t => t.TableName, t => t.RowCount, StringComparer.Ordinal);
        return new(
            Ownership(),
            role,
            role,
            false,
            false,
            false,
            false,
            false,
            false,
            true,
            false,
            false,
            false,
            false,
            false,
            false,
            true,
            true,
            counts,
            counts.Keys.ToHashSet(StringComparer.Ordinal)
        );
    }
}
