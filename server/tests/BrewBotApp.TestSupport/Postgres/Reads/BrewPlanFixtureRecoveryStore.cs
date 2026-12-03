using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewPlanFixtureRecoveryStore : IBrewPlanFixtureRecoveryStore
{
    private readonly BrewPlanFixtureTransitionDefinition definition;

    public BrewPlanFixtureRecoveryStore()
        : this(BrewPlanFixtureTransitionDefinition.Legacy) { }

    internal BrewPlanFixtureRecoveryStore(BrewPlanFixtureTransitionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        this.definition = definition;
    }

    private static readonly string[] imageNames =
    [
        "journal.before.json",
        "registry.before.json",
        "settings.before.env",
        "journal.after.json",
        "registry.after.json",
        "settings.after.env",
    ];
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<BrewPlanFixtureRecoveryRecord> PrepareAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        ReadDatabaseRegistryEntry baseline,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(baseline);
        var paths = Paths.Create(settingsFile, registryDirectory, evidenceDirectory);
        ValidateMetadataPaths(paths);
        BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
            paths.Evidence,
            FindRoot(paths.Evidence),
            false
        );
        if (
            !File.Exists(paths.Settings)
            || !File.Exists(paths.Journal)
            || !File.Exists(paths.Registry)
            || File.Exists(paths.Marker)
        )
        {
            throw new InvalidOperationException(
                "Baseline metadata is missing or a recovery marker already exists."
            );
        }
        Directory.CreateDirectory(paths.Evidence);
        var beforeSettings = await File.ReadAllBytesAsync(paths.Settings, cancellationToken);
        var beforeJournal = await File.ReadAllBytesAsync(paths.Journal, cancellationToken);
        var beforeRegistry = await File.ReadAllBytesAsync(paths.Registry, cancellationToken);
        var journal = Deserialize<ReadDatabaseRegistryEntry>(beforeJournal);
        var entries = Deserialize<List<ReadDatabaseRegistryEntry>>(beforeRegistry);
        var settings = ReadTestDatabaseSettings.FromSources(null, null, paths.Settings);
        if (
            journal != baseline
            || baseline.FixtureSha256 != this.definition.BaselineHash
            || settings.FixtureProfileId != this.definition.BaselineProfileId
            || !SettingsMatchBaseline(settings, baseline)
        )
        {
            throw new InvalidOperationException(
                "Preimage settings or journal do not match the validated baseline."
            );
        }
        ValidateRegistry(entries, baseline);
        var after = baseline with { FixtureSha256 = this.definition.CandidateHash };
        var afterEntries = entries
            .Select(entry => entry.Generation == baseline.Generation ? after : entry)
            .ToList();
        var afterSettings = this.BuildSettingsAfter(beforeSettings);
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [imageNames[0]] = beforeJournal,
            [imageNames[1]] = beforeRegistry,
            [imageNames[2]] = beforeSettings,
            [imageNames[3]] = JsonSerializer.SerializeToUtf8Bytes(after, jsonOptions),
            [imageNames[4]] = JsonSerializer.SerializeToUtf8Bytes(afterEntries, jsonOptions),
            [imageNames[5]] = afterSettings,
        };
        this.ValidateTransition(paths, baseline, images);
        foreach (var name in imageNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteDurableNewAsync(
                Path.Combine(paths.Evidence, name),
                images[name],
                cancellationToken
            );
        }
        var record = new BrewPlanFixtureRecoveryRecord(
            baseline,
            this.definition.CandidateHash,
            paths.Evidence,
            true,
            images.ToDictionary(pair => pair.Key, pair => Hash(pair.Value), StringComparer.Ordinal)
        );
        await WriteDurableNewAsync(
            paths.Marker,
            JsonSerializer.SerializeToUtf8Bytes(record, jsonOptions),
            cancellationToken
        );
        return record;
    }

    public async Task<BrewPlanFixtureRecoveryRecord> ReadValidatedAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var paths = Paths.Create(settingsFile, registryDirectory, evidenceDirectory);
        ValidateMetadataPaths(paths);
        BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
            paths.Evidence,
            FindRoot(paths.Evidence),
            true
        );
        if (!File.Exists(paths.Marker))
        {
            throw new InvalidOperationException("Immutable recovery marker is missing.");
        }
        var record = Deserialize<BrewPlanFixtureRecoveryRecord>(
            await File.ReadAllBytesAsync(paths.Marker, cancellationToken)
        );
        this.ValidateRecord(record, paths);
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var name in imageNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var imagePath = Path.Combine(paths.Evidence, name);
            BrewPlanFixtureUpdateGuard.CheckNoReparsePath(paths.Evidence, imagePath);
            if (!File.Exists(imagePath))
            {
                throw new InvalidOperationException("Recovery image is missing.");
            }
            var bytes = await File.ReadAllBytesAsync(imagePath, cancellationToken);
            if (!record.ImageSha256.TryGetValue(name, out var hash) || hash != Hash(bytes))
            {
                throw new InvalidOperationException(
                    "Recovery image hash does not match immutable marker."
                );
            }
            images.Add(name, bytes);
        }
        this.ValidateTransition(paths, record.Baseline, images);
        foreach (
            var live in new[]
            {
                (paths.Journal, images[imageNames[0]], images[imageNames[3]]),
                (paths.Registry, images[imageNames[1]], images[imageNames[4]]),
                (paths.Settings, images[imageNames[2]], images[imageNames[5]]),
            }
        )
        {
            BrewPlanFixtureUpdateGuard.CheckNoReparsePath(
                Path.GetDirectoryName(live.Item1)!,
                live.Item1
            );
            if (!File.Exists(live.Item1))
            {
                throw new InvalidOperationException("Live recovery metadata is missing.");
            }
            var current = await File.ReadAllBytesAsync(live.Item1, cancellationToken);
            if (!current.SequenceEqual(live.Item2) && !current.SequenceEqual(live.Item3))
            {
                throw new InvalidOperationException(
                    "Live recovery metadata is not an exact saved before/after image."
                );
            }
        }
        return record;
    }

    public async Task PublishAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        BrewPlanFixtureDataState state,
        CancellationToken cancellationToken = default
    )
    {
        var paths = Paths.Create(settingsFile, registryDirectory, evidenceDirectory);
        ValidateMetadataPaths(paths);
        var record = await this.ReadValidatedAsync(
            settingsFile,
            registryDirectory,
            evidenceDirectory,
            cancellationToken
        );
        var side = state switch
        {
            BrewPlanFixtureDataState.Baseline => 0,
            BrewPlanFixtureDataState.Candidate => 1,
            _ => throw new InvalidOperationException("Unknown fixture state."),
        };
        for (var i = 0; i < 3; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var image = Path.Combine(paths.Evidence, imageNames[i + side * 3]);
            await ReplaceAsync(
                image,
                new[] { paths.Journal, paths.Registry, paths.Settings }[i],
                cancellationToken
            );
        }
        _ = record;
    }

    public async Task CompleteAsync(
        string settingsFile,
        string registryDirectory,
        string evidenceDirectory,
        BrewPlanFixtureDataState state,
        CancellationToken cancellationToken = default
    )
    {
        var paths = Paths.Create(settingsFile, registryDirectory, evidenceDirectory);
        ValidateMetadataPaths(paths);
        _ = await this.ReadValidatedAsync(
            settingsFile,
            registryDirectory,
            evidenceDirectory,
            cancellationToken
        );
        var side = state switch
        {
            BrewPlanFixtureDataState.Baseline => 0,
            BrewPlanFixtureDataState.Candidate => 1,
            _ => throw new InvalidOperationException("Unknown fixture state."),
        };
        var targets = new[] { paths.Journal, paths.Registry, paths.Settings };
        for (var i = 0; i < targets.Length; i++)
        {
            var chosenBytes = await File.ReadAllBytesAsync(
                Path.Combine(paths.Evidence, imageNames[i + side * 3]),
                cancellationToken
            );
            if (!File.ReadAllBytes(targets[i]).SequenceEqual(chosenBytes))
            {
                throw new InvalidOperationException(
                    "Recovery completion requires all live metadata files on the selected side."
                );
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        File.Delete(paths.Marker);
    }

    private static async Task ReplaceAsync(
        string source,
        string destination,
        CancellationToken cancellationToken
    )
    {
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var backup = destination + "." + Guid.NewGuid().ToString("N") + ".bak";
        var replaced = false;
        try
        {
            await using (
                var target = new FileStream(
                    temp,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.WriteThrough
                )
            )
            {
                await using var input = new FileStream(
                    source,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read
                );
                await input.CopyToAsync(target, cancellationToken);
                await target.FlushAsync(cancellationToken);
                target.Flush(true);
            }
            if (File.Exists(destination))
            {
                File.Replace(temp, destination, backup);
                replaced = true;
            }
            else
            {
                File.Move(temp, destination);
            }

            if (!File.ReadAllBytes(destination).SequenceEqual(File.ReadAllBytes(source)))
            {
                throw new IOException("Atomic metadata publication verification failed.");
            }
            if (File.Exists(backup))
            {
                File.Delete(backup);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
            // Keep an owned backup after an unsuccessful replacement. The immutable images
            // remain authoritative, while the backup helps preserve the interrupted file state.
            if (!replaced && File.Exists(backup))
            {
                File.Delete(backup);
            }
        }
    }

    private static async Task WriteDurableNewAsync(
        string path,
        byte[] bytes,
        CancellationToken cancellationToken
    )
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            4096,
            FileOptions.WriteThrough
        );
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
        stream.Flush(true);
    }

    private byte[] BuildSettingsAfter(byte[] before)
    {
        if (ReferenceEquals(this.definition, BrewPlanFixtureTransitionDefinition.Legacy))
        {
            var text = Encoding.UTF8.GetString(before);
            if (text.Contains("BREWBOT_TEST_READ_FIXTURE_PROFILE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Baseline settings unexpectedly include a fixture profile."
                );
            }

            return Encoding.UTF8.GetBytes(
                text.TrimEnd('\r', '\n')
                    + "\nBREWBOT_TEST_READ_FIXTURE_PROFILE=\""
                    + this.definition.CandidateProfileId
                    + "\"\n"
            );
        }

        if (
            ReferenceEquals(this.definition, BrewPlanFixtureTransitionDefinition.Resources)
            || ReferenceEquals(this.definition, BrewPlanFixtureTransitionDefinition.SessionDetail)
            || ReferenceEquals(this.definition, BrewPlanFixtureTransitionDefinition.Measurement)
            || ReferenceEquals(
                this.definition,
                BrewPlanFixtureTransitionDefinition.InventoryHistory
            )
        )
        {
            return ReplaceSettingsProfileValue(
                before,
                this.definition.BaselineProfileId,
                this.definition.CandidateProfileId
            );
        }

        throw new InvalidOperationException("Unsupported BrewPlan fixture transition definition.");
    }

    private static byte[] ReplaceSettingsProfileValue(
        byte[] before,
        string expectedProfileId,
        string replacementProfileId
    )
    {
        var (encoding, preambleLength) = DetectSettingsEncoding(before);
        var text = encoding.GetString(before.AsSpan(preambleLength));
        var found = false;
        var replaceStart = 0;
        var replaceLength = 0;
        var pos = 0;

        while (pos < text.Length)
        {
            var lineStart = pos;
            var lineEnd = lineStart;
            while (lineEnd < text.Length && text[lineEnd] != '\r' && text[lineEnd] != '\n')
            {
                lineEnd++;
            }

            pos = lineEnd;
            if (pos < text.Length)
            {
                if (text[pos] == '\r' && pos + 1 < text.Length && text[pos + 1] == '\n')
                {
                    pos += 2;
                }
                else
                {
                    pos += 1;
                }
            }

            var rawLine = text.AsSpan(lineStart, lineEnd - lineStart);
            var trimmed = rawLine.Trim();
            if (trimmed.IsEmpty || trimmed[0] == '#')
            {
                continue;
            }

            var separator = rawLine.IndexOf('=');
            if (separator < 0 || rawLine[..separator].Trim().IsEmpty)
            {
                throw new InvalidOperationException(
                    "Read settings file contains an unrecognized line."
                );
            }

            var key = rawLine[..separator].Trim();
            if (
                !key.Equals("BREWBOT_TEST_READ_FIXTURE_PROFILE", StringComparison.OrdinalIgnoreCase)
            )
            {
                continue;
            }

            if (found)
            {
                throw new InvalidOperationException(
                    "Baseline settings contain duplicate fixture profile keys."
                );
            }

            var valueStart = lineStart + separator + 1;
            var valueEnd = lineEnd;
            while (valueStart < valueEnd && char.IsWhiteSpace(text[valueStart]))
            {
                valueStart++;
            }
            while (valueEnd > valueStart && char.IsWhiteSpace(text[valueEnd - 1]))
            {
                valueEnd--;
            }

            var innerStart = valueStart;
            var innerEnd = valueEnd;
            if (
                valueEnd - valueStart >= 2
                && (
                    (text[valueStart] == '"' && text[valueEnd - 1] == '"')
                    || (text[valueStart] == '\'' && text[valueEnd - 1] == '\'')
                )
            )
            {
                innerStart = valueStart + 1;
                innerEnd = valueEnd - 1;
            }

            if (
                !text.AsSpan(innerStart, innerEnd - innerStart)
                    .Equals(expectedProfileId, StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    "Baseline settings fixture profile does not match the selected transition."
                );
            }

            found = true;
            replaceStart = innerStart;
            replaceLength = innerEnd - innerStart;
        }

        if (!found)
        {
            throw new InvalidOperationException(
                "Baseline settings do not contain the required explicit fixture profile key."
            );
        }

        var updatedText = string.Concat(
            text.AsSpan(0, replaceStart),
            replacementProfileId,
            text.AsSpan(replaceStart + replaceLength)
        );
        var updatedBytes = encoding.GetBytes(updatedText);
        if (preambleLength == 0)
        {
            return updatedBytes;
        }

        byte[] result = new byte[preambleLength + updatedBytes.Length];
        before.AsSpan(0, preambleLength).CopyTo(result);
        updatedBytes.AsSpan().CopyTo(result.AsSpan(preambleLength));
        return result;
    }

    private static (Encoding Encoding, int PreambleLength) DetectSettingsEncoding(
        ReadOnlySpan<byte> bytes
    )
    {
        if (bytes.StartsWith([(byte)0xFF, (byte)0xFE, (byte)0x00, (byte)0x00]))
        {
            return (
                new UTF32Encoding(
                    bigEndian: false,
                    byteOrderMark: true,
                    throwOnInvalidCharacters: true
                ),
                4
            );
        }

        if (bytes.StartsWith([(byte)0x00, (byte)0x00, (byte)0xFE, (byte)0xFF]))
        {
            return (
                new UTF32Encoding(
                    bigEndian: true,
                    byteOrderMark: true,
                    throwOnInvalidCharacters: true
                ),
                4
            );
        }

        if (bytes.StartsWith([(byte)0xEF, (byte)0xBB, (byte)0xBF]))
        {
            return (
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
                3
            );
        }

        if (bytes.StartsWith([(byte)0xFF, (byte)0xFE]))
        {
            return (
                new UnicodeEncoding(
                    bigEndian: false,
                    byteOrderMark: true,
                    throwOnInvalidBytes: true
                ),
                2
            );
        }

        if (bytes.StartsWith([(byte)0xFE, (byte)0xFF]))
        {
            return (
                new UnicodeEncoding(
                    bigEndian: true,
                    byteOrderMark: true,
                    throwOnInvalidBytes: true
                ),
                2
            );
        }

        return (
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
            0
        );
    }

    private void ValidateTransition(
        Paths paths,
        ReadDatabaseRegistryEntry baseline,
        IReadOnlyDictionary<string, byte[]> images
    )
    {
        var beforeJournal = Deserialize<ReadDatabaseRegistryEntry>(images[imageNames[0]]);
        var beforeRegistry = Deserialize<List<ReadDatabaseRegistryEntry>>(images[imageNames[1]]);
        var afterJournal = Deserialize<ReadDatabaseRegistryEntry>(images[imageNames[3]]);
        var afterRegistry = Deserialize<List<ReadDatabaseRegistryEntry>>(images[imageNames[4]]);
        var tempBeforeSettings = Path.Combine(
            paths.Evidence,
            ".settings-before-validation-" + Guid.NewGuid().ToString("N")
        );
        var tempAfterSettings = Path.Combine(
            paths.Evidence,
            ".settings-after-validation-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            File.WriteAllBytes(tempBeforeSettings, images[imageNames[2]]);
            File.WriteAllBytes(tempAfterSettings, images[imageNames[5]]);
            var beforeSettings = ReadTestDatabaseSettings.FromSources(
                null,
                null,
                tempBeforeSettings
            );
            var afterSettings = ReadTestDatabaseSettings.FromSources(null, null, tempAfterSettings);
            if (
                baseline.FixtureSha256 != this.definition.BaselineHash
                || beforeJournal != baseline
                || beforeSettings.FixtureProfileId != this.definition.BaselineProfileId
                || afterJournal != baseline with { FixtureSha256 = this.definition.CandidateHash }
                || afterSettings.FixtureProfileId != this.definition.CandidateProfileId
                || afterSettings.ReadConnectionString != beforeSettings.ReadConnectionString
                || afterSettings.Generation != beforeSettings.Generation
                || afterSettings.ExpectedDatabaseOid != beforeSettings.ExpectedDatabaseOid
                || afterSettings.ExpectedReaderRoleOid != beforeSettings.ExpectedReaderRoleOid
                || afterSettings.ExpectedServerIdentity != beforeSettings.ExpectedServerIdentity
                || afterSettings.ExpectedOwnershipNonce != beforeSettings.ExpectedOwnershipNonce
                || !SettingsMatchBaseline(beforeSettings, baseline)
                || !SettingsMatchBaseline(afterSettings, baseline)
                || !images[imageNames[5]]
                    .SequenceEqual(this.BuildSettingsAfter(images[imageNames[2]]))
            )
            {
                throw new InvalidOperationException(
                    "Recovery images do not encode the pinned settings and journal transition."
                );
            }
            ValidateRegistry(beforeRegistry, baseline);
            ValidateRegistry(
                afterRegistry,
                baseline with
                {
                    FixtureSha256 = this.definition.CandidateHash,
                }
            );
            if (beforeRegistry.Count != afterRegistry.Count)
            {
                throw new InvalidOperationException(
                    "Recovery transition changed registry membership."
                );
            }

            for (var i = 0; i < beforeRegistry.Count; i++)
            {
                if (
                    beforeRegistry[i].Generation != baseline.Generation
                    && beforeRegistry[i] != afterRegistry[i]
                )
                {
                    throw new InvalidOperationException(
                        "Recovery transition changed an unrelated registry entry."
                    );
                }
            }
        }
        finally
        {
            if (File.Exists(tempBeforeSettings))
            {
                File.Delete(tempBeforeSettings);
            }

            if (File.Exists(tempAfterSettings))
            {
                File.Delete(tempAfterSettings);
            }
        }
    }

    private void ValidateRecord(BrewPlanFixtureRecoveryRecord record, Paths paths)
    {
        if (
            record.Baseline.Generation != BrewPlanFixtureUpdateGuard.Generation
            || record.Baseline.FixtureSha256 != this.definition.BaselineHash
            || record.TargetFixtureSha256 != this.definition.CandidateHash
            || !record.OriginalReaderCanLogin
            || record.EvidenceDirectory != paths.Evidence
            || record.ImageSha256.Count != imageNames.Length
            || imageNames.Any(name => !record.ImageSha256.ContainsKey(name))
        )
        {
            throw new InvalidOperationException(
                "Recovery marker does not describe the pinned immutable transition."
            );
        }
    }

    private static bool SettingsMatchBaseline(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry baseline
    )
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(settings.ReadConnectionString);
        return settings.Generation == baseline.Generation
            && settings.DatabaseName == baseline.DatabaseName
            && settings.ReaderRoleName == baseline.ReaderRoleName
            && settings.ExpectedDatabaseOid == baseline.DatabaseOid
            && settings.ExpectedReaderRoleOid == baseline.ReaderRoleOid
            && settings.ExpectedServerIdentity == baseline.ServerIdentity
            && settings.ExpectedOwnershipNonce == baseline.OwnershipNonce
            && builder.Database == baseline.DatabaseName
            && builder.Username == baseline.ReaderRoleName;
    }

    private static void ValidateRegistry(
        List<ReadDatabaseRegistryEntry> entries,
        ReadDatabaseRegistryEntry expected
    )
    {
        if (
            entries.Select(entry => entry.Generation).Distinct(StringComparer.Ordinal).Count()
                != entries.Count
            || entries.Count(entry => entry.Generation == expected.Generation) != 1
            || entries.Single(entry => entry.Generation == expected.Generation) != expected
        )
        {
            throw new InvalidOperationException(
                "Registry image does not contain the unique expected target entry."
            );
        }
    }

    private static T Deserialize<T>(byte[] bytes) =>
        JsonSerializer.Deserialize<T>(bytes, jsonOptions)
        ?? throw new InvalidOperationException("Recovery metadata is empty or invalid.");

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string FindRoot(string evidence)
    {
        var directory = new DirectoryInfo(evidence);
        while (directory is not null && directory.Name != ".artifacts")
        {
            directory = directory.Parent;
        }

        return directory?.Parent?.FullName
            ?? throw new InvalidOperationException("Evidence directory is outside the repository.");
    }

    private static void ValidateMetadataPaths(Paths paths)
    {
        BrewPlanFixtureUpdateGuard.CheckNoReparsePath(
            Path.GetDirectoryName(paths.Settings)!,
            paths.Settings
        );
        BrewPlanFixtureUpdateGuard.CheckNoReparsePath(
            paths.RegistryDirectory,
            paths.RegistryDirectory
        );
        BrewPlanFixtureUpdateGuard.CheckNoReparsePath(paths.RegistryDirectory, paths.Journal);
        BrewPlanFixtureUpdateGuard.CheckNoReparsePath(paths.RegistryDirectory, paths.Registry);
        BrewPlanFixtureUpdateGuard.CheckNoReparsePath(paths.RegistryDirectory, paths.Marker);
    }

    private sealed record Paths(
        string Settings,
        string RegistryDirectory,
        string Journal,
        string Registry,
        string Marker,
        string Evidence
    )
    {
        public static Paths Create(string settings, string registry, string evidence)
        {
            var fullSettings = Path.GetFullPath(settings);
            var fullRegistry = Path.GetFullPath(registry);
            var fullEvidence = Path.GetFullPath(evidence);
            var generation = BrewPlanFixtureUpdateGuard.Generation;
            return new Paths(
                fullSettings,
                fullRegistry,
                Path.Combine(fullRegistry, generation + ".stage.json"),
                Path.Combine(fullRegistry, "registry.json"),
                Path.Combine(fullRegistry, generation + ".brew-plan-recovery.marker"),
                fullEvidence
            );
        }
    }
}
