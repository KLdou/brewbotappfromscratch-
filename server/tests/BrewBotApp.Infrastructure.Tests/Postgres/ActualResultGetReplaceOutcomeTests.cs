using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultGetReplaceOutcomeTests : IDisposable
{
    private const string serverA = "7400000000000000001";
    private const string oldGen = "11111111111111111111111111111111";
    private const string newGen = "22222222222222222222222222222222";
    private const string thirdGen = "33333333333333333333333333333333";
    private const string oldNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string newNonce = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string thirdNonce = "cccccccccccccccccccccccccccccccccccccccccccccccc";

    private static readonly Lazy<ReadDatabaseManifest> cachedOldManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyPredecessorManifest
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedNewManifest = new(
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest
    );

    private readonly string tempRoot;
    private readonly ActualResultGetPaths paths;

    public ActualResultGetReplaceOutcomeTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "brewbot-actual-result-replace-outcome-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(this.tempRoot);
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "");
        this.paths = ActualResultGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);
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

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Advancing_to_VerifyingA_failure_after_real_replace_reports_ReplacedPendingVerification_and_preserves_marker_and_bytes(
        string direction
    )
    {
        var (oldBytes, newBytes) = await this.SeedForDirectionAsync(direction);
        var expectedPublishedBytes = direction == "activate" ? newBytes : oldBytes;
        var verifyingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateVerifyingA
                : ActualResultGetRecovery.PhaseRollbackVerifyingA;
        var expectedReplacingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateReplacingA
                : ActualResultGetRecovery.PhaseRollbackReplacingA;

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            beforeRecoverySaveHook: phase =>
            {
                if (string.Equals(phase, verifyingPhase, StringComparison.Ordinal))
                {
                    throw new IOException("Simulated disk full advancing to VerifyingA.");
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("replace-a", ex.Stage);
        Assert.Equal("ReplacedPendingVerification", ex.FailureKind);
        Assert.Contains(
            "failure=ReplacedPendingVerification",
            ex.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(this.tempRoot, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expectedPublishedBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(expectedReplacingPhase, state!.Phase);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Publisher_throwing_after_successful_replace_reports_ReplacedPendingVerification_and_preserves_marker_and_bytes(
        string direction
    )
    {
        var (oldBytes, newBytes) = await this.SeedForDirectionAsync(direction);
        var expectedPublishedBytes = direction == "activate" ? newBytes : oldBytes;
        var expectedReplacingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateReplacingA
                : ActualResultGetRecovery.PhaseRollbackReplacingA;

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            afterReplaceBeforeCleanupHook: _ =>
                throw new IOException("Simulated post-replace .bak cleanup failure.")
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("replace-a", ex.Stage);
        Assert.Equal("ReplacedPendingVerification", ex.FailureKind);
        Assert.Contains(
            "failure=ReplacedPendingVerification",
            ex.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(expectedPublishedBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(expectedReplacingPhase, state!.Phase);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task External_A_observed_after_post_replace_failure_reports_ActiveModifiedExternally_and_preserves_external_bytes_and_marker(
        string direction
    )
    {
        var (oldBytes, newBytes) = await this.SeedForDirectionAsync(direction);
        var externalBytes = FormatSettingsBytes(
            thirdGen,
            103,
            203,
            serverA,
            thirdNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var expectedReplacingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateReplacingA
                : ActualResultGetRecovery.PhaseRollbackReplacingA;

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            afterReplaceBeforeCleanupHook: _ =>
            {
                File.WriteAllBytes(this.paths.ActiveSettingsPathA, externalBytes);
                throw new IOException("Simulated cleanup failure after external A overwrite.");
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("replace-a", ex.Stage);
        Assert.Equal("ActiveModifiedExternally", ex.FailureKind);
        Assert.Equal(externalBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(expectedReplacingPhase, state!.Phase);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Missing_A_observed_after_post_replace_failure_reports_ReplaceOutcomeUnconfirmed_and_preserves_marker(
        string direction
    )
    {
        var (oldBytes, newBytes) = await this.SeedForDirectionAsync(direction);
        var expectedReplacingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateReplacingA
                : ActualResultGetRecovery.PhaseRollbackReplacingA;

        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(
            reader,
            afterReplaceBeforeCleanupHook: _ =>
            {
                File.Delete(this.paths.ActiveSettingsPathA);
                throw new IOException("Simulated cleanup failure with A removed.");
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("replace-a", ex.Stage);
        Assert.Equal("ReplaceOutcomeUnconfirmed", ex.FailureKind);
        Assert.False(File.Exists(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(expectedReplacingPhase, state!.Phase);
    }

    [Theory]
    [InlineData("activate")]
    [InlineData("rollback")]
    public async Task Pre_write_failure_with_A_unchanged_retains_specific_failure_and_preserves_marker_and_bytes(
        string direction
    )
    {
        var (oldBytes, newBytes) = await this.SeedForDirectionAsync(direction);
        var expectedUnchangedA = direction == "activate" ? oldBytes : newBytes;
        var expectedReplacingPhase =
            direction == "activate"
                ? ActualResultGetRecovery.PhaseActivateReplacingA
                : ActualResultGetRecovery.PhaseRollbackReplacingA;

        var failPathCheck = false;
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = new ActualResultGetSelection(
            this.paths,
            reader,
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (path, _) =>
            {
                if (
                    failPathCheck
                    && string.Equals(
                        Path.GetFullPath(path),
                        Path.GetFullPath(this.paths.ActiveSettingsPathA),
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    failPathCheck = false;
                    throw new ActualResultGetOperationException(
                        "select-actual-results-get",
                        "replace-a",
                        "TrackedOrUnignoredFile"
                    );
                }
            },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2),
            beforeReplaceHook: phase =>
            {
                if (string.Equals(phase, expectedReplacingPhase, StringComparison.Ordinal))
                {
                    failPathCheck = true;
                }
            }
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            direction == "activate" ? selection.ActivateAsync() : selection.RollbackAsync()
        );

        Assert.Equal("TrackedOrUnignoredFile", ex.FailureKind);
        Assert.Equal(expectedUnchangedA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        var state = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(state);
        Assert.Equal(expectedReplacingPhase, state!.Phase);
    }

    [Fact]
    public async Task Offline_selector_reversible_cycle_activate_rollback_activate_preserves_stable_B_and_R_and_clears_markers()
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        var reader = new FakeReader(this.paths.RegistryDirectory);
        var selection = this.CreateSelection(reader);

        var firstActivate = await selection.ActivateAsync();
        Assert.Equal(ActualResultGetCommands.ActivateSubcommand, firstActivate.Action);
        Assert.Equal(newGen, firstActivate.ActiveGeneration);
        Assert.False(firstActivate.AlreadyInDesiredState);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));

        var rollback = await selection.RollbackAsync();
        Assert.Equal(ActualResultGetCommands.RollbackSubcommand, rollback.Action);
        Assert.Equal(oldGen, rollback.ActiveGeneration);
        Assert.False(rollback.AlreadyInDesiredState);
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));

        var secondActivate = await selection.ActivateAsync();
        Assert.Equal(ActualResultGetCommands.ActivateSubcommand, secondActivate.Action);
        Assert.Equal(newGen, secondActivate.ActiveGeneration);
        Assert.False(secondActivate.AlreadyInDesiredState);
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(newBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(oldBytes, File.ReadAllBytes(this.paths.BackupSettingsPathR));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    private async Task<(byte[] OldBytes, byte[] NewBytes)> SeedForDirectionAsync(string direction)
    {
        var (oldBytes, newBytes) = this.SeedReadyOldAndNew();
        if (direction == "rollback")
        {
            var setupSelection = this.CreateSelection(new FakeReader(this.paths.RegistryDirectory));
            _ = await setupSelection.ActivateAsync();
        }

        return (oldBytes, newBytes);
    }

    private ActualResultGetSelection CreateSelection(
        IActualResultGetReader reader,
        Action<string>? beforeReplaceHook = null,
        Action<string>? beforeRecoverySaveHook = null,
        Action<string>? afterReplaceBeforeCleanupHook = null
    ) =>
        new(
            this.paths,
            reader,
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            lockTimeout: TimeSpan.FromSeconds(2),
            beforeReplaceHook: beforeReplaceHook,
            beforeRecoverySaveHook: beforeRecoverySaveHook
        )
        {
            AfterReplaceBeforeCleanupHook = afterReplaceBeforeCleanupHook,
        };

    private (byte[] OldBytes, byte[] NewBytes) SeedReadyOldAndNew()
    {
        var oldManifest = cachedOldManifest.Value;
        var newManifest = cachedNewManifest.Value;

        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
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
            )
        );
        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            new ReadDatabaseRegistryEntry(
                newGen,
                $"bbget_{newGen}",
                102,
                $"bbgetr_{newGen}",
                202,
                serverA,
                newNonce,
                "Ready",
                newManifest.SchemaSha256,
                newManifest.FixtureSha256,
                DateTimeOffset.UtcNow
            )
        );

        var oldBytes = FormatSettingsBytes(
            oldGen,
            101,
            201,
            serverA,
            oldNonce,
            ActualResultGetSnapshot.PredecessorProfileId
        );
        var newBytes = FormatSettingsBytes(
            newGen,
            102,
            202,
            serverA,
            newNonce,
            ActualResultGetSnapshot.TargetProfileId
        );

        File.WriteAllBytes(this.paths.ActiveSettingsPathA, oldBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(this.paths.TargetSettingsPathB)!);
        File.WriteAllBytes(this.paths.TargetSettingsPathB, newBytes);

        return (oldBytes, newBytes);
    }

    private static byte[] FormatSettingsBytes(
        string generation,
        uint dbOid,
        uint roleOid,
        string serverIdentity,
        string nonce,
        string profileId
    )
    {
        var content =
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=bbget_{generation};Username=bbgetr_{generation};Password=synthetic_pass\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{dbOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{nonce}\"\n"
            + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n";
        return new UTF8Encoding(false).GetBytes(content);
    }

    private sealed class FakeReader(string registryDirectory) : IActualResultGetReader
    {
        private readonly string registryDirectory = registryDirectory;

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            _ = cancellationToken;
            var entry =
                ReadDatabaseRegistry.FindEntry(this.registryDirectory, settings.Generation)
                ?? throw new InvalidOperationException("Missing registry entry.");

            return Task.FromResult(
                new ReadDatabaseIdentity(
                    entry.Generation,
                    entry.DatabaseName,
                    entry.DatabaseOid,
                    entry.ReaderRoleName,
                    entry.ReaderRoleOid,
                    entry.ServerIdentity,
                    entry.OwnershipNonce,
                    expectedManifest.SchemaSha256,
                    expectedManifest.FixtureSha256
                )
            );
        }
    }
}
