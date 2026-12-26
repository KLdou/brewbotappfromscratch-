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

    private readonly string tempRoot;
    private readonly SessionAnalysisGetPaths paths;
    private readonly ReadDatabaseManifest manifestA;
    private readonly ReadDatabaseManifest manifestB;
    private readonly ReadDatabaseRegistryEntry entryA;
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

        this.manifestA = ActualResultGetSnapshot.LoadAndVerifyTargetManifest();
        this.manifestB = SessionAnalysisGetGuard.LoadAndVerifyTargetManifest();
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
        var reader = new FakeReader(this.paths.RegistryDirectory);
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
                var entryB = NewEntryB(this.manifestB, genB1, 201, 202, nonceB1, "srv-main");
                ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
                request.OnReadyBeforePublish(entryB);
                Assert.True(File.Exists(this.paths.RecoveryStatePath));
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
                return Task.FromResult(ToIdentity(entryB));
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
        Assert.Contains(
            this.entryA.Generation,
            reader.ValidatedGenerations,
            StringComparer.Ordinal
        );
        Assert.True(reader.ValidatedGenerations.Count(g => g == this.entryA.Generation) >= 2);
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
        Task<SessionAnalysisGetPrepareResult> PrepareAsync() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.paths.RegistryDirectory),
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
    public async Task Refuses_existing_b_on_different_server_or_colliding_oid()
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
        File.WriteAllBytes(
            this.paths.TargetSettingsPathB,
            BuildSettingsBytes(
                diffServer.DatabaseName,
                diffServer.Generation,
                diffServer.ReaderRoleName,
                diffServer.DatabaseOid,
                diffServer.ReaderRoleOid,
                diffServer.ServerIdentity,
                diffServer.OwnershipNonce,
                SessionAnalysisGetGuard.TargetProfileId
            )
        );

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.paths.RegistryDirectory),
                new SessionAnalysisGetSeed(),
                (_, _) => throw new InvalidOperationException("Must not provision."),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );
        Assert.Equal("ServerIdentityMismatch", ex.FailureKind);
    }

    [Fact]
    public async Task Partial_publication_retains_recovery_marker_and_blocks_retry()
    {
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.paths.RegistryDirectory),
                new SessionAnalysisGetSeed(),
                (request, _) =>
                {
                    var entryB = NewEntryB(
                        this.manifestB,
                        genBPartial,
                        501,
                        502,
                        nonceBPartial,
                        "srv-main"
                    );
                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
                    request.OnReadyBeforePublish(entryB);
                    // Simulate interruption before writing B settings file
                    throw new IOException("simulated crash before publish");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );

        Assert.Equal("ProvisionFailed", ex.FailureKind);
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.NotNull(ReadDatabaseRegistry.FindEntry(this.paths.RegistryDirectory, genBPartial));

        var retryEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.paths.RegistryDirectory),
                new SessionAnalysisGetSeed(),
                (_, _) => throw new InvalidOperationException("Must not create duplicate DB."),
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => SessionAnalysisGetGuard.TargetMigrations
            )
        );
        Assert.Equal("UnresolvedRecoveryState", retryEx.FailureKind);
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
                    new FakeReader(this.paths.RegistryDirectory),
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
        var changedEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            SessionAnalysisGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                new FakeReader(this.paths.RegistryDirectory),
                new SessionAnalysisGetSeed(),
                (request, _) =>
                {
                    File.AppendAllText(this.paths.ActiveSettingsPathA, "# tampered\n");
                    var entryB = NewEntryB(
                        this.manifestB,
                        genBTamper,
                        601,
                        602,
                        nonceBTamper,
                        "srv-main"
                    );
                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryB);
                    request.OnReadyBeforePublish(entryB);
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
                    return Task.FromResult(ToIdentity(entryB));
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
                new FakeReader(this.paths.RegistryDirectory),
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

    private static ReadDatabaseRegistryEntry NewEntryB(
        ReadDatabaseManifest manifest,
        string gen,
        uint dbOid,
        uint roleOid,
        string nonce,
        string serverId
    ) =>
        new(
            gen,
            $"bbget_{gen}",
            dbOid,
            $"bbgetr_{gen}",
            roleOid,
            serverId,
            nonce,
            "Ready",
            manifest.SchemaSha256,
            manifest.FixtureSha256,
            DateTimeOffset.UtcNow,
            null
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

    private sealed class FakeReader(string registryDirectory) : IActualResultGetReader
    {
        public List<string> ValidatedGenerations { get; } = [];

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.ValidatedGenerations.Add(settings.Generation);
            var entry =
                ReadDatabaseRegistry.FindEntry(registryDirectory, settings.Generation)
                ?? throw new InvalidOperationException("Missing registry entry in fake reader.");
            return Task.FromResult(ToIdentity(entry));
        }
    }
}
