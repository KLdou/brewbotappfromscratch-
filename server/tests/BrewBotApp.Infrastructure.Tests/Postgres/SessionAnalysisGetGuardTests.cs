using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetGuardTests : IDisposable
{
    private readonly string tempRoot;
    private readonly SessionAnalysisGetPaths paths;

    public SessionAnalysisGetGuardTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "bb-sa-guard-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "<Solution />");
        this.paths = SessionAnalysisGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);
        File.WriteAllText(
            this.paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=u;Password=p\"\n",
            new UTF8Encoding(false)
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            Directory.Delete(this.tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Target_manifest_is_pinned_to_exact_36_tables_fixture_sha_and_empty_ledger()
    {
        var manifest = SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();
        Assert.Equal(36, manifest.Tables.Count);
        Assert.Equal(
            SessionAnalysisGetGuard.TargetSchemaSha256,
            manifest.SchemaSha256,
            StringComparer.OrdinalIgnoreCase
        );
        Assert.Equal(
            "755b9574feb8e94c649e9f5e96be7d4b5546a184fca9a205e6608543fd57911c",
            manifest.FixtureSha256,
            StringComparer.OrdinalIgnoreCase
        );
        Assert.Equal(SessionAnalysisGetGuard.TargetMigrations, manifest.Migrations);
        var ledger = Assert.Single(manifest.Tables, t => t.TableName == "usage_ledger_allocation");
        Assert.Equal(0, ledger.RowCount);
        Assert.Equal(SessionAnalysisGetGuard.EmptyLedgerSha256, ledger.ContentSha256);
    }

    [Fact]
    public void Paths_reject_off_root_wrong_filename_and_tracked_admin_env()
    {
        Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.ValidateAdminEnvPath("../outside.env", (_, _) => { })
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.ValidateAdminEnvPath("./.env.other", (_, _) => { })
        );
        Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.ValidateAll(
                requireAdminEnvExists: true,
                validateGitIgnoredAndUntracked: (path, _) =>
                {
                    if (
                        string.Equals(
                            path,
                            this.paths.AdminEnvFilePath,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        throw new ActualResultGetOperationException(
                            SessionAnalysisGetCommands.PrepareCommand,
                            "paths",
                            "TrackedOrUnignoredFile"
                        );
                    }
                }
            )
        );
    }

    [Fact]
    public void Paths_validate_lifecycle_lock_and_registry_json_even_when_missing()
    {
        var expectedRoot = Path.GetFullPath(this.paths.RepositoryRoot);
        var expectedLock = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "lifecycle.lock")
        );
        var expectedRegistry = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "registry.json")
        );
        Assert.False(File.Exists(expectedLock));
        Assert.False(File.Exists(expectedRegistry));

        var validated = new List<(string Path, string Root)>();
        this.paths.ValidateAll(
            requireAdminEnvExists: true,
            validateGitIgnoredAndUntracked: (path, root) => validated.Add((path, root))
        );

        Assert.Contains((expectedLock, expectedRoot), validated);
        Assert.Contains((expectedRegistry, expectedRoot), validated);
        Assert.False(File.Exists(expectedLock));
        Assert.False(File.Exists(expectedRegistry));
    }

    [Theory]
    [InlineData("lifecycle.lock")]
    [InlineData("registry.json")]
    public void Paths_reject_tracked_or_unignored_registry_control_files(string fileName)
    {
        var expectedRoot = Path.GetFullPath(this.paths.RepositoryRoot);
        var targetPath = Path.GetFullPath(Path.Combine(this.paths.RegistryDirectory, fileName));
        var validated = new List<(string Path, string Root)>();

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.ValidateAll(
                requireAdminEnvExists: true,
                validateGitIgnoredAndUntracked: (path, root) =>
                {
                    validated.Add((path, root));
                    if (string.Equals(path, targetPath, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ActualResultGetOperationException(
                            SessionAnalysisGetCommands.PrepareCommand,
                            "paths",
                            "TrackedOrUnignoredFile"
                        );
                    }
                }
            )
        );

        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("paths", ex.Stage);
        Assert.Equal("TrackedOrUnignoredFile", ex.FailureKind);
        Assert.Contains((targetPath, expectedRoot), validated);
        Assert.False(File.Exists(targetPath));
    }

    [Fact]
    public void Paths_reject_tampered_target_path_collision()
    {
        var collided = this.paths with { TargetSettingsPathB = this.paths.ActiveSettingsPathA };
        Assert.Throws<ActualResultGetOperationException>(() =>
            collided.ValidateAll(requireAdminEnvExists: true, (_, _) => { })
        );
    }

    [Fact]
    public void Paths_reject_unexpected_files_in_target_directory()
    {
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        File.WriteAllText(Path.Combine(this.paths.TargetDirectoryB, "unexpected.txt"), "stray");

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.EnsureNoUnexpectedFilesInTargetDirectory()
        );
        Assert.Equal("UnexpectedTargetDirectoryFile", ex.FailureKind);
    }

    [Fact]
    public void Paths_reject_regular_file_in_place_of_target_directory()
    {
        var sentinel = new UTF8Encoding(false).GetBytes("not-a-directory");
        File.WriteAllBytes(this.paths.TargetDirectoryB, sentinel);

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.EnsureNoUnexpectedFilesInTargetDirectory()
        );
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("target-dir", ex.Stage);
        Assert.Equal("UnexpectedTargetDirectoryFile", ex.FailureKind);
        Assert.True(File.Exists(this.paths.TargetDirectoryB));
        Assert.Equal(sentinel, File.ReadAllBytes(this.paths.TargetDirectoryB));
    }

    [Theory]
    [InlineData(".ENV.GET-TESTS.LOCAL")]
    [InlineData(".env.Get-Tests.local")]
    [InlineData("OPERATION-STATE.JSON")]
    [InlineData("Operation-State.json")]
    public void Paths_reject_wrong_case_canonical_names_in_target_directory(string fileName)
    {
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var filePath = Path.Combine(this.paths.TargetDirectoryB, fileName);
        var sentinel = new UTF8Encoding(false).GetBytes("wrong-case-content");
        File.WriteAllBytes(filePath, sentinel);

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            this.paths.EnsureNoUnexpectedFilesInTargetDirectory()
        );
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("target-dir", ex.Stage);
        Assert.Equal("UnexpectedTargetDirectoryFile", ex.FailureKind);
        Assert.Equal(sentinel, File.ReadAllBytes(filePath));
    }

    [Fact]
    public void Paths_allow_missing_empty_and_exact_canonical_target_directory()
    {
        // Missing directory
        Assert.False(Directory.Exists(this.paths.TargetDirectoryB));
        this.paths.EnsureNoUnexpectedFilesInTargetDirectory();

        // Empty directory
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        this.paths.EnsureNoUnexpectedFilesInTargetDirectory();

        // Exact canonical settings file only
        File.WriteAllText(this.paths.TargetSettingsPathB, "settings");
        this.paths.EnsureNoUnexpectedFilesInTargetDirectory();

        // Both exact canonical files
        File.WriteAllText(this.paths.RecoveryStatePath, "{}");
        this.paths.EnsureNoUnexpectedFilesInTargetDirectory();

        // Exact canonical recovery state only
        File.Delete(this.paths.TargetSettingsPathB);
        this.paths.EnsureNoUnexpectedFilesInTargetDirectory();
    }

    [Theory]
    [InlineData("BREWBOT_TEST_READ_CONNECTION", "Host=evil")]
    [InlineData("BREWBOT_TEST_READ_GENERATION", "other")]
    [InlineData("BREWBOT_TEST_READ_FIXTURE_PROFILE", "baseline-v1")]
    [InlineData("BREWBOT_TEST_READ_ENV_FILE", "C:\\other\\.env.get-tests.local")]
    public void Environment_guard_rejects_conflicting_overrides(string name, string value)
    {
        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            SessionAnalysisGetGuard.ValidateNoConflictingEnvironmentOverrides(
                this.paths.ActiveSettingsPathA,
                (key, _) => key == name ? value : null
            )
        );
        Assert.Equal("ConflictingEnvironmentOverride", ex.FailureKind);
    }

    [Fact]
    public void Guard_rejects_pending_predecessor_recovery_and_own_recovery_state()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.PredecessorRecoveryStatePath)!);
        File.WriteAllText(this.paths.PredecessorRecoveryStatePath, "{}");
        var predEx = Assert.Throws<ActualResultGetOperationException>(() =>
            SessionAnalysisGetGuard.EnsureNoPendingPredecessorRecovery(this.paths)
        );
        Assert.Equal("PendingPredecessorRecovery", predEx.FailureKind);

        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        File.WriteAllText(this.paths.RecoveryStatePath, "{}");
        var ownEx = Assert.Throws<ActualResultGetOperationException>(() =>
            SessionAnalysisGetGuard.EnsureNoOwnRecoveryState(this.paths)
        );
        Assert.Equal("UnresolvedRecoveryState", ownEx.FailureKind);
    }

    [Fact]
    public void Guard_rejects_existing_ready_target_without_settings_file()
    {
        var manifest = SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();
        var gen = "a0000000000000000000000000000001";
        var nonce = "b00000000000000000000000000000000000000000000001";
        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                gen,
                $"bbget_{gen}",
                201,
                $"bbgetr_{gen}",
                202,
                "srv-1",
                nonce,
                "Ready",
                manifest.SchemaSha256,
                manifest.FixtureSha256,
                DateTimeOffset.UtcNow,
                null
            )
        );

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings(
                this.paths.RegistryDirectory,
                manifest
            )
        );
        Assert.Equal("ExistingReadyTargetWithoutSettings", ex.FailureKind);
    }

    [Fact]
    public void Verify_provisioned_matches_published_rejects_mismatched_identity()
    {
        var manifest = SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();
        var entry = new ReadDatabaseRegistryEntry(
            "a0000000000000000000000000000002",
            "bbget_b",
            201,
            "bbgetr_b",
            202,
            "srv-1",
            "b00000000000000000000000000000000000000000000002",
            "Ready",
            manifest.SchemaSha256,
            manifest.FixtureSha256,
            DateTimeOffset.UtcNow,
            null
        );
        var provisioned = new ReadDatabaseIdentity(
            "a0000000000000000000000000000002",
            "bbget_b",
            201,
            "bbgetr_b",
            202,
            "srv-1",
            "b00000000000000000000000000000000000000000000002",
            manifest.SchemaSha256,
            manifest.FixtureSha256
        );
        var mismatchLive = provisioned with { OwnershipNonce = "nonce-other" };

        var ex = Assert.Throws<ActualResultGetOperationException>(() =>
            SessionAnalysisGetGuard.VerifyProvisionedMatchesPublished(
                provisioned,
                entry,
                mismatchLive
            )
        );
        Assert.Equal("ProvisionedIdentityMismatch", ex.FailureKind);
    }
}
