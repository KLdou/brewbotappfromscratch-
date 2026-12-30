using BrewBotApp.TestSupport.Postgres;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class OwnedDatabaseRegistryTests
{
    [Fact]
    public void Save_replaces_record_atomically_while_ReadEntries_holds_file_open()
    {
        using var tempDir = new TempRegistryDirectory();
        var initial = CreateRecord(stage: OwnedDatabaseStages.IntentSaved, databaseOid: null);
        var updated = initial with { Stage = OwnedDatabaseStages.Ready, DatabaseOid = 42L };

        OwnedDatabaseRegistry.Save(initial, tempDir.Path);
        Exception? saveException = null;
        var savedDuringRead = false;

        var entriesDuringRead = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            openedPath =>
            {
                Assert.Equal(
                    OwnedDatabaseRegistry.GetRecordPath(
                        initial.RunnerRunId,
                        initial.LeaseId,
                        tempDir.Path
                    ),
                    openedPath
                );
                try
                {
                    OwnedDatabaseRegistry.Save(updated, tempDir.Path);
                    savedDuringRead = true;
                }
                catch (Exception ex)
                {
                    saveException = ex;
                }
            }
        );

        Assert.Null(saveException);
        Assert.True(savedDuringRead);
        var snapshotEntry = Assert.Single(entriesDuringRead);
        Assert.Null(snapshotEntry.ErrorCode);
        Assert.Equal(OwnedDatabaseStages.IntentSaved, snapshotEntry.Record!.Stage);
        Assert.Null(snapshotEntry.Record.DatabaseOid);

        var entriesAfterRead = OwnedDatabaseRegistry.ReadEntries(tempDir.Path);
        var latestEntry = Assert.Single(entriesAfterRead);
        Assert.Null(latestEntry.ErrorCode);
        Assert.Equal(OwnedDatabaseStages.Ready, latestEntry.Record!.Stage);
        Assert.Equal(42L, latestEntry.Record.DatabaseOid);
    }

    [Fact]
    public void In_place_write_is_rejected_while_ReadEntries_holds_file_open()
    {
        using var tempDir = new TempRegistryDirectory();
        var record = CreateRecord(stage: OwnedDatabaseStages.IntentSaved, databaseOid: null);
        OwnedDatabaseRegistry.Save(record, tempDir.Path);

        var inPlaceWriteBlocked = false;
        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            openedPath =>
            {
                Assert.Throws<IOException>(() =>
                {
                    using var writer = new FileStream(
                        openedPath,
                        FileMode.Open,
                        FileAccess.Write,
                        FileShare.ReadWrite
                    );
                });
                inPlaceWriteBlocked = true;
            }
        );

        Assert.True(inPlaceWriteBlocked);
        var entry = Assert.Single(entries);
        Assert.Null(entry.ErrorCode);
        Assert.Equal(record.LeaseId, entry.Record!.LeaseId);
    }

    [Fact]
    public void ReadEntries_fails_closed_for_invalid_json_null_json_and_unreadable_file()
    {
        using var tempDir = new TempRegistryDirectory();
        var invalidPath = Path.Combine(tempDir.Path, "01-invalid.json");
        var nullPath = Path.Combine(tempDir.Path, "02-null.json");
        var lockedPath = Path.Combine(tempDir.Path, "03-locked.json");

        File.WriteAllText(invalidPath, "{not-valid-json");
        File.WriteAllText(nullPath, "null");
        File.WriteAllText(lockedPath, "{}");

        using (
            var exclusive = new FileStream(
                lockedPath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None
            )
        )
        {
            var entries = OwnedDatabaseRegistry.ReadEntries(tempDir.Path);
            Assert.Equal(3, entries.Count);

            var invalidEntry = Assert.Single(entries, e => e.SourcePath == invalidPath);
            Assert.Null(invalidEntry.Record);
            Assert.Equal("RegistryInvalidJson", invalidEntry.ErrorCode);

            var nullEntry = Assert.Single(entries, e => e.SourcePath == nullPath);
            Assert.Null(nullEntry.Record);
            Assert.Equal("RegistryJsonNull", nullEntry.ErrorCode);

            var lockedEntry = Assert.Single(entries, e => e.SourcePath == lockedPath);
            Assert.Null(lockedEntry.Record);
            Assert.Equal("RegistryEntryUnreadable", lockedEntry.ErrorCode);
        }
    }

    [Fact]
    public void ReadEntries_returns_empty_for_missing_directory()
    {
        var missingPath = Path.Combine(
            Path.GetTempPath(),
            $"brewbot-reg-missing-{Guid.NewGuid():N}"
        );
        Assert.Empty(OwnedDatabaseRegistry.ReadEntries(missingPath));
    }

    [Fact]
    public void ReadEntries_and_LoadAll_skip_entry_genuinely_removed_between_enumeration_and_open()
    {
        using var tempDir = new TempRegistryDirectory();
        var kept = CreateRecord(stage: OwnedDatabaseStages.Ready, databaseOid: 11L) with
        {
            LeaseId = "lease-kept",
        };
        var removed = CreateRecord(stage: OwnedDatabaseStages.RoleCommitted, databaseOid: null) with
        {
            LeaseId = "lease-removed",
        };
        OwnedDatabaseRegistry.Save(kept, tempDir.Path);
        OwnedDatabaseRegistry.Save(removed, tempDir.Path);
        var removedPath = OwnedDatabaseRegistry.GetRecordPath(
            removed.RunnerRunId,
            removed.LeaseId,
            tempDir.Path
        );
        var deletedDuringScan = false;

        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            onStreamOpened: null,
            beforeOpen: path =>
            {
                if (path == removedPath)
                {
                    OwnedDatabaseRegistry.Delete(removed, tempDir.Path);
                    deletedDuringScan = true;
                }
            }
        );

        Assert.True(deletedDuringScan);
        var keptEntry = Assert.Single(entries);
        Assert.Null(keptEntry.ErrorCode);
        Assert.Equal(kept.LeaseId, keptEntry.Record!.LeaseId);

        // Repeat through LoadAll to prove it also skips genuinely removed entries.
        OwnedDatabaseRegistry.Save(removed, tempDir.Path);
        var loaded = OwnedDatabaseRegistry.LoadAll(
            tempDir.Path,
            beforeOpen: path =>
            {
                if (path == removedPath)
                {
                    OwnedDatabaseRegistry.Delete(removed, tempDir.Path);
                }
            }
        );
        var loadedRecord = Assert.Single(loaded);
        Assert.Equal(kept.LeaseId, loadedRecord.LeaseId);
    }

    [Fact]
    public void ReadEntries_fails_closed_when_FileNotFound_path_is_still_listed_by_fresh_enumeration()
    {
        using var tempDir = new TempRegistryDirectory();
        var record = CreateRecord(stage: OwnedDatabaseStages.Ready, databaseOid: 21L);
        OwnedDatabaseRegistry.Save(record, tempDir.Path);
        var recordPath = OwnedDatabaseRegistry.GetRecordPath(
            record.RunnerRunId,
            record.LeaseId,
            tempDir.Path
        );

        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            onStreamOpened: null,
            openStream: path => throw new FileNotFoundException("Still listed.", path)
        );

        var entry = Assert.Single(entries);
        Assert.Equal(recordPath, entry.SourcePath);
        Assert.Null(entry.Record);
        Assert.Equal("RegistryEntryUnreadable", entry.ErrorCode);

        Assert.Throws<InvalidOperationException>(() =>
            OwnedDatabaseRegistry.LoadAll(
                tempDir.Path,
                openStream: path => throw new FileNotFoundException("Still listed.", path)
            )
        );
    }

    [Fact]
    public void ReadEntries_fails_closed_when_fresh_enumeration_fails_after_FileNotFound()
    {
        using var tempDir = new TempRegistryDirectory();
        var record = CreateRecord(stage: OwnedDatabaseStages.Ready, databaseOid: 22L);
        OwnedDatabaseRegistry.Save(record, tempDir.Path);
        var recordPath = OwnedDatabaseRegistry.GetRecordPath(
            record.RunnerRunId,
            record.LeaseId,
            tempDir.Path
        );
        var enumerateCalls = 0;

        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            onStreamOpened: null,
            openStream: path => throw new FileNotFoundException("Removed?", path),
            enumerateFiles: dir =>
            {
                enumerateCalls++;
                if (enumerateCalls == 1)
                {
                    return [recordPath];
                }
                throw new IOException("Re-enumeration failed.");
            }
        );

        Assert.Equal(2, enumerateCalls);
        var entry = Assert.Single(entries);
        Assert.Equal(recordPath, entry.SourcePath);
        Assert.Null(entry.Record);
        Assert.Equal("RegistryEntryUnreadable", entry.ErrorCode);
    }

    [Fact]
    public void ReadEntries_skips_removed_sibling_while_still_failing_closed_for_corrupt_and_locked_siblings()
    {
        using var tempDir = new TempRegistryDirectory();
        var removed = CreateRecord(stage: OwnedDatabaseStages.RoleCommitted, databaseOid: null) with
        {
            LeaseId = "00-removed",
        };
        OwnedDatabaseRegistry.Save(removed, tempDir.Path);
        var removedPath = OwnedDatabaseRegistry.GetRecordPath(
            removed.RunnerRunId,
            removed.LeaseId,
            tempDir.Path
        );
        var invalidPath = Path.Combine(tempDir.Path, "01-invalid.json");
        var lockedPath = Path.Combine(tempDir.Path, "02-locked.json");
        File.WriteAllText(invalidPath, "{bad-json");
        File.WriteAllText(lockedPath, "{}");

        using var exclusive = new FileStream(
            lockedPath,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None
        );

        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            onStreamOpened: null,
            beforeOpen: path =>
            {
                if (path == removedPath)
                {
                    OwnedDatabaseRegistry.Delete(removed, tempDir.Path);
                }
            }
        );

        Assert.Equal(2, entries.Count);
        Assert.DoesNotContain(entries, e => e.SourcePath == removedPath);
        var invalidEntry = Assert.Single(entries, e => e.SourcePath == invalidPath);
        Assert.Equal("RegistryInvalidJson", invalidEntry.ErrorCode);
        var lockedEntry = Assert.Single(entries, e => e.SourcePath == lockedPath);
        Assert.Equal("RegistryEntryUnreadable", lockedEntry.ErrorCode);
    }

    [Fact]
    public void ReadEntries_fails_closed_for_non_FileNotFound_IOException_even_if_file_is_absent_on_rescan()
    {
        using var tempDir = new TempRegistryDirectory();
        var record = CreateRecord(stage: OwnedDatabaseStages.Ready, databaseOid: 23L);
        OwnedDatabaseRegistry.Save(record, tempDir.Path);
        var recordPath = OwnedDatabaseRegistry.GetRecordPath(
            record.RunnerRunId,
            record.LeaseId,
            tempDir.Path
        );
        var enumerateCalls = 0;

        var entries = OwnedDatabaseRegistry.ReadEntries(
            tempDir.Path,
            onStreamOpened: null,
            openStream: _ => throw new IOException("Sharing violation"),
            enumerateFiles: _ =>
            {
                enumerateCalls++;
                return enumerateCalls == 1 ? [recordPath] : [];
            }
        );

        Assert.Equal(1, enumerateCalls);
        var entry = Assert.Single(entries);
        Assert.Equal("RegistryEntryUnreadable", entry.ErrorCode);
    }

    private static OwnedDatabaseRecord CreateRecord(string stage, long? databaseOid) =>
        new(
            RunnerRunId: "0123456789abcdef0123456789abcdef",
            LeaseId: "lease-001",
            DatabaseName: "bb_test_db",
            RoleName: "bb_test_role",
            DatabaseOid: databaseOid,
            RoleOid: 100L,
            Nonce: "nonce-123",
            ServerIdentity: "server-123",
            OwnerProcessId: Environment.ProcessId,
            OwnerProcessStartUtcTicks: 1000L,
            RunnerProcessId: Environment.ProcessId,
            RunnerProcessStartUtcTicks: 1000L,
            CreatedAtUtc: new DateTimeOffset(2026, 12, 30, 17, 0, 0, TimeSpan.Zero),
            Stage: stage
        );

    private sealed class TempRegistryDirectory : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"brewbot-reg-test-{Guid.NewGuid():N}"
            );

        public TempRegistryDirectory() => Directory.CreateDirectory(this.Path);

        public void Dispose()
        {
            if (Directory.Exists(this.Path))
            {
                Directory.Delete(this.Path, recursive: true);
            }
        }
    }
}
