using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadDatabaseRegistryTests
{
    [Fact]
    public void Ready_journal_wins_over_stale_central_record()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-registry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            var centralPath = Path.Combine(directory, "registry.json");
            var central = File.ReadAllText(centralPath)
                .Replace("\"stage\": \"Ready\"", "\"stage\": \"Seeded\"", StringComparison.Ordinal);
            File.WriteAllText(centralPath, central);

            var loaded = Assert.Single(ReadDatabaseRegistry.LoadEntries(directory));

            Assert.Equal("Ready", loaded.Stage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Missing_central_registry_still_recovers_generation_journal()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-registry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            ReadDatabaseRegistry.SaveEntry(directory, Entry("Ready"));
            File.Delete(Path.Combine(directory, "registry.json"));

            var loaded = Assert.Single(ReadDatabaseRegistry.LoadEntries(directory));

            Assert.Equal("Ready", loaded.Stage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Registry_rejects_null_and_duplicate_generations()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-registry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "registry.json"), "null");
            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.LoadEntries(directory)
            );
            File.WriteAllText(
                Path.Combine(directory, "registry.json"),
                JsonSerializer.Serialize(new[] { Entry("Ready"), Entry("Seeded") })
            );
            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.LoadEntries(directory)
            );
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Failed")]
    [InlineData("CleanedUp")]
    public void Save_rejects_ready_downgrade_without_changing_journal(string nextStage)
    {
        var directory = NewDirectory();
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            var journalPath = JournalPath(directory, ready);
            var originalJournal = File.ReadAllBytes(journalPath);

            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, ready with { Stage = nextStage })
            );

            Assert.Equal(originalJournal, File.ReadAllBytes(journalPath));
            Assert.Equal("Ready", Assert.Single(ReadDatabaseRegistry.LoadEntries(directory)).Stage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Save_rejects_changed_immutable_identity_without_changing_journal()
    {
        var directory = NewDirectory();
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            var journalPath = JournalPath(directory, ready);
            var originalJournal = File.ReadAllBytes(journalPath);

            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(
                    directory,
                    ready with
                    {
                        OwnershipNonce = new string('c', 48),
                    }
                )
            );
            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, ready with { DatabaseOid = 124 })
            );
            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, ready with { ReaderRoleOid = 457 })
            );

            Assert.Equal(originalJournal, File.ReadAllBytes(journalPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Save_rejects_nonready_stage_regression_but_allows_zero_oid_to_be_observed()
    {
        var directory = NewDirectory();
        try
        {
            var seeded = Entry("Seeded");
            ReadDatabaseRegistry.SaveEntry(directory, seeded);
            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, seeded with { Stage = "RoleCommitted" })
            );

            var intent = Entry("IntentSaved") with { DatabaseOid = 0, ReaderRoleOid = 0 };
            var separateDirectory = NewDirectory();
            try
            {
                ReadDatabaseRegistry.SaveEntry(separateDirectory, intent);
                var roleCommitted = intent with { Stage = "RoleCommitted", ReaderRoleOid = 456 };
                ReadDatabaseRegistry.SaveEntry(separateDirectory, roleCommitted);

                Assert.Equal(
                    roleCommitted,
                    Assert.Single(ReadDatabaseRegistry.LoadEntries(separateDirectory))
                );
            }
            finally
            {
                Directory.Delete(separateDirectory, recursive: true);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Save_cannot_clear_an_observed_oid_on_failure(bool clearDatabaseOid)
    {
        var directory = NewDirectory();
        try
        {
            var seeded = Entry("Seeded");
            ReadDatabaseRegistry.SaveEntry(directory, seeded);
            var failed = seeded with
            {
                Stage = "Failed",
                DatabaseOid = clearDatabaseOid ? 0 : seeded.DatabaseOid,
                ReaderRoleOid = clearDatabaseOid ? seeded.ReaderRoleOid : 0,
            };

            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, failed)
            );
            Assert.Equal(seeded, Assert.Single(ReadDatabaseRegistry.LoadEntries(directory)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Load_rejects_conflicting_central_and_journal_identity()
    {
        var directory = NewDirectory();
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            File.WriteAllText(
                Path.Combine(directory, "registry.json"),
                JsonSerializer.Serialize(
                    new[] { ready with { ServerIdentity = "different-server" } }
                )
            );

            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.LoadEntries(directory)
            );
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Corrupt_central_history_fails_before_existing_journal_is_modified()
    {
        var directory = NewDirectory();
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            var journalPath = JournalPath(directory, ready);
            var originalJournal = File.ReadAllBytes(journalPath);
            File.WriteAllText(Path.Combine(directory, "registry.json"), "{");

            Assert.Throws<InvalidOperationException>(() =>
                ReadDatabaseRegistry.SaveEntry(directory, ready with { Stage = "Failed" })
            );

            Assert.Equal(originalJournal, File.ReadAllBytes(journalPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Verified_early_absence_can_be_recorded_as_cleaned_up_without_oids()
    {
        var directory = NewDirectory();
        try
        {
            var intent = Entry("IntentSaved") with { DatabaseOid = 0, ReaderRoleOid = 0 };
            ReadDatabaseRegistry.SaveEntry(directory, intent);
            var cleaned = intent with
            {
                Stage = "CleanedUp",
                CleanedUpAtUtc = DateTimeOffset.UtcNow,
            };

            ReadDatabaseRegistry.SaveEntry(directory, cleaned);

            Assert.Equal(cleaned, Assert.Single(ReadDatabaseRegistry.LoadEntries(directory)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Database_oid_mismatch_does_not_skip_independent_role_cleanup()
    {
        var roleCleanupCalls = 0;

        var result = await ReadCleanupCoordinator.ExecuteAsync(
            _ => Task.FromResult("database: OID mismatch; retained"),
            _ =>
            {
                roleCleanupCalls++;
                return Task.FromResult("role: dropped after identity verification");
            }
        );

        Assert.False(result.Completed);
        Assert.Equal(1, roleCleanupCalls);
        Assert.Contains("OID mismatch", result.DatabaseResult, StringComparison.Ordinal);
        Assert.Contains("role: dropped", result.RoleResult, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_cleanup_exception_does_not_skip_role_cleanup()
    {
        var roleCleanupCalls = 0;

        var result = await ReadCleanupCoordinator.ExecuteAsync(
            _ => throw new InvalidOperationException("fake boundary failure"),
            _ =>
            {
                roleCleanupCalls++;
                return Task.FromResult("role: absent");
            }
        );

        Assert.False(result.Completed);
        Assert.Equal(1, roleCleanupCalls);
        Assert.Contains("cleanup failed", result.DatabaseResult, StringComparison.Ordinal);
        Assert.Equal("role: absent", result.RoleResult);
    }

    [Fact]
    public async Task Ready_journal_is_retained_when_settings_publication_fails()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-registry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var ready = Entry("Ready");
            ReadDatabaseRegistry.SaveEntry(directory, ready);
            var databaseCleanupCalls = 0;
            var roleCleanupCalls = 0;

            await Assert.ThrowsAsync<IOException>(() =>
                Task.FromException(new IOException("fake settings publication failure"))
            );
            var result = await ReadCleanupCoordinator.HandleProvisioningFailureAsync(
                ready,
                () =>
                {
                    databaseCleanupCalls++;
                    roleCleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(true, "database: dropped", "role: dropped")
                    );
                }
            );

            Assert.False(result.Completed);
            Assert.Contains("Ready", result.DatabaseResult, StringComparison.Ordinal);
            Assert.Contains("Ready", result.RoleResult, StringComparison.Ordinal);
            Assert.Equal(0, databaseCleanupCalls);
            Assert.Equal(0, roleCleanupCalls);
            Assert.Equal("Ready", Assert.Single(ReadDatabaseRegistry.LoadEntries(directory)).Stage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Cleanup_identity_decision_distinguishes_absent_from_existing_unmarked_resource()
    {
        var absent = ReadCleanupCoordinator.EvaluateIdentity(
            new ReadOwnedResourceIdentity(false, 0, null),
            123,
            "expected-marker"
        );
        var unmarked = ReadCleanupCoordinator.EvaluateIdentity(
            new ReadOwnedResourceIdentity(true, 123, null),
            123,
            "expected-marker"
        );
        var owned = ReadCleanupCoordinator.EvaluateIdentity(
            new ReadOwnedResourceIdentity(true, 123, "expected-marker"),
            123,
            "expected-marker"
        );

        Assert.True(absent.IsAbsent);
        Assert.False(absent.IsOwned);
        Assert.False(unmarked.IsAbsent);
        Assert.False(unmarked.IsOwned);
        Assert.False(owned.IsAbsent);
        Assert.True(owned.IsOwned);
    }

    private static ReadDatabaseRegistryEntry Entry(string stage) =>
        new(
            "0123456789abcdef0123456789abcdef",
            "bbget_0123456789abcdef0123456789abcdef",
            123,
            "bbgetr_0123456789abcdef0123456789abcdef",
            456,
            "987654321",
            "0123456789abcdef0123456789abcdef0123456789abcdef",
            stage,
            new string('a', 64),
            new string('b', 64),
            DateTimeOffset.Parse("2026-10-11T00:00:00Z")
        );

    private static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"read-registry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string JournalPath(string directory, ReadDatabaseRegistryEntry entry) =>
        Path.Combine(directory, $"{entry.Generation}.stage.json");
}
