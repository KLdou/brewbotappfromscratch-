using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetGuardTests : IDisposable
{
    private const string serverA = "7400000000000000001";
    private const string serverB = "7400000000000000002";
    private const string oldGen = "11111111111111111111111111111111";
    private const string newGen = "22222222222222222222222222222222";
    private const string foreignGen = "33333333333333333333333333333333";
    private const string oldNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string newNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private readonly string tempRoot;

    public ActualResultGetGuardTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-guard-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(this.tempRoot);
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "");
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            try
            {
                Directory.Delete(this.tempRoot, true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    [Fact]
    public void Paths_are_distinct_and_match_contract_locations()
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);

        Assert.Equal(
            Path.GetFullPath(Path.Combine(this.tempRoot, ".env.get-tests.local")),
            paths.ActiveSettingsPathA
        );
        Assert.Equal(
            Path.GetFullPath(
                Path.Combine(
                    this.tempRoot,
                    ".artifacts",
                    "persistent-get-databases",
                    "actual-results-v1",
                    ".env.get-tests.local"
                )
            ),
            paths.TargetSettingsPathB
        );
        Assert.Equal(
            Path.GetFullPath(
                Path.Combine(
                    this.tempRoot,
                    ".artifacts",
                    "persistent-get-databases",
                    "pre-actual-results",
                    ".env.get-tests.local"
                )
            ),
            paths.BackupSettingsPathR
        );
        Assert.Equal(Path.GetFullPath(Path.Combine(this.tempRoot, ".env")), paths.AdminEnvFilePath);
        Assert.NotEqual(paths.ActiveSettingsPathA, paths.TargetSettingsPathB);
        Assert.NotEqual(paths.ActiveSettingsPathA, paths.BackupSettingsPathR);
        Assert.NotEqual(paths.TargetSettingsPathB, paths.BackupSettingsPathR);
    }

    [Fact]
    public void Path_collision_is_rejected()
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        var colliding = paths with { BackupSettingsPathR = paths.ActiveSettingsPathA };

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            colliding.ValidateAll(false, (_, _) => { })
        );

        Assert.Equal("PathCollision", ex.FailureKind);
    }

    [Fact]
    public void Admin_env_path_rejects_arbitrary_non_root_env_file()
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        var arbitrary = Path.Combine(this.tempRoot, ".artifacts", "other.env");
        Directory.CreateDirectory(Path.GetDirectoryName(arbitrary)!);
        File.WriteAllText(
            arbitrary,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=localhost;Username=u;Password=p\"\n"
        );

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            paths.ValidateAdminEnvPath(arbitrary, (_, _) => { })
        );

        Assert.Equal("InvalidAdminEnvPath", ex.FailureKind);
    }

    [Theory]
    [InlineData("BREWBOT_TEST_READ_CONNECTION", EnvironmentVariableTarget.Process, "Host=evil")]
    [InlineData("BREWBOT_TEST_READ_CONNECTION", EnvironmentVariableTarget.User, "Host=evil")]
    [InlineData("BREWBOT_TEST_READ_GENERATION", EnvironmentVariableTarget.Process, oldGen)]
    [InlineData("BREWBOT_TEST_READ_GENERATION", EnvironmentVariableTarget.User, oldGen)]
    [InlineData(
        "BREWBOT_TEST_READ_FIXTURE_PROFILE",
        EnvironmentVariableTarget.Process,
        "baseline-v1"
    )]
    [InlineData(
        "BREWBOT_TEST_READ_FIXTURE_PROFILE",
        EnvironmentVariableTarget.User,
        "actual-results-v1"
    )]
    [InlineData(
        "BREWBOT_TEST_READ_ENV_FILE",
        EnvironmentVariableTarget.Process,
        "D:\\other\\.env.get-tests.local"
    )]
    [InlineData(
        "BREWBOT_TEST_GET_ENV_FILE",
        EnvironmentVariableTarget.Process,
        "D:\\other\\.env.get-tests.local"
    )]
    [InlineData(
        "BREWBOT_TEST_GET_ENV_FILE",
        EnvironmentVariableTarget.User,
        "D:\\other\\.env.get-tests.local"
    )]
    public void Conflicting_process_or_user_environment_overrides_are_rejected(
        string variableName,
        EnvironmentVariableTarget target,
        string value
    )
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetGuard.ValidateNoConflictingEnvironmentOverrides(
                paths.ActiveSettingsPathA,
                (name, scope) =>
                    string.Equals(name, variableName, StringComparison.Ordinal) && scope == target
                        ? value
                        : null
            )
        );

        Assert.Equal("ConflictingEnvironmentOverride", ex.FailureKind);
        Assert.DoesNotContain(value, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Registry_lookup_uses_FindEntry_by_selected_generation_not_latest_ready()
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(paths.RegistryDirectory);
        var predecessorManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var targetManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();

        var olderSelected = new ReadDatabaseRegistryEntry(
            oldGen,
            $"bbget_{oldGen}",
            101,
            $"bbgetr_{oldGen}",
            201,
            serverA,
            oldNonce,
            "Ready",
            predecessorManifest.SchemaSha256,
            predecessorManifest.FixtureSha256,
            new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero)
        );
        var newerOther = new ReadDatabaseRegistryEntry(
            newGen,
            $"bbget_{newGen}",
            102,
            $"bbgetr_{newGen}",
            202,
            serverA,
            newNonce,
            "Ready",
            targetManifest.SchemaSha256,
            targetManifest.FixtureSha256,
            new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero)
        );
        ReadDatabaseRegistry.SaveEntry(paths.RegistryDirectory, olderSelected);
        ReadDatabaseRegistry.SaveEntry(paths.RegistryDirectory, newerOther);

        var settings = WriteAndLoadSettings(
            paths.ActiveSettingsPathA,
            oldGen,
            101,
            201,
            serverA,
            oldNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );

        var found = ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
            paths.RegistryDirectory,
            settings,
            predecessorManifest,
            "select-actual-results-get",
            "validate-a"
        );

        Assert.Equal(oldGen, found.Generation);
        Assert.NotEqual(
            ReadDatabaseRegistry.GetLatestReady(paths.RegistryDirectory)!.Generation,
            found.Generation
        );
    }

    [Theory]
    [InlineData("server")]
    [InlineData("dbOid")]
    [InlineData("roleOid")]
    [InlineData("nonce")]
    [InlineData("profile")]
    [InlineData("stage")]
    public void Registry_and_live_identity_reject_spoofing_variants(string tamper)
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(paths.RegistryDirectory);
        var manifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();

        var entry = new ReadDatabaseRegistryEntry(
            oldGen,
            $"bbget_{oldGen}",
            101,
            $"bbgetr_{oldGen}",
            201,
            tamper == "server" ? serverB : serverA,
            tamper == "nonce" ? newNonce : oldNonce,
            tamper == "stage" ? "AclConfigured" : "Ready",
            manifest.SchemaSha256,
            manifest.FixtureSha256,
            DateTimeOffset.UtcNow
        );
        ReadDatabaseRegistry.SaveEntry(paths.RegistryDirectory, entry);

        var settings = WriteAndLoadSettings(
            paths.ActiveSettingsPathA,
            oldGen,
            tamper == "dbOid" ? 999u : 101u,
            tamper == "roleOid" ? 888u : 201u,
            serverA,
            oldNonce,
            tamper == "profile"
                ? ActualResultGetSnapshot.TargetProfileId
                : ActualResultGetSnapshot.PredecessorProfileId
        );

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetGuard.RequireMatchingReadyRegistryEntry(
                paths.RegistryDirectory,
                settings,
                manifest,
                "prepare-actual-results-get",
                "validate-a"
            )
        );

        Assert.DoesNotContain(oldNonce, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(newNonce, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Distinct_generations_same_server_rejects_different_servers_or_shared_database_or_role()
    {
        var oldManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        var oldEntry = new ReadDatabaseRegistryEntry(
            oldGen,
            $"bbget_{oldGen}",
            101,
            $"bbgetr_{oldGen}",
            201,
            serverA,
            oldNonce,
            "Ready",
            oldManifest.SchemaSha256,
            oldManifest.FixtureSha256,
            DateTimeOffset.UtcNow.AddDays(-1)
        );
        var diffServer = new ReadDatabaseRegistryEntry(
            newGen,
            $"bbget_{newGen}",
            102,
            $"bbgetr_{newGen}",
            202,
            serverB,
            newNonce,
            "Ready",
            newManifest.SchemaSha256,
            newManifest.FixtureSha256,
            DateTimeOffset.UtcNow
        );
        var sameDbOid = diffServer with { ServerIdentity = serverA, DatabaseOid = 101 };

        Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                oldEntry,
                diffServer,
                "select-actual-results-get",
                "cross-check"
            )
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetGuard.ValidateDistinctGenerationsSameServer(
                oldEntry,
                sameDbOid,
                "select-actual-results-get",
                "cross-check"
            )
        );
    }

    [Fact]
    public void Snapshot_verifies_pinned_predecessor_and_target_manifests_with_exact_schemas_and_migrations()
    {
        var oldManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var newManifest = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();

        Assert.Equal(30, oldManifest.Tables.Count);
        Assert.Equal(ActualResultGetSnapshot.PredecessorSchemaSha256, oldManifest.SchemaSha256);
        Assert.Equal(ActualResultGetSnapshot.PredecessorFixtureSha256, oldManifest.FixtureSha256);
        Assert.Equal(["20261007192548_InitialFullSchema"], oldManifest.Migrations);

        Assert.Equal(33, newManifest.Tables.Count);
        Assert.Equal(ActualResultGetSnapshot.TargetSchemaSha256, newManifest.SchemaSha256);
        Assert.Equal(ActualResultGetSnapshot.TargetFixtureSha256, newManifest.FixtureSha256);
        Assert.Equal(
            ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
            newManifest.Migrations
        );
    }

    [Fact]
    public void Unfinished_registry_stage_fails_closed_without_deleting_foreign_ready_entries()
    {
        var paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(paths.RegistryDirectory);
        var oldManifest = ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest();
        var foreignReady = new ReadDatabaseRegistryEntry(
            foreignGen,
            $"bbget_{foreignGen}",
            105,
            $"bbgetr_{foreignGen}",
            205,
            serverA,
            oldNonce,
            "Ready",
            oldManifest.SchemaSha256,
            oldManifest.FixtureSha256,
            DateTimeOffset.UtcNow.AddDays(-2)
        );
        var unfinished = new ReadDatabaseRegistryEntry(
            newGen,
            $"bbget_{newGen}",
            0,
            $"bbgetr_{newGen}",
            206,
            serverA,
            newNonce,
            "RoleCommitted",
            ActualResultGetSnapshot.TargetSchemaSha256,
            ActualResultGetSnapshot.TargetFixtureSha256,
            DateTimeOffset.UtcNow
        );
        ReadDatabaseRegistry.SaveEntry(paths.RegistryDirectory, foreignReady);
        ReadDatabaseRegistry.SaveEntry(paths.RegistryDirectory, unfinished);

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetGuard.EnsureNoUnfinishedRegistryStages(
                paths.RegistryDirectory,
                "prepare-actual-results-get",
                "preflight-registry"
            )
        );

        Assert.Equal("UnfinishedRegistryStage", ex.FailureKind);
        var preserved = ReadDatabaseRegistry.FindEntry(paths.RegistryDirectory, foreignGen);
        Assert.NotNull(preserved);
        Assert.Equal("Ready", preserved!.Stage);
    }

    private static ReadTestDatabaseSettings WriteAndLoadSettings(
        string path,
        string generation,
        uint dbOid,
        uint roleOid,
        string serverIdentity,
        string nonce,
        string profileId
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var content =
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=bbget_{generation};Username=bbgetr_{generation};Password=synthetic_pass\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{dbOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{nonce}\"\n"
            + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n";
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return ActualResultGetGuard.LoadExplicitSettings(path, "test", "load");
    }
}
