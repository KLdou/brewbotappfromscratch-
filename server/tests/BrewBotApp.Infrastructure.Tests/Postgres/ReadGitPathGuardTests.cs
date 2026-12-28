using System.Diagnostics;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadGitPathGuardTests : IDisposable
{
    private readonly string tempRoot;

    public ReadGitPathGuardTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-git-path-guard-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(this.tempRoot);
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "<Solution />");
        RunGit(this.tempRoot, "init", "-q");
        File.WriteAllText(
            Path.Combine(this.tempRoot, ".gitignore"),
            ".env\n.env.get-tests.local\n.artifacts/\n",
            new UTF8Encoding(false)
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            try
            {
                Directory.Delete(this.tempRoot, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    [Fact]
    public void Real_git_distinguishes_ignored_untracked_tracked_not_ignored_and_corrupt_index_failure()
    {
        var ignoredPath = Path.Combine(this.tempRoot, ".env.get-tests.local");
        File.WriteAllText(
            ignoredPath,
            "BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1\"\n",
            new UTF8Encoding(false)
        );

        // 1. Ignored and untracked succeeds for both ActualResultGetPaths and ReadSettingsPublisher.
        ActualResultGetPaths.ValidateGitIgnoredAndUntracked(ignoredPath, this.tempRoot);
        ReadSettingsPublisher.ValidateTargetFilePath(ignoredPath, this.tempRoot);

        // 2. Not ignored fails closed.
        var unignoredPath = Path.Combine(this.tempRoot, "unignored.local");
        File.WriteAllText(unignoredPath, "x\n", new UTF8Encoding(false));
        var notIgnoredEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(unignoredPath, this.tempRoot)
        );
        Assert.Equal("PathNotGitIgnored", notIgnoredEx.FailureKind);

        // 3. Force-added tracked file (even though ignored) fails closed as PathTrackedInGit.
        RunGit(this.tempRoot, "add", "-f", ".env.get-tests.local");
        var trackedEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(ignoredPath, this.tempRoot)
        );
        Assert.Equal("PathTrackedInGit", trackedEx.FailureKind);
        var pubTrackedEx = Assert.Throws<InvalidOperationException>(() =>
            ReadSettingsPublisher.ValidateTargetFilePath(ignoredPath, this.tempRoot)
        );
        Assert.Contains("Tracked", pubTrackedEx.Message, StringComparison.OrdinalIgnoreCase);

        // 4. Corrupt .git/index: git check-ignore --no-index still exits 0, but ls-files fails (exit 128).
        // Both ActualResultGetPaths and ReadSettingsPublisher must fail closed instead of treating error as untracked.
        File.WriteAllBytes(
            Path.Combine(this.tempRoot, ".git", "index"),
            Encoding.ASCII.GetBytes("CORRUPT_GIT_INDEX_BYTES")
        );
        var gitFailEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(ignoredPath, this.tempRoot)
        );
        Assert.Equal("GitCheckFailed", gitFailEx.FailureKind);
        Assert.DoesNotContain(this.tempRoot, gitFailEx.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "bad signature",
            gitFailEx.Message,
            StringComparison.OrdinalIgnoreCase
        );

        var pubFailEx = Assert.Throws<InvalidOperationException>(() =>
            ReadSettingsPublisher.ValidateTargetFilePath(ignoredPath, this.tempRoot)
        );
        Assert.DoesNotContain(this.tempRoot, pubFailEx.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "bad signature",
            pubFailEx.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task SessionAnalysis_prepare_aborts_with_GitCheckFailed_before_truncating_lifecycle_lock_or_mutating_registry_on_git_index_error()
    {
        var paths = SessionAnalysisGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(paths.RegistryDirectory);
        File.WriteAllText(
            paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=admin;Password=synthetic\"\n",
            new UTF8Encoding(false)
        );
        File.WriteAllText(
            paths.ActiveSettingsPathA,
            "BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=bbget_a;Username=bbgetr_a;Password=synthetic\"\n",
            new UTF8Encoding(false)
        );

        var lockPath = Path.Combine(paths.RegistryDirectory, "lifecycle.lock");
        var lockSentinel = Encoding.UTF8.GetBytes("existing-lock-sentinel-must-not-truncate");
        File.WriteAllBytes(lockPath, lockSentinel);

        var registryPath = Path.Combine(paths.RegistryDirectory, "registry.json");
        var registrySentinel = Encoding.UTF8.GetBytes("[]");
        File.WriteAllBytes(registryPath, registrySentinel);

        // Corrupt isolated temp repo .git/index so check-ignore --no-index succeeds but ls-files fails.
        File.WriteAllBytes(
            Path.Combine(this.tempRoot, ".git", "index"),
            Encoding.ASCII.GetBytes("CORRUPT_GIT_INDEX_BYTES")
        );

        var provisioned = false;
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                paths,
                "./.env",
                new ThrowingReader(),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision when Git check fails.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: ActualResultGetPaths.ValidateGitIgnoredAndUntracked,
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal("GitCheckFailed", ex.FailureKind);
        Assert.Equal(lockSentinel, File.ReadAllBytes(lockPath));
        Assert.Equal(registrySentinel, File.ReadAllBytes(registryPath));
        Assert.False(File.Exists(paths.TargetSettingsPathB));
        Assert.False(File.Exists(paths.RecoveryStatePath));
    }

    [Fact]
    public void Deterministic_process_seam_classifies_all_check_ignore_and_ls_files_outcomes_and_uses_literal_args()
    {
        var target = Path.Combine(this.tempRoot, ".env.get-tests.local");
        var capturedArgs = new List<IReadOnlyList<string>>();

        // 1. check-ignore 0 + ls-files --cached 0 with empty stdout -> IgnoredAndUntracked
        ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
            target,
            this.tempRoot,
            (_, args) =>
            {
                capturedArgs.Add(args);
                return new ReadGitProcessResult(0, string.Empty, string.Empty);
            }
        );
        Assert.Equal(2, capturedArgs.Count);
        Assert.Equal(
            ["check-ignore", "--quiet", "--no-index", "--", ".env.get-tests.local"],
            capturedArgs[0]
        );
        Assert.Equal(
            ["--literal-pathspecs", "ls-files", "--cached", "--", ".env.get-tests.local"],
            capturedArgs[1]
        );

        // 2. check-ignore 0 + ls-files 0 with non-empty stdout -> Tracked
        var trackedEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
                target,
                this.tempRoot,
                (_, args) =>
                    args[0] == "check-ignore"
                        ? new ReadGitProcessResult(0, string.Empty, string.Empty)
                        : new ReadGitProcessResult(0, ".env.get-tests.local\n", string.Empty)
            )
        );
        Assert.Equal("PathTrackedInGit", trackedEx.FailureKind);

        // 3. check-ignore 1 -> NotIgnored (normal mismatch)
        var notIgnoredEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
                target,
                this.tempRoot,
                (_, _) => new ReadGitProcessResult(1, string.Empty, string.Empty)
            )
        );
        Assert.Equal("PathNotGitIgnored", notIgnoredEx.FailureKind);

        // 4. check-ignore fatal (128) or start/read exception -> GitCheckFailed (not PathNotGitIgnored)
        var ignoreFatalEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
                target,
                this.tempRoot,
                (_, _) => new ReadGitProcessResult(128, string.Empty, "fatal: secret-stderr-token")
            )
        );
        Assert.Equal("GitCheckFailed", ignoreFatalEx.FailureKind);
        Assert.DoesNotContain(
            "secret-stderr-token",
            ignoreFatalEx.Message,
            StringComparison.OrdinalIgnoreCase
        );

        var ignoreThrowEx = Assert.Throws<ActualResultGetOperationException>(() =>
            ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
                target,
                this.tempRoot,
                (_, _) => throw new IOException("secret-start-error")
            )
        );
        Assert.Equal("GitCheckFailed", ignoreThrowEx.FailureKind);
        Assert.DoesNotContain(
            "secret-start-error",
            ignoreThrowEx.Message,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Theory]
    [InlineData(1)]
    [InlineData(128)]
    public async Task Deterministic_ls_files_nonzero_after_successful_ignore_fails_closed_for_both_publisher_and_session_prepare(
        int lsFilesExitCode
    )
    {
        var paths = SessionAnalysisGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(paths.RegistryDirectory);
        File.WriteAllText(
            paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=admin;Password=synthetic\"\n",
            new UTF8Encoding(false)
        );
        File.WriteAllText(
            paths.ActiveSettingsPathA,
            "BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=bbget_a;Username=bbgetr_a;Password=synthetic\"\n",
            new UTF8Encoding(false)
        );

        var lockPath = Path.Combine(paths.RegistryDirectory, "lifecycle.lock");
        var lockSentinel = Encoding.UTF8.GetBytes("deterministic-lock-sentinel");
        File.WriteAllBytes(lockPath, lockSentinel);

        var registryPath = Path.Combine(paths.RegistryDirectory, "registry.json");
        var registrySentinel = Encoding.UTF8.GetBytes("[]");
        File.WriteAllBytes(registryPath, registrySentinel);

        ReadGitProcessRunner failingLsFilesRunner = (_, args) =>
            args[0] == "check-ignore"
                ? new ReadGitProcessResult(0, string.Empty, string.Empty)
                : new ReadGitProcessResult(
                    lsFilesExitCode,
                    string.Empty,
                    "fatal: leaked-index-diagnostic"
                );

        // ReadSettingsPublisher must fail closed without echoing stderr or path.
        var pubEx = Assert.Throws<InvalidOperationException>(() =>
            ReadSettingsPublisher.ValidateTargetFilePath(
                paths.ActiveSettingsPathA,
                this.tempRoot,
                failingLsFilesRunner
            )
        );
        Assert.Contains("Git status", pubEx.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("leaked-index-diagnostic", pubEx.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(this.tempRoot, pubEx.Message, StringComparison.OrdinalIgnoreCase);

        // SessionAnalysisGetMaintenance.PrepareAsync must abort with GitCheckFailed before lock/registry mutation.
        var provisioned = false;
        var prepEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                paths,
                "./.env",
                new ThrowingReader(),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (path, root) =>
                    ActualResultGetPaths.ValidateGitIgnoredAndUntracked(
                        path,
                        root,
                        failingLsFilesRunner
                    ),
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal("GitCheckFailed", prepEx.FailureKind);
        Assert.DoesNotContain("leaked-index-diagnostic", prepEx.Message, StringComparison.Ordinal);
        Assert.Equal(lockSentinel, File.ReadAllBytes(lockPath));
        Assert.Equal(registrySentinel, File.ReadAllBytes(registryPath));
    }

    [Fact]
    public void Child_git_process_start_info_strips_inherited_repo_index_worktree_object_and_config_overrides()
    {
        var syntheticOverrides = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["GIT_DIR"] = "/synthetic/other/.git",
            ["GIT_WORK_TREE"] = "/synthetic/other",
            ["GIT_INDEX_FILE"] = "/synthetic/other/.git/index",
            ["GIT_OBJECT_DIRECTORY"] = "/synthetic/other/.git/objects",
            ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = "/synthetic/alt/objects",
            ["GIT_COMMON_DIR"] = "/synthetic/common/.git",
            ["GIT_CONFIG"] = "/synthetic/gitconfig",
            ["GIT_CONFIG_GLOBAL"] = "/synthetic/global-gitconfig",
            ["GIT_CONFIG_SYSTEM"] = "/synthetic/system-gitconfig",
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            ["GIT_CONFIG_PARAMETERS"] = "'core.excludesFile=/synthetic/ignore'",
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "core.excludesFile",
            ["GIT_CONFIG_VALUE_0"] = "/synthetic/ignore",
            ["BREWBOT_KEEP_TEST_MARKER"] = "keep-me",
        };

        var psi = ReadGitPathGuard.CreateGitProcessStartInfo(
            this.tempRoot,
            ["check-ignore", "--quiet", "--no-index", "--", ".env.get-tests.local"],
            syntheticOverrides
        );

        foreach (
            var forbiddenKey in syntheticOverrides.Keys.Where(k =>
                k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            Assert.False(
                psi.Environment.ContainsKey(forbiddenKey),
                $"Expected child Git ProcessStartInfo to strip inherited override '{forbiddenKey}'."
            );
        }

        Assert.Equal("keep-me", psi.Environment["BREWBOT_KEEP_TEST_MARKER"]);
    }

    [Fact]
    public void ReadOnly_guard_start_info_fails_closed_when_inherited_GIT_INDEX_FILE_is_set()
    {
        var syntheticOverrides = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["GIT_INDEX_FILE"] = "/synthetic/alternate/.git/index",
            ["BREWBOT_KEEP_TEST_MARKER"] = "keep-me",
        };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ReadGitPathGuard.CreateGitProcessStartInfo(
                this.tempRoot,
                ["--literal-pathspecs", "ls-files", "--cached", "--", ".env.get-tests.local"],
                syntheticOverrides,
                rejectInheritedIndexOverride: true
            )
        );
        Assert.DoesNotContain(
            "/synthetic/alternate",
            ex.Message,
            StringComparison.OrdinalIgnoreCase
        );

        // Distinct from sandbox init/add mode, which still strips GIT_INDEX_FILE cleanly.
        var sandboxPsi = ReadGitPathGuard.CreateGitProcessStartInfo(
            this.tempRoot,
            ["init", "-q"],
            syntheticOverrides,
            rejectInheritedIndexOverride: false
        );
        Assert.False(sandboxPsi.Environment.ContainsKey("GIT_INDEX_FILE"));
        Assert.Equal("keep-me", sandboxPsi.Environment["BREWBOT_KEEP_TEST_MARKER"]);
    }

    private static void RunGit(string workingDirectory, params string[] arguments)
    {
        var psi = ReadGitPathGuard.CreateGitProcessStartInfo(workingDirectory, arguments);

        using var process =
            Process.Start(psi) ?? throw new InvalidOperationException("Failed to start git.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var outText = stdout.GetAwaiter().GetResult();
        var errText = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"git {string.Join(' ', arguments)} failed ({process.ExitCode}): {outText} {errText}"
            );
        }
    }

    private sealed class ThrowingReader : IActualResultGetReader
    {
        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        ) =>
            throw new InvalidOperationException(
                "Reader should not be reached when Git check fails."
            );
    }
}
