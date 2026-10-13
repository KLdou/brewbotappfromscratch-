using System.Security.Cryptography;
using System.Text.Json;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class EquipmentFixtureMetadataStore : IEquipmentFixtureMetadataStore
{
    public async Task<EquipmentFixtureValidatedRecovery> ReadValidatedRecoveryAsync(
        string registryDirectory,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceDirectory);

        if (!Directory.Exists(registryDirectory))
        {
            throw new DirectoryNotFoundException(
                $"Registry directory '{registryDirectory}' was not found."
            );
        }
        if (!Directory.Exists(evidenceDirectory))
        {
            throw new InvalidOperationException(
                $"Evidence directory '{evidenceDirectory}' was not found."
            );
        }

        // 1. Locate marker
        var markerFiles = Directory.GetFiles(registryDirectory, "*.equipment-recovery.marker");
        if (markerFiles.Length != 1)
        {
            throw new InvalidOperationException(
                $"Expected exactly 1 recovery marker in '{registryDirectory}', but found {markerFiles.Length}."
            );
        }

        var markerPath = markerFiles[0];
        var markerBytes = await File.ReadAllBytesAsync(markerPath, cancellationToken);
        var marker = JsonSerializer.Deserialize<EquipmentFixtureRecoveryRecord>(
            markerBytes,
            jsonOptions
        );
        if (marker is null)
        {
            throw new InvalidOperationException("Recovery marker contains invalid JSON.");
        }

        EquipmentFixtureUpdateGuard.ValidateTargetIdentity(
            marker.DatabaseName,
            marker.Generation,
            marker.ReaderRoleName
        );
        if (
            marker.PreviousFixtureSha256 != EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256
            || marker.NewFixtureSha256 != EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256
            || !marker.OriginalReaderCanLogin
            || marker.CompletedAtUtc is not null
        )
        {
            throw new InvalidOperationException(
                "Recovery marker does not describe the authorized unfinished transition."
            );
        }

        var validStages = new HashSet<string>(StringComparer.Ordinal)
        {
            "BeforeLoginGate",
            "DbCommitted",
            "MetadataPrepared",
        };
        if (!validStages.Contains(marker.Stage))
        {
            throw new InvalidOperationException($"Unknown recovery marker stage '{marker.Stage}'.");
        }

        if (
            string.IsNullOrWhiteSpace(marker.EvidenceDirectory)
            || !Directory.Exists(marker.EvidenceDirectory)
        )
        {
            throw new InvalidOperationException("Recovery marker evidence directory is missing.");
        }

        var markerEvidenceFullPath = Path.GetFullPath(marker.EvidenceDirectory).TrimEnd('\\', '/');
        var expectedEvidenceFullPath = Path.GetFullPath(evidenceDirectory).TrimEnd('\\', '/');
        if (
            !string.Equals(
                markerEvidenceFullPath,
                expectedEvidenceFullPath,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Recovery marker evidence directory reference mismatch."
            );
        }

        // 2. Validate preimages
        var preimagesDir = Path.Combine(evidenceDirectory, "preimages");
        if (!Directory.Exists(preimagesDir))
        {
            throw new InvalidOperationException("Preimages directory is missing in evidence.");
        }

        var stagePreimagePath = Path.Combine(
            preimagesDir,
            $"{marker.Generation}.stage.preimage.json"
        );
        var registryPreimagePath = Path.Combine(preimagesDir, "registry.preimage.json");
        var predecessorManifestPath = Path.Combine(preimagesDir, "previous.manifest.json");

        if (!File.Exists(stagePreimagePath))
        {
            throw new InvalidOperationException("Saved stage preimage is missing.");
        }
        var stagePreimageBytes = await File.ReadAllBytesAsync(stagePreimagePath, cancellationToken);
        if (
            !string.Equals(
                ComputeSha256(stagePreimageBytes),
                marker.StagePreimageHash,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException("Saved stage preimage hash mismatch.");
        }

        if (!File.Exists(registryPreimagePath))
        {
            throw new InvalidOperationException("Saved registry preimage is missing.");
        }
        var registryPreimageBytes = await File.ReadAllBytesAsync(
            registryPreimagePath,
            cancellationToken
        );
        if (
            !string.Equals(
                ComputeSha256(registryPreimageBytes),
                marker.RegistryPreimageHash,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException("Saved registry preimage hash mismatch.");
        }

        if (!File.Exists(predecessorManifestPath))
        {
            throw new InvalidOperationException("Saved predecessor manifest is missing.");
        }
        var predecessorManifestBytes = await File.ReadAllBytesAsync(
            predecessorManifestPath,
            cancellationToken
        );
        const string pinnedPredecessorSha =
            "84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a";
        if (
            !string.Equals(
                ComputeSha256(predecessorManifestBytes),
                pinnedPredecessorSha,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Saved predecessor manifest hash does not match pinned historical hash."
            );
        }

        var trackedPredecessorPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "equipment-fixtures.predecessor.manifest.json"
        );
        if (File.Exists(trackedPredecessorPath))
        {
            var trackedPredecessorBytes = await File.ReadAllBytesAsync(
                trackedPredecessorPath,
                cancellationToken
            );
            if (!predecessorManifestBytes.SequenceEqual(trackedPredecessorBytes))
            {
                throw new InvalidOperationException(
                    "Saved predecessor manifest bytes do not match tracked predecessor manifest."
                );
            }
        }

        // 3. Deserialize preimages
        var savedStageEntry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            stagePreimageBytes,
            jsonOptions
        );
        var savedRegistryEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            registryPreimageBytes,
            jsonOptions
        );
        if (savedStageEntry is null || savedRegistryEntries is null)
        {
            throw new InvalidOperationException("Saved preimages contain invalid JSON.");
        }

        var matchingSavedEntries = savedRegistryEntries
            .Where(e => string.Equals(e.Generation, marker.Generation, StringComparison.Ordinal))
            .ToList();
        if (matchingSavedEntries.Count != 1)
        {
            throw new InvalidOperationException(
                $"Saved central registry must contain exactly 1 entry for generation '{marker.Generation}', but found {matchingSavedEntries.Count}."
            );
        }
        var savedTargetEntry = matchingSavedEntries[0];

        if (
            savedStageEntry != savedTargetEntry
            || savedStageEntry.FixtureSha256
                != EquipmentFixtureUpdateGuard.PinnedBaselineFixtureSha256
            || savedStageEntry.SchemaSha256 != EquipmentFixtureUpdateGuard.PinnedSchemaSha256
            || marker.Generation != savedStageEntry.Generation
            || marker.DatabaseName != savedStageEntry.DatabaseName
            || marker.DatabaseOid != savedStageEntry.DatabaseOid
            || marker.ReaderRoleName != savedStageEntry.ReaderRoleName
            || marker.ReaderRoleOid != savedStageEntry.ReaderRoleOid
            || marker.ServerIdentity != savedStageEntry.ServerIdentity
            || marker.OwnershipNonce != savedStageEntry.OwnershipNonce
        )
        {
            throw new InvalidOperationException(
                "Recovery marker and saved baseline identity disagree."
            );
        }

        EnsureSameIdentity(
            savedStageEntry,
            savedTargetEntry,
            "Saved preimage",
            marker.NewFixtureSha256
        );

        // 4. Validate postimages if MetadataPrepared
        byte[]? stagePostimageBytes = null;
        byte[]? registryPostimageBytes = null;
        if (string.Equals(marker.Stage, "MetadataPrepared", StringComparison.Ordinal))
        {
            var stagePostimagePath = Path.Combine(
                evidenceDirectory,
                $"{marker.Generation}.stage.updated.json"
            );
            var registryPostimagePath = Path.Combine(evidenceDirectory, "registry.updated.json");

            if (!File.Exists(stagePostimagePath))
            {
                throw new InvalidOperationException("Saved stage postimage is missing.");
            }
            stagePostimageBytes = await File.ReadAllBytesAsync(
                stagePostimagePath,
                cancellationToken
            );
            if (
                !string.Equals(
                    ComputeSha256(stagePostimageBytes),
                    marker.StagePostimageHash,
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidOperationException("Saved stage postimage hash mismatch.");
            }

            if (!File.Exists(registryPostimagePath))
            {
                throw new InvalidOperationException("Saved registry postimage is missing.");
            }
            registryPostimageBytes = await File.ReadAllBytesAsync(
                registryPostimagePath,
                cancellationToken
            );
            if (
                !string.Equals(
                    ComputeSha256(registryPostimageBytes),
                    marker.RegistryPostimageHash,
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidOperationException("Saved registry postimage hash mismatch.");
            }

            var postimageStageEntry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                stagePostimageBytes,
                jsonOptions
            );
            var postimageRegistryEntries = JsonSerializer.Deserialize<
                List<ReadDatabaseRegistryEntry>
            >(registryPostimageBytes, jsonOptions);
            if (postimageStageEntry is null || postimageRegistryEntries is null)
            {
                throw new InvalidOperationException("Saved postimages contain invalid JSON.");
            }

            if (
                postimageStageEntry
                != (savedStageEntry with { FixtureSha256 = marker.NewFixtureSha256 })
            )
            {
                throw new InvalidOperationException(
                    "Stage postimage modifies immutable fields other than FixtureSha256."
                );
            }

            if (postimageRegistryEntries.Count != savedRegistryEntries.Count)
            {
                throw new InvalidOperationException(
                    "Registry postimage entry count differs from saved preimage."
                );
            }

            for (var i = 0; i < savedRegistryEntries.Count; i++)
            {
                var saved = savedRegistryEntries[i];
                var post = postimageRegistryEntries[i];
                if (string.Equals(saved.Generation, marker.Generation, StringComparison.Ordinal))
                {
                    if (post != (saved with { FixtureSha256 = marker.NewFixtureSha256 }))
                    {
                        throw new InvalidOperationException(
                            "Target registry postimage entry modifies immutable fields other than FixtureSha256."
                        );
                    }
                }
                else
                {
                    if (post != saved)
                    {
                        throw new InvalidOperationException(
                            $"Unrelated registry postimage entry for '{saved.Generation}' differs from saved preimage."
                        );
                    }
                }
            }
        }

        // 5. Validate live files on disk
        var stagePath = Path.Combine(registryDirectory, $"{marker.Generation}.stage.json");
        var registryPath = Path.Combine(registryDirectory, "registry.json");

        if (!File.Exists(stagePath) || !File.Exists(registryPath))
        {
            throw new InvalidOperationException("Live stage journal or registry file is missing.");
        }

        var liveStageBytes = await File.ReadAllBytesAsync(stagePath, cancellationToken);
        var liveRegistryBytes = await File.ReadAllBytesAsync(registryPath, cancellationToken);

        var stageMatchesPreimage = liveStageBytes.SequenceEqual(stagePreimageBytes);
        var stageMatchesPostimage =
            stagePostimageBytes is not null && liveStageBytes.SequenceEqual(stagePostimageBytes);

        if (!stageMatchesPreimage && !stageMatchesPostimage)
        {
            throw new InvalidOperationException(
                "Live stage journal bytes do not match exact saved preimage or postimage bytes."
            );
        }

        var registryMatchesPreimage = liveRegistryBytes.SequenceEqual(registryPreimageBytes);
        var registryMatchesPostimage =
            registryPostimageBytes is not null
            && liveRegistryBytes.SequenceEqual(registryPostimageBytes);

        if (!registryMatchesPreimage && !registryMatchesPostimage)
        {
            throw new InvalidOperationException(
                "Live registry bytes do not match exact saved preimage or postimage bytes."
            );
        }

        if (stageMatchesPreimage && registryMatchesPostimage)
        {
            throw new InvalidOperationException(
                "Unexpected metadata state: central registry is updated while stage journal is not."
            );
        }

        var liveStageEntry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            liveStageBytes,
            jsonOptions
        );
        var liveRegistryEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            liveRegistryBytes,
            jsonOptions
        );
        if (liveStageEntry is null || liveRegistryEntries is null)
        {
            throw new InvalidOperationException("Live metadata contains invalid JSON.");
        }

        var liveMatchingEntries = liveRegistryEntries
            .Where(e => string.Equals(e.Generation, marker.Generation, StringComparison.Ordinal))
            .ToList();
        if (liveMatchingEntries.Count != 1)
        {
            throw new InvalidOperationException(
                $"Live central registry must contain exactly 1 entry for generation '{marker.Generation}', but found {liveMatchingEntries.Count}."
            );
        }
        var liveTargetEntry = liveMatchingEntries[0];

        return new EquipmentFixtureValidatedRecovery(
            marker,
            savedStageEntry,
            liveStageEntry,
            liveTargetEntry
        );
    }

    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task TransitionAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry currentEntry,
        string newFixtureSha256,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryDirectory);
        ArgumentNullException.ThrowIfNull(currentEntry);
        ArgumentException.ThrowIfNullOrWhiteSpace(newFixtureSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceDirectory);

        if (
            !string.Equals(
                newFixtureSha256,
                EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Target fixture SHA256 '{newFixtureSha256}' does not match authorized target hash '{EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256}'."
            );
        }

        var stagePath = Path.Combine(registryDirectory, $"{currentEntry.Generation}.stage.json");
        var registryPath = Path.Combine(registryDirectory, "registry.json");
        var markerPath = Path.Combine(
            registryDirectory,
            $"{currentEntry.Generation}.equipment-recovery.marker"
        );

        if (!File.Exists(stagePath))
        {
            throw new FileNotFoundException(
                $"Generation stage journal was not found at '{stagePath}'."
            );
        }

        if (!File.Exists(registryPath))
        {
            throw new FileNotFoundException(
                $"Central registry file was not found at '{registryPath}'."
            );
        }

        if (File.Exists(markerPath))
        {
            var existingMarkerBytes = await File.ReadAllBytesAsync(markerPath, cancellationToken);
            var existingMarker = JsonSerializer.Deserialize<EquipmentFixtureRecoveryRecord>(
                existingMarkerBytes,
                jsonOptions
            );
            if (
                existingMarker is not null
                && !string.IsNullOrWhiteSpace(existingMarker.EvidenceDirectory)
            )
            {
                var existingMarkerEvidencePath = Path.GetFullPath(existingMarker.EvidenceDirectory)
                    .TrimEnd('\\', '/');
                var expectedEvidencePath = Path.GetFullPath(evidenceDirectory).TrimEnd('\\', '/');
                if (
                    !string.Equals(
                        existingMarkerEvidencePath,
                        expectedEvidencePath,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    throw new InvalidOperationException(
                        "Recovery marker evidence directory reference mismatch."
                    );
                }
            }
        }

        // 1. Capture and validate preimages
        var stagePreimage = await File.ReadAllTextAsync(stagePath, cancellationToken);
        var existingStageEntry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
            stagePreimage,
            jsonOptions
        );
        if (existingStageEntry is null)
        {
            throw new InvalidOperationException(
                $"Stage file '{stagePath}' contains null or invalid JSON."
            );
        }

        var registryPreimage = await File.ReadAllTextAsync(registryPath, cancellationToken);
        var existingEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            registryPreimage,
            jsonOptions
        );
        if (existingEntries is null)
        {
            throw new InvalidOperationException(
                $"Registry file '{registryPath}' contains null or invalid JSON."
            );
        }

        var matchingEntries = existingEntries
            .Where(e =>
                string.Equals(e.Generation, currentEntry.Generation, StringComparison.Ordinal)
            )
            .ToList();
        if (matchingEntries.Count != 1)
        {
            throw new InvalidOperationException(
                $"Central registry '{registryPath}' must contain exactly 1 entry for generation '{currentEntry.Generation}', but found {matchingEntries.Count}."
            );
        }

        var existingRegistryEntry = matchingEntries[0];
        var targetIdx = existingEntries.IndexOf(existingRegistryEntry);

        // 2. Strict identity verification on all fields BEFORE any fast path or replacement
        EnsureSameIdentity(existingStageEntry, currentEntry, "Stage journal", newFixtureSha256);
        EnsureSameIdentity(
            existingRegistryEntry,
            currentEntry,
            "Central registry",
            newFixtureSha256
        );

        // Check if already transitioned (idempotent retry)
        var stageIsNew = string.Equals(
            existingStageEntry.FixtureSha256,
            newFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var registryIsNew = string.Equals(
            existingRegistryEntry.FixtureSha256,
            newFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );

        if (stageIsNew && registryIsNew)
        {
            Directory.CreateDirectory(evidenceDirectory);
            var fastStageUpdated = Path.Combine(
                evidenceDirectory,
                $"{currentEntry.Generation}.stage.updated.json"
            );
            var fastRegistryUpdated = Path.Combine(evidenceDirectory, "registry.updated.json");
            SafeWriteArchive(fastStageUpdated, System.Text.Encoding.UTF8.GetBytes(stagePreimage));
            SafeWriteArchive(
                fastRegistryUpdated,
                System.Text.Encoding.UTF8.GetBytes(registryPreimage)
            );
            return;
        }

        // 3. Persist immutable preimages into evidence directory before modification
        var preimagesDir = Path.Combine(evidenceDirectory, "preimages");
        Directory.CreateDirectory(preimagesDir);

        var stagePreimageEvidence = Path.Combine(
            preimagesDir,
            $"{currentEntry.Generation}.stage.preimage.json"
        );
        var registryPreimageEvidence = Path.Combine(preimagesDir, "registry.preimage.json");
        var predecessorManifestEvidence = Path.Combine(preimagesDir, "previous.manifest.json");

        var trackedPredecessorFile = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "equipment-fixtures.predecessor.manifest.json"
        );
        var trackedPredecessorBytes = await File.ReadAllBytesAsync(
            trackedPredecessorFile,
            cancellationToken
        );

        var stagePreimageBytes = System.Text.Encoding.UTF8.GetBytes(stagePreimage);
        var registryPreimageBytes = System.Text.Encoding.UTF8.GetBytes(registryPreimage);

        SafeWriteArchive(stagePreimageEvidence, stagePreimageBytes);
        SafeWriteArchive(registryPreimageEvidence, registryPreimageBytes);
        SafeWriteArchive(predecessorManifestEvidence, trackedPredecessorBytes);

        var stagePreimageHash = ComputeSha256(stagePreimageBytes);
        var registryPreimageHash = ComputeSha256(registryPreimageBytes);

        // 4. Prepare updated entries and successor snapshots
        var updatedStageEntry = existingStageEntry with
        {
            FixtureSha256 = newFixtureSha256,
        };
        var updatedStageBytes = JsonSerializer.SerializeToUtf8Bytes(updatedStageEntry, jsonOptions);

        var updatedEntries = new List<ReadDatabaseRegistryEntry>(existingEntries);
        updatedEntries[targetIdx] = existingRegistryEntry with { FixtureSha256 = newFixtureSha256 };
        var updatedRegistryBytes = JsonSerializer.SerializeToUtf8Bytes(updatedEntries, jsonOptions);

        // 5. Save successor snapshots BEFORE any replacement can take place
        var stagePostimageEvidence = Path.Combine(
            evidenceDirectory,
            $"{currentEntry.Generation}.stage.updated.json"
        );
        var registryPostimageEvidence = Path.Combine(evidenceDirectory, "registry.updated.json");

        SafeWriteArchive(stagePostimageEvidence, updatedStageBytes);
        SafeWriteArchive(registryPostimageEvidence, updatedRegistryBytes);

        var stagePostimageHash = ComputeSha256(updatedStageBytes);
        var registryPostimageHash = ComputeSha256(updatedRegistryBytes);

        // 6. Atomically publish MetadataPrepared marker with all references and hashes
        EquipmentFixtureRecoveryRecord markerRecord;
        if (File.Exists(markerPath))
        {
            var existingMarker = JsonSerializer.Deserialize<EquipmentFixtureRecoveryRecord>(
                await File.ReadAllTextAsync(markerPath, cancellationToken),
                jsonOptions
            );
            markerRecord = (
                existingMarker ?? CreateDefaultMarkerRecord(currentEntry, newFixtureSha256)
            ) with
            {
                Stage = "MetadataPrepared",
                EvidenceDirectory = evidenceDirectory,
                StagePreimageHash = stagePreimageHash,
                RegistryPreimageHash = registryPreimageHash,
                StagePostimageHash = stagePostimageHash,
                RegistryPostimageHash = registryPostimageHash,
            };
        }
        else
        {
            markerRecord = CreateDefaultMarkerRecord(currentEntry, newFixtureSha256) with
            {
                Stage = "MetadataPrepared",
                EvidenceDirectory = evidenceDirectory,
                StagePreimageHash = stagePreimageHash,
                RegistryPreimageHash = registryPreimageHash,
                StagePostimageHash = stagePostimageHash,
                RegistryPostimageHash = registryPostimageHash,
            };
        }

        var tempMarkerPath = Path.Combine(
            registryDirectory,
            $"{currentEntry.Generation}.marker.{Guid.NewGuid():N}.tmp"
        );
        await File.WriteAllBytesAsync(
            tempMarkerPath,
            JsonSerializer.SerializeToUtf8Bytes(markerRecord, jsonOptions),
            cancellationToken
        );
        if (File.Exists(markerPath))
        {
            File.Replace(tempMarkerPath, markerPath, null);
        }
        else
        {
            File.Move(tempMarkerPath, markerPath);
        }

        // 7. Compare-before-replace: ensure disk contents haven't drifted from captured preimages
        var currentStageDisk = await File.ReadAllBytesAsync(stagePath, cancellationToken);
        if (
            !string.Equals(
                ComputeSha256(currentStageDisk),
                stagePreimageHash,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Stage file '{stagePath}' was modified concurrently before atomic update."
            );
        }

        var currentRegistryDisk = await File.ReadAllBytesAsync(registryPath, cancellationToken);
        if (
            !string.Equals(
                ComputeSha256(currentRegistryDisk),
                registryPreimageHash,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Registry file '{registryPath}' was modified concurrently before atomic update."
            );
        }

        // 8. Atomically replace stage file
        var tempStagePath = Path.Combine(
            registryDirectory,
            $"{currentEntry.Generation}.stage.{Guid.NewGuid():N}.tmp"
        );
        await File.WriteAllBytesAsync(tempStagePath, updatedStageBytes, cancellationToken);
        File.Replace(tempStagePath, stagePath, null);

        // 9. Atomically replace central registry file
        var tempRegistryPath = Path.Combine(registryDirectory, $"registry.{Guid.NewGuid():N}.tmp");
        await File.WriteAllBytesAsync(tempRegistryPath, updatedRegistryBytes, cancellationToken);
        File.Replace(tempRegistryPath, registryPath, null);
    }

    public async Task<bool> RecoverInterruptedTransitionAsync(
        string registryDirectory,
        ReadDatabaseRegistryEntry currentEntry,
        string newFixtureSha256,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryDirectory);
        ArgumentNullException.ThrowIfNull(currentEntry);
        ArgumentException.ThrowIfNullOrWhiteSpace(newFixtureSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceDirectory);

        if (
            !string.Equals(
                newFixtureSha256,
                EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Target fixture SHA256 '{newFixtureSha256}' does not match authorized target hash '{EquipmentFixtureUpdateGuard.PinnedNewFixtureSha256}'."
            );
        }

        // 1. Read-only validated recovery check FIRST. Refuses with zero writes if invalid.
        var validated = await this.ReadValidatedRecoveryAsync(
            registryDirectory,
            evidenceDirectory,
            cancellationToken
        );

        var marker = validated.Marker;
        var savedStageEntry = validated.BaselineEntry;

        if (
            currentEntry.CreatedAtUtc != savedStageEntry.CreatedAtUtc
            || !string.Equals(
                currentEntry.Generation,
                savedStageEntry.Generation,
                StringComparison.Ordinal
            )
            || currentEntry.DatabaseOid != savedStageEntry.DatabaseOid
            || currentEntry.ReaderRoleOid != savedStageEntry.ReaderRoleOid
        )
        {
            throw new InvalidOperationException(
                "Caller's baseline entry does not match saved baseline."
            );
        }

        var stagePath = Path.Combine(registryDirectory, $"{marker.Generation}.stage.json");
        var registryPath = Path.Combine(registryDirectory, "registry.json");
        var markerPath = Path.Combine(
            registryDirectory,
            $"{marker.Generation}.equipment-recovery.marker"
        );

        var stagePostimagePath = Path.Combine(
            evidenceDirectory,
            $"{marker.Generation}.stage.updated.json"
        );
        var registryPostimagePath = Path.Combine(evidenceDirectory, "registry.updated.json");

        byte[] stagePostimageBytes;
        byte[] registryPostimageBytes;

        if (string.Equals(marker.Stage, "MetadataPrepared", StringComparison.Ordinal))
        {
            stagePostimageBytes = await File.ReadAllBytesAsync(
                stagePostimagePath,
                cancellationToken
            );
            registryPostimageBytes = await File.ReadAllBytesAsync(
                registryPostimagePath,
                cancellationToken
            );
        }
        else
        {
            // For pre-MetadataPrepared phases (e.g. DbCommitted), reconstruct and save postimages now
            var stagePreimagePath = Path.Combine(
                evidenceDirectory,
                "preimages",
                $"{marker.Generation}.stage.preimage.json"
            );
            var registryPreimagePath = Path.Combine(
                evidenceDirectory,
                "preimages",
                "registry.preimage.json"
            );

            var stagePreimageBytes = await File.ReadAllBytesAsync(
                stagePreimagePath,
                cancellationToken
            );
            var registryPreimageBytes = await File.ReadAllBytesAsync(
                registryPreimagePath,
                cancellationToken
            );

            var savedStage = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                stagePreimageBytes,
                jsonOptions
            )!;
            var savedRegistry = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
                registryPreimageBytes,
                jsonOptions
            )!;

            var successorStage = savedStage with { FixtureSha256 = newFixtureSha256 };
            var successorRegistry = new List<ReadDatabaseRegistryEntry>(savedRegistry);
            var idx = successorRegistry.FindIndex(e => e.Generation == marker.Generation);
            successorRegistry[idx] = successorRegistry[idx] with
            {
                FixtureSha256 = newFixtureSha256,
            };

            stagePostimageBytes = JsonSerializer.SerializeToUtf8Bytes(successorStage, jsonOptions);
            registryPostimageBytes = JsonSerializer.SerializeToUtf8Bytes(
                successorRegistry,
                jsonOptions
            );

            SafeWriteArchive(stagePostimagePath, stagePostimageBytes);
            SafeWriteArchive(registryPostimagePath, registryPostimageBytes);

            var updatedMarker = marker with
            {
                Stage = "MetadataPrepared",
                StagePostimageHash = ComputeSha256(stagePostimageBytes),
                RegistryPostimageHash = ComputeSha256(registryPostimageBytes),
            };

            var tempMarker = Path.Combine(
                registryDirectory,
                $"{marker.Generation}.marker.{Guid.NewGuid():N}.tmp"
            );
            await File.WriteAllBytesAsync(
                tempMarker,
                JsonSerializer.SerializeToUtf8Bytes(updatedMarker, jsonOptions),
                cancellationToken
            );
            File.Replace(tempMarker, markerPath, null);
        }

        var stageIsNew = string.Equals(
            validated.StageEntry.FixtureSha256,
            newFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var regIsNew = string.Equals(
            validated.RegistryEntry.FixtureSha256,
            newFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );

        if (stageIsNew && regIsNew)
        {
            return false;
        }

        if (!stageIsNew)
        {
            var tempStage = Path.Combine(
                registryDirectory,
                $"{marker.Generation}.stage.{Guid.NewGuid():N}.tmp"
            );
            await File.WriteAllBytesAsync(tempStage, stagePostimageBytes, cancellationToken);
            File.Replace(tempStage, stagePath, null);
        }

        if (!regIsNew)
        {
            var tempReg = Path.Combine(registryDirectory, $"registry.{Guid.NewGuid():N}.tmp");
            await File.WriteAllBytesAsync(tempReg, registryPostimageBytes, cancellationToken);
            File.Replace(tempReg, registryPath, null);
        }

        return true;
    }

    private static void SafeWriteArchive(string path, byte[] content)
    {
        if (File.Exists(path))
        {
            var existing = File.ReadAllBytes(path);
            if (!existing.SequenceEqual(content))
            {
                throw new InvalidOperationException(
                    $"Pre-existing archive at '{path}' has conflicting content."
                );
            }
            return;
        }

        using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None
        );
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private static EquipmentFixtureRecoveryRecord CreateDefaultMarkerRecord(
        ReadDatabaseRegistryEntry baseline,
        string newFixtureSha256
    ) =>
        new(
            baseline.Generation,
            baseline.DatabaseName,
            baseline.DatabaseOid,
            baseline.ReaderRoleName,
            baseline.ReaderRoleOid,
            baseline.ServerIdentity,
            baseline.OwnershipNonce,
            baseline.FixtureSha256,
            newFixtureSha256,
            true,
            "MetadataPrepared",
            baseline.CreatedAtUtc
        );

    private static void EnsureSameIdentity(
        ReadDatabaseRegistryEntry actual,
        ReadDatabaseRegistryEntry expected,
        string sourceDescription,
        string targetFixtureSha256
    )
    {
        if (!string.Equals(actual.Generation, expected.Generation, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{sourceDescription} generation '{actual.Generation}' does not match expected '{expected.Generation}'."
            );
        }

        if (!string.Equals(actual.DatabaseName, expected.DatabaseName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{sourceDescription} database name '{actual.DatabaseName}' does not match expected '{expected.DatabaseName}'."
            );
        }

        if (actual.DatabaseOid != expected.DatabaseOid)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} database OID '{actual.DatabaseOid}' does not match expected '{expected.DatabaseOid}'."
            );
        }

        if (
            !string.Equals(actual.ReaderRoleName, expected.ReaderRoleName, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"{sourceDescription} reader role name '{actual.ReaderRoleName}' does not match expected '{expected.ReaderRoleName}'."
            );
        }

        if (actual.ReaderRoleOid != expected.ReaderRoleOid)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} reader role OID '{actual.ReaderRoleOid}' does not match expected '{expected.ReaderRoleOid}'."
            );
        }

        if (
            !string.Equals(actual.ServerIdentity, expected.ServerIdentity, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"{sourceDescription} server identity '{actual.ServerIdentity}' does not match expected '{expected.ServerIdentity}'."
            );
        }

        if (
            !string.Equals(actual.OwnershipNonce, expected.OwnershipNonce, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"{sourceDescription} ownership nonce '{actual.OwnershipNonce}' does not match expected '{expected.OwnershipNonce}'."
            );
        }

        if (
            !string.Equals(
                actual.SchemaSha256,
                expected.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"{sourceDescription} schema SHA256 '{actual.SchemaSha256}' does not match expected '{expected.SchemaSha256}'."
            );
        }

        if (
            !string.Equals(actual.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(expected.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new InvalidOperationException(
                $"{sourceDescription} stage '{actual.Stage}' is not 'Ready'."
            );
        }

        if (actual.CreatedAtUtc != expected.CreatedAtUtc)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} created at UTC '{actual.CreatedAtUtc}' does not match expected '{expected.CreatedAtUtc}'."
            );
        }

        if (actual.CleanedUpAtUtc != expected.CleanedUpAtUtc)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} CleanedUpAtUtc '{actual.CleanedUpAtUtc}' does not match expected '{expected.CleanedUpAtUtc}'."
            );
        }

        if (actual.CleanedUpAtUtc is not null)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} has non-null CleanedUpAtUtc."
            );
        }

        var isExpectedOld = string.Equals(
            actual.FixtureSha256,
            expected.FixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var isExpectedNew = string.Equals(
            actual.FixtureSha256,
            targetFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );

        if (!isExpectedOld && !isExpectedNew)
        {
            throw new InvalidOperationException(
                $"{sourceDescription} fixture SHA256 '{actual.FixtureSha256}' is neither baseline nor target new hash."
            );
        }
    }

    private static string ComputeSha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string ComputeSha256(string content) =>
        ComputeSha256(System.Text.Encoding.UTF8.GetBytes(content));
}
