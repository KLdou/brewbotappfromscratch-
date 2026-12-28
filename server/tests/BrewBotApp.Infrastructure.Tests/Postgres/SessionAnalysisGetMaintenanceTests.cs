using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetMaintenanceTests : IDisposable
{
    private const string genA = "10000000000000000000000000000001";
    private const string nonceA = "200000000000000000000000000000000000000000000001";
    private const string genB1 = "10000000000000000000000000000002";
    private const string nonceB1 = "200000000000000000000000000000000000000000000002";
    private const string genBReuse = "10000000000000000000000000000003";
    private const string nonceBReuse = "200000000000000000000000000000000000000000000003";
    private const string genBWrongSrv = "10000000000000000000000000000004";
    private const string nonceBWrongSrv = "200000000000000000000000000000000000000000000004";
    private const string genBPartial = "10000000000000000000000000000005";
    private const string nonceBPartial = "200000000000000000000000000000000000000000000005";
    private const string genBTamper = "10000000000000000000000000000006";
    private const string nonceBTamper = "200000000000000000000000000000000000000000000006";
    private const string genBPrior = "10000000000000000000000000000007";
    private const string nonceBPrior = "200000000000000000000000000000000000000000000007";
    private const string genBOther = "10000000000000000000000000000008";
    private const string nonceBOther = "200000000000000000000000000000000000000000000008";
    private const string genJournalOnly = "10000000000000000000000000000009";
    private const string nonceJournalOnly = "200000000000000000000000000000000000000000000009";

    private readonly string tempRoot;
    private readonly SessionAnalysisGetPaths paths;
    private readonly ReadDatabaseManifest manifestA;
    private static readonly Lazy<ReadDatabaseManifest> cachedManifestA = new(
        ActualResultGetSnapshot.LoadAndVerifyTargetManifest
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedManifestB = new(
        SessionAnalysisGetGuard.LoadAndVerifyTargetManifest
    );

    private readonly ReadDatabaseManifest manifestB;
    private readonly ReadDatabaseRegistryEntry entryA;
    private readonly ReadDatabaseIdentity liveA;
    private readonly byte[] bytesA;

    public SessionAnalysisGetMaintenanceTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "bb-sa-maint-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "<Solution />");
        this.paths = SessionAnalysisGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);

        File.WriteAllText(
            this.paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=admin;Password=secret\"\n",
            new UTF8Encoding(false)
        );

        this.manifestA = cachedManifestA.Value;
        this.manifestB = cachedManifestB.Value;
        this.entryA = new ReadDatabaseRegistryEntry(
            genA,
            $"bbget_{genA}",
            101,
            $"bbgetr_{genA}",
            102,
            "srv-main",
            nonceA,
            "Ready",
            this.manifestA.SchemaSha256,
            this.manifestA.FixtureSha256,
            DateTimeOffset.UtcNow,
            null
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, this.entryA);
        this.liveA = ToIdentity(this.entryA);
        this.bytesA = BuildSettingsBytes(
            this.entryA.DatabaseName,
            this.entryA.Generation,
            this.entryA.ReaderRoleName,
            this.entryA.DatabaseOid,
            this.entryA.ReaderRoleOid,
            this.entryA.ServerIdentity,
            this.entryA.OwnershipNonce,
            SessionAnalysisGetGuard.PredecessorProfileId
        );
        File.WriteAllBytes(this.paths.ActiveSettingsPathA, this.bytesA);
    }

    public void Dispose()
    {
        if (Directory.Exists(this.tempRoot))
        {
            Directory.Delete(this.tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Provisions_new_generation_wires_server_guard_preserves_a_and_clears_own_marker()
    {
        var entryB = NewEntryB(this.manifestB, genB1, 201, 202, nonceB1, "srv-main");
        var reader = new FakeReader(this.liveA, ToIdentity(entryB));
        SessionAnalysisProvisionRequest? captured = null;
        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);

        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            reader,
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                captured = request;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.False(result.ReusedExisting);
        Assert.Equal(genB1, result.Generation);
        Assert.NotNull(captured);
        Assert.Equal(this.entryA.ServerIdentity, captured!.ExpectedServerIdentity);
        Assert.Equal(SessionAnalysisGetGuard.TargetProfileId, captured.FixtureProfileId);
        Assert.True(captured.SkipBroadRecovery);
        Assert.False(captured.AcquireLifecycleLock);
        Assert.True(captured.Refresh);
        Assert.Equal(this.paths.TargetSettingsPathB, captured.TargetSettingsPathB);
        Assert.Equal(this.paths.RegistryDirectory, captured.RegistryDirectory);
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(
            [
                new FakeReaderCall(
                    this.entryA.Generation,
                    SessionAnalysisGetGuard.PredecessorProfileId,
                    this.manifestA.SchemaSha256,
                    this.manifestA.FixtureSha256
                ),
                new FakeReaderCall(
                    entryB.Generation,
                    SessionAnalysisGetGuard.TargetProfileId,
                    this.manifestB.SchemaSha256,
                    this.manifestB.FixtureSha256
                ),
                new FakeReaderCall(
                    this.entryA.Generation,
                    SessionAnalysisGetGuard.PredecessorProfileId,
                    this.manifestA.SchemaSha256,
                    this.manifestA.FixtureSha256
                ),
            ],
            reader.Calls
        );
    }

    [Fact]
    public async Task Reuses_existing_b_only_while_its_registry_match_is_unique()
    {
        var entryB = NewEntryB(this.manifestB, genBReuse, 301, 302, nonceBReuse, "srv-main");
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var bBytes = BuildSettingsBytes(
            entryB.DatabaseName,
            entryB.Generation,
            entryB.ReaderRoleName,
            entryB.DatabaseOid,
            entryB.ReaderRoleOid,
            entryB.ServerIdentity,
            entryB.OwnershipNonce,
            SessionAnalysisGetGuard.TargetProfileId
        );
        File.WriteAllBytes(this.paths.TargetSettingsPathB, bBytes);

        var provisioned = false;
        var reader = new FakeReader(this.liveA, ToIdentity(entryB));
        Task<SessionAnalysisGetPrepareResult> PrepareAsync() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not reprovision valid B.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            );

        var result = await PrepareAsync();
        Assert.False(provisioned);
        Assert.True(result.ReusedExisting);
        Assert.Equal(entryB.Generation, result.Generation);
        Assert.Equal(
            [
                new FakeReaderCall(
                    this.entryA.Generation,
                    SessionAnalysisGetGuard.PredecessorProfileId,
                    this.manifestA.SchemaSha256,
                    this.manifestA.FixtureSha256
                ),
                new FakeReaderCall(
                    entryB.Generation,
                    SessionAnalysisGetGuard.TargetProfileId,
                    this.manifestB.SchemaSha256,
                    this.manifestB.FixtureSha256
                ),
            ],
            reader.Calls
        );

        ReadDatabaseRegistry.SaveEntry(
            this.paths.RegistryDirectory,
            NewEntryB(this.manifestB, genB1, 401, 402, nonceB1, "srv-main")
        );
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(PrepareAsync);
        Assert.Equal("ExistingReadyTargetWithoutSettings", ex.FailureKind);
        Assert.False(provisioned);
        Assert.Equal(this.bytesA, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(bBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
    }

    [Fact]
    public async Task Refuses_existing_b_on_different_server()
    {
        var diffServer = NewEntryB(
            this.manifestB,
            genBWrongSrv,
            401,
            402,
            nonceBWrongSrv,
            "srv-other"
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, diffServer);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var bBytes = BuildSettingsBytes(
            diffServer.DatabaseName,
            diffServer.Generation,
            diffServer.ReaderRoleName,
            diffServer.DatabaseOid,
            diffServer.ReaderRoleOid,
            diffServer.ServerIdentity,
            diffServer.OwnershipNonce,
            SessionAnalysisGetGuard.TargetProfileId
        );
        File.WriteAllBytes(this.paths.TargetSettingsPathB, bBytes);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, ToIdentity(diffServer)),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );
        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("validate-existing-b", ex.Stage);
        Assert.Equal("ServerIdentityMismatch", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(bBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refuses_existing_b_on_same_server_oid_collision(bool collideDatabaseOid)
    {
        var dbOid = collideDatabaseOid ? this.entryA.DatabaseOid : 401u;
        var roleOid = collideDatabaseOid ? 402u : this.entryA.ReaderRoleOid;
        var colliding = NewEntryB(
            this.manifestB,
            genBWrongSrv,
            dbOid,
            roleOid,
            nonceBWrongSrv,
            "srv-main"
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, colliding);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var bBytes = BuildSettingsBytes(
            colliding.DatabaseName,
            colliding.Generation,
            colliding.ReaderRoleName,
            colliding.DatabaseOid,
            colliding.ReaderRoleOid,
            colliding.ServerIdentity,
            colliding.OwnershipNonce,
            SessionAnalysisGetGuard.TargetProfileId
        );
        File.WriteAllBytes(this.paths.TargetSettingsPathB, bBytes);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, ToIdentity(colliding)),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("validate-existing-b", ex.Stage);
        Assert.Equal("GenerationIdentityCollision", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(bBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Theory]
    [InlineData(false, "AclConfigured")]
    [InlineData(true, "Ready")]
    public async Task Interrupted_publication_retains_recovery_marker_and_blocks_retry(
        bool persistReadyBeforeCrash,
        string expectedStage
    )
    {
        var entryB = NewEntryB(this.manifestB, genBPartial, 501, 502, nonceBPartial, "srv-main");
        var priorA = ReadDatabaseRegistry.FindEntry(
            this.paths.RegistryDirectory,
            this.entryA.Generation
        );
        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var provisionCalls = 0;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, ToIdentity(entryB)),
                new SessionAnalysisGetSeed(),
                (request, _) =>
                {
                    provisionCalls++;
                    var preReady = entryB with { Stage = "AclConfigured" };
                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, preReady);
                    request.OnReadyBeforePublish(entryB);
                    Assert.True(File.Exists(this.paths.RecoveryStatePath));
                    Assert.Equal(
                        "AclConfigured",
                        ReadDatabaseRegistry
                            .FindEntry(this.paths.RegistryDirectory, genBPartial)
                            ?.Stage
                    );
                    if (persistReadyBeforeCrash)
                    {
                        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
                    }

                    // Simulate interruption before writing B settings file
                    throw new IOException("simulated crash before publish");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.Equal(1, provisionCalls);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("provision", ex.Stage);
        Assert.Equal("ProvisionFailed", ex.FailureKind);
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(
            priorA,
            ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, this.entryA.Generation)
        );
        Assert.Equal(
            expectedStage,
            ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, genBPartial)?.Stage
        );

        var marker = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(marker);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, marker!.Operation);
        Assert.Equal(ActualResultGetRecovery.PhasePrepareReadyUnpublished, marker.Phase);
        Assert.Equal(this.entryA.Generation, marker.OldGeneration);
        Assert.Equal(genBPartial, marker.NewGeneration);

        var markerBytesBefore = File.ReadAllBytes(this.paths.RecoveryStatePath);
        var registryBeforeRetry = SnapshotDirectoryFiles(this.paths.RegistryDirectory);

        var retryEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, ToIdentity(entryB)),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisionCalls++;
                    throw new InvalidOperationException("Must not create duplicate DB.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.Equal(1, provisionCalls);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, retryEx.Operation);
        Assert.Equal("recovery", retryEx.Stage);
        Assert.Equal("UnresolvedRecoveryState", retryEx.FailureKind);
        Assert.Equal(markerBytesBefore, File.ReadAllBytes(this.paths.RecoveryStatePath));
        Assert.Equal(registryBeforeRetry, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
    }

    [Fact]
    public async Task Detects_lock_contention_cancellation_and_changed_a_bytes()
    {
        // Lock contention
        await using (
            var heldLock = await ReadLifecycleLock.AcquireAsync(
                this.paths.RegistryDirectory,
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )
        {
            var lockEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
                SessionAnalysisGetMaintenance.PrepareAsync(
                    this.paths,
                    "./.env",
                    new FakeReader(this.liveA),
                    new SessionAnalysisGetSeed(),
                    (_, _) => throw new InvalidOperationException("Must not run under lock."),
                    getEnvVar: (_, _) => null,
                    validateGitIgnoredAndUntracked: (_, _) => { },
                    loadEffectiveReader: path =>
                        ReadTestDatabaseSettings.FromSources(null, null, path),
                    getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations,
                    lockTimeout: TimeSpan.FromMilliseconds(150)
                )
            );
            Assert.Equal("LockContention", lockEx.FailureKind);
        }

        // Changed A bytes during prepare
        var tamperedEntryB = NewEntryB(
            this.manifestB,
            genBTamper,
            601,
            602,
            nonceBTamper,
            "srv-main"
        );
        var changedEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, ToIdentity(tamperedEntryB)),
                new SessionAnalysisGetSeed(),
                (request, _) =>
                {
                    File.AppendAllText(this.paths.ActiveSettingsPathA, "# tampered\n");
                    return Task.FromResult(this.PublishReadyEntryB(request, tamperedEntryB));
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );
        Assert.Equal("ActiveSettingsChangedDuringPrepare", changedEx.FailureKind);

        // Cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) => throw new InvalidOperationException("Must not run cancelled."),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations,
                cancellationToken: cts.Token
            )
        );
    }

    [Theory]
    [InlineData("Ready", true)]
    [InlineData("Failed", false)]
    [InlineData("CleanedUp", false)]
    public async Task Rejects_inconsistent_target_cleanup_record_before_provisioning(
        string stage,
        bool hasCleanedUpAtUtc
    )
    {
        var priorB = NewEntryB(
            this.manifestB,
            genBPrior,
            701,
            702,
            nonceBPrior,
            "srv-main",
            stage,
            hasCleanedUpAtUtc ? DateTimeOffset.UtcNow : null
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, priorB);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        ToIdentity(NewEntryB(this.manifestB, genB1, 711, 712, nonceB1, "srv-main"))
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("InconsistentTargetRegistryEntry", ex.FailureKind);
        Assert.DoesNotContain(priorB.Generation, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(priorB.DatabaseName, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Theory]
    [InlineData("Failed")]
    [InlineData("CleanedUp")]
    public async Task Allows_provisioning_when_prior_target_is_terminal_with_cleanup_date(
        string stage
    )
    {
        var priorB = NewEntryB(
            this.manifestB,
            genBPrior,
            721,
            722,
            nonceBPrior,
            "srv-main",
            stage,
            DateTimeOffset.UtcNow
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, priorB);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var provisioned = false;

        var entryB = NewEntryB(this.manifestB, genB1, 731, 732, nonceB1, "srv-main");
        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genB1, result.Generation);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
    }

    [Theory]
    [InlineData("Ready", true)]
    [InlineData("Failed", false)]
    [InlineData("CleanedUp", false)]
    public async Task Ignores_inconsistent_cleanup_record_for_unrelated_manifest(
        string stage,
        bool hasCleanedUpAtUtc
    )
    {
        var unrelated = NewEntryB(
            this.manifestA,
            genBOther,
            741,
            742,
            nonceBOther,
            "srv-main",
            stage,
            hasCleanedUpAtUtc ? DateTimeOffset.UtcNow : null
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, unrelated);

        var provisioned = false;

        var entryB = NewEntryB(this.manifestB, genB1, 751, 752, nonceB1, "srv-main");
        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genB1, result.Generation);
    }

    [Fact]
    public async Task Refuses_valid_ready_duplicate_without_settings_and_without_provisioning()
    {
        var priorB = NewEntryB(this.manifestB, genBPrior, 761, 762, nonceBPrior, "srv-main");
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, priorB);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision duplicate B.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("ExistingReadyTargetWithoutSettings", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_regular_file_in_place_of_target_directory_before_provisioning()
    {
        var sentinel = new UTF8Encoding(false).GetBytes("regular-file-not-directory");
        File.WriteAllBytes(this.paths.TargetDirectoryB, sentinel);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        ToIdentity(NewEntryB(this.manifestB, genB1, 771, 772, nonceB1, "srv-main"))
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("target-dir", ex.Stage);
        Assert.Equal("UnexpectedTargetDirectoryFile", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.True(File.Exists(this.paths.TargetDirectoryB));
        Assert.Equal(sentinel, File.ReadAllBytes(this.paths.TargetDirectoryB));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_wrong_case_target_settings_file_before_provisioning()
    {
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var wrongCasePath = Path.Combine(this.paths.TargetDirectoryB, ".ENV.GET-TESTS.LOCAL");
        var sentinel = new UTF8Encoding(false).GetBytes("wrong-case-settings");
        File.WriteAllBytes(wrongCasePath, sentinel);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        ToIdentity(NewEntryB(this.manifestB, genB1, 781, 782, nonceB1, "srv-main"))
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("target-dir", ex.Stage);
        Assert.Equal("UnexpectedTargetDirectoryFile", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(sentinel, File.ReadAllBytes(wrongCasePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_prepare_when_central_stage_lags_journal_without_repair()
    {
        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var laggingCentral = this.entryA with { Stage = "AclConfigured" };
        File.WriteAllText(
            registryPath,
            System.Text.Json.JsonSerializer.Serialize(
                new[] { laggingCentral },
                new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                }
            ),
            new UTF8Encoding(false)
        );

        // Normal LoadEntries still reconciles A to Ready.
        var loaded = ReadDatabaseRegistry.LoadEntries(this.paths.RegistryDirectory);
        Assert.Equal("Ready", Assert.Single(loaded, e => e.Generation == genA).Stage);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        ToIdentity(NewEntryB(this.manifestB, genB1, 791, 792, nonceB1, "srv-main"))
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("UnreconciledRegistryHistory", ex.FailureKind);
        Assert.DoesNotContain(genA, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(this.entryA.DatabaseName, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("registry.json", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_prepare_when_journal_only_prior_generation_exists()
    {
        var journalOnly = NewEntryB(
            this.manifestA,
            genJournalOnly,
            801,
            802,
            nonceJournalOnly,
            "srv-main"
        );
        var journalPath = Path.Combine(
            this.paths.RegistryDirectory,
            $"{genJournalOnly}.stage.json"
        );
        File.WriteAllText(
            journalPath,
            System.Text.Json.JsonSerializer.Serialize(
                journalOnly,
                new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                }
            ),
            new UTF8Encoding(false)
        );

        // Normal LoadEntries still includes the journal-only generation.
        var loaded = ReadDatabaseRegistry.LoadEntries(this.paths.RegistryDirectory);
        Assert.Contains(loaded, e => e.Generation == genJournalOnly);

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    return Task.FromResult(
                        ToIdentity(NewEntryB(this.manifestB, genB1, 811, 812, nonceB1, "srv-main"))
                    );
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("preflight-registry", ex.Stage);
        Assert.Equal("UnreconciledRegistryHistory", ex.FailureKind);
        Assert.DoesNotContain(genJournalOnly, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(journalOnly.DatabaseName, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("registry.json", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Allows_prepare_when_central_registry_differs_only_in_order_and_json_formatting()
    {
        var priorCleaned = NewEntryB(
            this.manifestB,
            genBPrior,
            821,
            822,
            nonceBPrior,
            "srv-main",
            "CleanedUp",
            DateTimeOffset.UtcNow
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, priorCleaned);

        // Rewrite central registry minified and in reverse order with identical typed values.
        var registryPath = Path.Combine(this.paths.RegistryDirectory, "registry.json");
        var journalAPath = Path.Combine(this.paths.RegistryDirectory, $"{genA}.stage.json");
        var journalPriorPath = Path.Combine(
            this.paths.RegistryDirectory,
            $"{genBPrior}.stage.json"
        );
        var journalABefore = File.ReadAllBytes(journalAPath);
        var journalPriorBefore = File.ReadAllBytes(journalPriorPath);
        File.WriteAllText(
            registryPath,
            System.Text.Json.JsonSerializer.Serialize(
                new[] { priorCleaned, this.entryA },
                new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = false,
                    PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                }
            ),
            new UTF8Encoding(false)
        );

        var provisioned = false;

        var entryB = NewEntryB(this.manifestB, genB1, 831, 832, nonceB1, "srv-main");
        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genB1, result.Generation);

        // Inspect typed prior A/C and new B directly from central registry.json (not merged load).
        var centralAfter = System.Text.Json.JsonSerializer.Deserialize<
            List<ReadDatabaseRegistryEntry>
        >(
            File.ReadAllText(registryPath),
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            }
        );
        Assert.NotNull(centralAfter);
        Assert.Equal(3, centralAfter!.Count);
        Assert.Equal(this.entryA, Assert.Single(centralAfter, e => e.Generation == genA));
        Assert.Equal(priorCleaned, Assert.Single(centralAfter, e => e.Generation == genBPrior));
        Assert.Equal(entryB, Assert.Single(centralAfter, e => e.Generation == genB1));
        Assert.Equal(journalABefore, File.ReadAllBytes(journalAPath));
        Assert.Equal(journalPriorBefore, File.ReadAllBytes(journalPriorPath));
    }

    [Theory]
    [InlineData("lifecycle.lock", false)]
    [InlineData("lifecycle.lock", true)]
    [InlineData("registry.json", false)]
    [InlineData("registry.json", true)]
    public async Task Rejects_prepare_when_registry_control_file_fails_git_validation(
        string fileName,
        bool fileExists
    )
    {
        var expectedRoot = Path.GetFullPath(this.paths.RepositoryRoot);
        var lockPath = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "lifecycle.lock")
        );
        var registryPath = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "registry.json")
        );
        var targetPath = Path.GetFullPath(Path.Combine(this.paths.RegistryDirectory, fileName));
        var lockSentinel = new UTF8Encoding(false).GetBytes("existing-lock-sentinel");

        if (string.Equals(fileName, "lifecycle.lock", StringComparison.Ordinal))
        {
            if (fileExists)
            {
                File.WriteAllBytes(lockPath, lockSentinel);
            }
            else
            {
                Assert.False(File.Exists(lockPath));
            }
        }
        else if (!fileExists)
        {
            File.Delete(registryPath);
            Assert.False(File.Exists(registryPath));
        }

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFilesIncludingLock(this.paths.RegistryDirectory);
        var validated = new List<(string Path, string Root)>();
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Should not provision.");
                },
                getEnvVar: (_, _) => null,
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
                },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("paths", ex.Stage);
        Assert.Equal("TrackedOrUnignoredFile", ex.FailureKind);
        Assert.Contains((targetPath, expectedRoot), validated);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(
            registryBefore,
            SnapshotDirectoryFilesIncludingLock(this.paths.RegistryDirectory)
        );
        if (string.Equals(fileName, "lifecycle.lock", StringComparison.Ordinal))
        {
            Assert.Equal(fileExists, File.Exists(lockPath));
            if (fileExists)
            {
                Assert.Equal(lockSentinel, File.ReadAllBytes(lockPath));
            }
        }
        else
        {
            Assert.Equal(fileExists, File.Exists(registryPath));
        }
    }

    [Fact]
    public async Task Allows_prepare_when_canonical_lock_and_registry_paths_pass_git_validation()
    {
        var expectedRoot = Path.GetFullPath(this.paths.RepositoryRoot);
        var expectedLock = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "lifecycle.lock")
        );
        var expectedRegistry = Path.GetFullPath(
            Path.Combine(this.paths.RegistryDirectory, "registry.json")
        );
        Assert.False(File.Exists(expectedLock));
        Assert.True(File.Exists(expectedRegistry));

        var validated = new List<(string Path, string Root)>();
        var provisioned = false;

        var entryB = NewEntryB(this.manifestB, genB1, 841, 842, nonceB1, "srv-main");
        var result = await SessionAnalysisGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            new FakeReader(this.liveA, ToIdentity(entryB)),
            new SessionAnalysisGetSeed(),
            (request, _) =>
            {
                provisioned = true;
                return Task.FromResult(this.PublishReadyEntryB(request, entryB));
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (path, root) => validated.Add((path, root)),
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
        );

        Assert.True(provisioned);
        Assert.False(result.ReusedExisting);
        Assert.Equal(genB1, result.Generation);
        Assert.Contains((expectedLock, expectedRoot), validated);
        Assert.Contains((expectedRegistry, expectedRoot), validated);
    }

    [Theory]
    [InlineData("DatabaseOid")]
    [InlineData("OwnershipNonce")]
    [InlineData("FixtureSha256")]
    public async Task Rejects_prepare_when_live_a_identity_differs_from_registry(string field)
    {
        var mismatchedA = field switch
        {
            "DatabaseOid" => this.liveA with { DatabaseOid = 999 },
            "OwnershipNonce" => this.liveA with { OwnershipNonce = "tampered-live-nonce" },
            "FixtureSha256" => this.liveA with { FixtureSha256 = new string('f', 64) },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(mismatchedA),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("validate-a", ex.Stage);
        Assert.Equal("LiveIdentityMismatch", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.False(File.Exists(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Theory]
    [InlineData("ReaderRoleOid")]
    [InlineData("ServerIdentity")]
    [InlineData("SchemaSha256")]
    public async Task Rejects_reuse_when_live_b_identity_differs_from_registry(string field)
    {
        var entryB = NewEntryB(this.manifestB, genBReuse, 301, 302, nonceBReuse, "srv-main");
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        var bBytes = BuildSettingsBytes(
            entryB.DatabaseName,
            entryB.Generation,
            entryB.ReaderRoleName,
            entryB.DatabaseOid,
            entryB.ReaderRoleOid,
            entryB.ServerIdentity,
            entryB.OwnershipNonce,
            SessionAnalysisGetGuard.TargetProfileId
        );
        File.WriteAllBytes(this.paths.TargetSettingsPathB, bBytes);

        var liveB = ToIdentity(entryB);
        var mismatchedB = field switch
        {
            "ReaderRoleOid" => liveB with { ReaderRoleOid = 998 },
            "ServerIdentity" => liveB with { ServerIdentity = "srv-tampered" },
            "SchemaSha256" => liveB with { SchemaSha256 = new string('e', 64) },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);
        var registryBefore = SnapshotDirectoryFiles(this.paths.RegistryDirectory);
        var provisioned = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, mismatchedB),
                new SessionAnalysisGetSeed(),
                (_, _) =>
                {
                    provisioned = true;
                    throw new InvalidOperationException("Must not provision.");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.False(provisioned);
        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("validate-existing-b", ex.Stage);
        Assert.Equal("LiveIdentityMismatch", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        Assert.Equal(bBytes, File.ReadAllBytes(this.paths.TargetSettingsPathB));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(registryBefore, SnapshotDirectoryFiles(this.paths.RegistryDirectory));
    }

    [Fact]
    public async Task Rejects_provisioned_b_when_live_b_identity_differs_from_registry()
    {
        var entryB = NewEntryB(this.manifestB, genB1, 851, 852, nonceB1, "srv-main");
        var mismatchedLiveB = ToIdentity(entryB) with { DatabaseOid = 999 };
        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.liveA, mismatchedLiveB),
                new SessionAnalysisGetSeed(),
                (request, _) => Task.FromResult(this.PublishReadyEntryB(request, entryB)),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("verify-published-b", ex.Stage);
        Assert.Equal("LiveIdentityMismatch", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        var marker = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(marker);
        Assert.Equal(ActualResultGetRecovery.PhasePrepareReadyUnpublished, marker!.Phase);
        Assert.Equal(genB1, marker.NewGeneration);
    }

    [Fact]
    public async Task Rejects_prepare_when_revalidated_live_a_identity_changes()
    {
        var entryB = NewEntryB(this.manifestB, genB1, 861, 862, nonceB1, "srv-main");
        var reader = new FakeReader(ToIdentity(entryB)).WithResponder(
            this.entryA.Generation,
            callIndex =>
                callIndex == 0
                    ? this.liveA
                    : this.liveA with
                    {
                        OwnershipNonce = "tampered-live-nonce",
                    }
        );
        var aBefore = File.ReadAllBytes(this.paths.ActiveSettingsPathA);

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new SessionAnalysisGetSeed(),
                (request, _) => Task.FromResult(this.PublishReadyEntryB(request, entryB)),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.Equal(SessionAnalysisGetCommands.PrepareCommand, ex.Operation);
        Assert.Equal("revalidate-a", ex.Stage);
        Assert.Equal("LiveIdentityMismatch", ex.FailureKind);
        Assert.Equal(aBefore, File.ReadAllBytes(this.paths.ActiveSettingsPathA));
        var marker = ActualResultGetRecovery.Load(this.paths.RecoveryStatePath);
        Assert.NotNull(marker);
        Assert.Equal(ActualResultGetRecovery.PhasePrepareReadyUnpublished, marker!.Phase);
        Assert.Equal(genB1, marker.NewGeneration);
    }

    private ReadDatabaseIdentity PublishReadyEntryB(
        SessionAnalysisProvisionRequest request,
        ReadDatabaseRegistryEntry entryB
    )
    {
        var preReady = entryB with { Stage = "AclConfigured" };
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, preReady);
        request.OnReadyBeforePublish(entryB);
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(
            "AclConfigured",
            ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, entryB.Generation)?.Stage
        );
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
        Directory.CreateDirectory(this.paths.TargetDirectoryB);
        File.WriteAllBytes(
            this.paths.TargetSettingsPathB,
            BuildSettingsBytes(
                entryB.DatabaseName,
                entryB.Generation,
                entryB.ReaderRoleName,
                entryB.DatabaseOid,
                entryB.ReaderRoleOid,
                entryB.ServerIdentity,
                entryB.OwnershipNonce,
                SessionAnalysisGetGuard.TargetProfileId
            )
        );
        return ToIdentity(entryB);
    }

    private static ReadDatabaseRegistryEntry NewEntryB(
        ReadDatabaseManifest manifest,
        string gen,
        uint dbOid,
        uint roleOid,
        string nonce,
        string serverId,
        string stage = "Ready",
        DateTimeOffset? cleanedUpAtUtc = null
    ) =>
        new(
            gen,
            $"bbget_{gen}",
            dbOid,
            $"bbgetr_{gen}",
            roleOid,
            serverId,
            nonce,
            stage,
            manifest.SchemaSha256,
            manifest.FixtureSha256,
            DateTimeOffset.UtcNow,
            cleanedUpAtUtc
        );

    private static Dictionary<string, string> SnapshotDirectoryFiles(string directory) =>
        Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path =>
                !string.Equals(Path.GetFileName(path), "lifecycle.lock", StringComparison.Ordinal)
            )
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToDictionary(
                path => Path.GetRelativePath(directory, path),
                path => Convert.ToBase64String(File.ReadAllBytes(path)),
                StringComparer.Ordinal
            );

    private static Dictionary<string, string> SnapshotDirectoryFilesIncludingLock(
        string directory
    ) =>
        Directory
            .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToDictionary(
                path => Path.GetRelativePath(directory, path),
                path => Convert.ToBase64String(File.ReadAllBytes(path)),
                StringComparer.Ordinal
            );

    private static ReadDatabaseIdentity ToIdentity(ReadDatabaseRegistryEntry entry) =>
        new(
            entry.Generation,
            entry.DatabaseName,
            entry.DatabaseOid,
            entry.ReaderRoleName,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce,
            entry.SchemaSha256,
            entry.FixtureSha256
        );

    private static byte[] BuildSettingsBytes(
        string dbName,
        string gen,
        string roleName,
        uint dbOid,
        uint roleOid,
        string serverId,
        string nonce,
        string profileId
    ) =>
        new UTF8Encoding(false).GetBytes(
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database={dbName};Username={roleName};Password=pw\"\n"
                + $"BREWBOT_TEST_READ_GENERATION=\"{gen}\"\n"
                + $"BREWBOT_TEST_READ_DATABASE_OID=\"{dbOid}\"\n"
                + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
                + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverId}\"\n"
                + $"BREWBOT_TEST_READ_NONCE=\"{nonce}\"\n"
                + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n"
        );

    private sealed record FakeReaderCall(
        string Generation,
        string FixtureProfileId,
        string SchemaSha256,
        string FixtureSha256
    );

    private sealed class FakeReader : IActualResultGetReader
    {
        private readonly Dictionary<string, Func<int, ReadDatabaseIdentity>> responders = new(
            StringComparer.Ordinal
        );
        private readonly Dictionary<string, int> callCounts = new(StringComparer.Ordinal);

        public FakeReader(params ReadDatabaseIdentity[] identities)
        {
            foreach (var identity in identities)
            {
                this.responders[identity.Generation] = _ => identity;
            }
        }

        public List<FakeReaderCall> Calls { get; } = [];

        public FakeReader WithResponder(
            string generation,
            Func<int, ReadDatabaseIdentity> responder
        )
        {
            this.responders[generation] = responder;
            return this;
        }

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Calls.Add(
                new FakeReaderCall(
                    settings.Generation,
                    settings.FixtureProfileId,
                    expectedManifest.SchemaSha256,
                    expectedManifest.FixtureSha256
                )
            );
            if (!this.responders.TryGetValue(settings.Generation, out var responder))
            {
                throw new InvalidOperationException(
                    $"Unexpected generation in independent fake reader: {settings.Generation}"
                );
            }

            this.callCounts.TryGetValue(settings.Generation, out var count);
            this.callCounts[settings.Generation] = count + 1;
            return Task.FromResult(responder(count));
        }
    }
}
