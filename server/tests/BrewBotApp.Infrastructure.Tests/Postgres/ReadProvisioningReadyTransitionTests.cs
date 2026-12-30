using System.Text.Json;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadProvisioningReadyTransitionTests : IDisposable
{
    private const string generation = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string serverIdentity = "7400000000000000001";
    private const string nonce = "111111111111111111111111111111111111111111111111";
    private const string foreignNonce = "222222222222222222222222222222222222222222222222";
    private static readonly string schemaSha = new('a', 64);
    private static readonly string fixtureSha = new('b', 64);
    private static readonly DateTimeOffset createdAt = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly string registryDirectory;

    public ReadProvisioningReadyTransitionTests()
    {
        this.registryDirectory = Path.Combine(
            Path.GetTempPath(),
            "brewbot-ready-transition-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(this.registryDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(this.registryDirectory))
        {
            try
            {
                Directory.Delete(this.registryDirectory, true);
            }
            catch
            {
                // Best-effort temp cleanup.
            }
        }
    }

    [Fact]
    public async Task Callback_failure_before_Ready_does_not_promote_local_record_runs_cleanup_and_marks_Failed()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;
        var publishCalls = 0;
        string? callbackStageSeen = null;

        var ex = await Assert.ThrowsAsync<IOException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: candidate =>
                {
                    callbackStageSeen = candidate.Stage;
                    throw new IOException("Simulated operation-state.json write error.");
                },
                publishSettingsAsync: () =>
                {
                    publishCalls++;
                    return Task.CompletedTask;
                },
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                }
            )
        );

        Assert.Equal("Ready", callbackStageSeen);
        Assert.Contains("operation-state.json", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, publishCalls);
        Assert.Equal(1, cleanupCalls);

        var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
        Assert.NotNull(durable);
        Assert.Equal("Failed", durable!.Stage);
        Assert.NotNull(durable.CleanedUpAtUtc);
        Assert.Null(ReadDatabaseRegistry.GetLatestReady(this.registryDirectory));
    }

    [Fact]
    public async Task SaveEntry_failure_before_stage_write_runs_cleanup_and_marks_Failed()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;
        var readySaveAttempted = false;

        var ex = await Assert.ThrowsAsync<IOException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => { },
                publishSettingsAsync: () => Task.CompletedTask,
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                },
                saveEntry: (dir, entry) =>
                    ReadDatabaseRegistry.SaveEntry(
                        dir,
                        entry,
                        beforeStageWrite: saving =>
                        {
                            if (saving.Stage == "Ready")
                            {
                                readySaveAttempted = true;
                                throw new IOException("Simulated pre-stage write failure.");
                            }
                        },
                        beforeCentralReplace: null
                    )
            )
        );

        Assert.True(readySaveAttempted);
        Assert.Contains("pre-stage", ex.Message, StringComparison.Ordinal);
        Assert.Equal(1, cleanupCalls);

        var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
        Assert.NotNull(durable);
        Assert.Equal("Failed", durable!.Stage);
        Assert.NotNull(durable.CleanedUpAtUtc);
        Assert.Null(ReadDatabaseRegistry.GetLatestReady(this.registryDirectory));
    }

    [Fact]
    public async Task SaveEntry_failure_after_Ready_stage_write_before_central_replace_retains_journal_Ready_and_skips_cleanup()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;
        var centralReplaceInjected = false;

        var ex = await Assert.ThrowsAsync<IOException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => { },
                publishSettingsAsync: () => Task.CompletedTask,
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                },
                saveEntry: (dir, entry) =>
                    ReadDatabaseRegistry.SaveEntry(
                        dir,
                        entry,
                        beforeStageWrite: null,
                        beforeCentralReplace: saving =>
                        {
                            if (saving.Stage == "Ready")
                            {
                                centralReplaceInjected = true;
                                throw new IOException(
                                    "Simulated central registry replace failure."
                                );
                            }
                        }
                    )
            )
        );

        Assert.True(centralReplaceInjected);
        Assert.Contains("central registry", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, cleanupCalls);

        // Journal has Ready while central still has AclConfigured; authoritative reconciled state is Ready.
        var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
        Assert.NotNull(durable);
        Assert.Equal("Ready", durable!.Stage);
        Assert.NotNull(ReadDatabaseRegistry.GetLatestReady(this.registryDirectory));

        var centralEntries = JsonSerializer.Deserialize<List<ReadDatabaseRegistryEntry>>(
            File.ReadAllText(Path.Combine(this.registryDirectory, "registry.json")),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
        );
        Assert.NotNull(centralEntries);
        Assert.Single(centralEntries!);
        Assert.Equal("AclConfigured", centralEntries[0].Stage);
    }

    [Fact]
    public async Task Successful_transition_persists_Ready_after_callback_and_before_publish()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var events = new List<string>();
        var cleanupCalls = 0;

        var result = await ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
            this.registryDirectory,
            aclEntry,
            onReadyBeforePublish: candidate =>
            {
                Assert.Equal("Ready", candidate.Stage);
                // Durable state is still AclConfigured when marker callback runs.
                Assert.Equal(
                    "AclConfigured",
                    ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
                );
                events.Add("callback");
            },
            publishSettingsAsync: () =>
            {
                // Durable state is already Ready before settings file publication.
                Assert.Equal(
                    "Ready",
                    ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
                );
                events.Add("publish");
                return Task.CompletedTask;
            },
            cleanup: () =>
            {
                cleanupCalls++;
                return Task.FromResult(
                    new ReadCleanupOutcome(true, "database: absent", "role: absent")
                );
            },
            saveEntry: (dir, entry) =>
            {
                events.Add($"save:{entry.Stage}");
                ReadDatabaseRegistry.SaveEntry(dir, entry);
            }
        );

        Assert.Equal("Ready", result.Stage);
        Assert.Equal(["callback", "save:Ready", "publish"], events);
        Assert.Equal(0, cleanupCalls);
        Assert.Equal(
            "Ready",
            ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
        );
    }

    [Fact]
    public async Task Post_Ready_publish_failure_retains_Ready_skips_cleanup_and_preserves_cancellation_and_cause()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => { },
                publishSettingsAsync: () =>
                    throw new OperationCanceledException("Simulated publish cancellation."),
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                }
            )
        );

        Assert.Contains("publish cancellation", ex.Message, StringComparison.Ordinal);
        Assert.Equal(0, cleanupCalls);
        Assert.Equal(
            "Ready",
            ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
        );
    }

    [Fact]
    public async Task Post_Ready_publish_failure_with_stale_same_identity_AclConfigured_registry_never_cleans_up_or_marks_Failed()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        var ex = await Assert.ThrowsAsync<AggregateException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => { },
                publishSettingsAsync: () =>
                {
                    // Simulate a stale same-identity AclConfigured view on disk AFTER SaveEntry(Ready) succeeded.
                    File.WriteAllText(
                        Path.Combine(this.registryDirectory, $"{generation}.stage.json"),
                        JsonSerializer.Serialize(aclEntry, opts)
                    );
                    File.WriteAllText(
                        Path.Combine(this.registryDirectory, "registry.json"),
                        JsonSerializer.Serialize(new[] { aclEntry }, opts)
                    );
                    throw new IOException("Simulated post-Ready publish failure.");
                },
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                }
            )
        );

        Assert.Equal(0, cleanupCalls);
        Assert.Contains("retaining Ready", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(this.registryDirectory, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(nonce, ex.Message, StringComparison.Ordinal);
        Assert.Contains(ex.InnerExceptions, inner => inner is IOException);

        // No Failed rewrite occurred.
        var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
        Assert.NotNull(durable);
        Assert.Equal("AclConfigured", durable!.Stage);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("corrupt")]
    [InlineData("foreign")]
    public async Task Unverifiable_or_foreign_durable_state_fails_closed_without_cleanup_or_Failed_rewrite(
        string corruptionMode
    )
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;

        var ex = await Assert.ThrowsAsync<AggregateException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ =>
                {
                    var registryPath = Path.Combine(this.registryDirectory, "registry.json");
                    var stagePath = Path.Combine(
                        this.registryDirectory,
                        $"{generation}.stage.json"
                    );
                    if (corruptionMode == "missing")
                    {
                        File.Delete(registryPath);
                        File.Delete(stagePath);
                    }
                    else if (corruptionMode == "corrupt")
                    {
                        File.WriteAllText(stagePath, "{not-valid-json");
                    }
                    else
                    {
                        var foreignEntry = aclEntry with { OwnershipNonce = foreignNonce };
                        var opts = new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                        };
                        File.WriteAllText(stagePath, JsonSerializer.Serialize(foreignEntry, opts));
                        File.WriteAllText(
                            registryPath,
                            JsonSerializer.Serialize(new[] { foreignEntry }, opts)
                        );
                    }

                    throw new OperationCanceledException(
                        "Simulated failure with damaged registry."
                    );
                },
                publishSettingsAsync: () => Task.CompletedTask,
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            true,
                            "database: dropped after identity verification",
                            "role: dropped after identity verification"
                        )
                    );
                }
            )
        );

        Assert.Equal(0, cleanupCalls);
        Assert.Contains("failing closed", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(this.registryDirectory, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(nonce, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(foreignNonce, ex.Message, StringComparison.Ordinal);
        Assert.Contains(ex.InnerExceptions, inner => inner is OperationCanceledException);

        // Verify no Failed rewrite occurred on disk.
        if (corruptionMode == "missing")
        {
            Assert.False(File.Exists(Path.Combine(this.registryDirectory, "registry.json")));
            Assert.False(
                File.Exists(Path.Combine(this.registryDirectory, $"{generation}.stage.json"))
            );
        }
        else if (corruptionMode == "foreign")
        {
            var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
            Assert.NotNull(durable);
            Assert.Equal("AclConfigured", durable!.Stage);
            Assert.Equal(foreignNonce, durable.OwnershipNonce);
        }
    }

    [Fact]
    public async Task Incomplete_cleanup_on_confirmed_non_Ready_does_not_mark_Failed_and_preserves_original_cause()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        var cleanupCalls = 0;

        var ex = await Assert.ThrowsAsync<AggregateException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => throw new IOException("Simulated marker write failure."),
                publishSettingsAsync: () => Task.CompletedTask,
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(
                            false,
                            "database: ownership marker/OID missing or mismatched; retained",
                            "role: absent"
                        )
                    );
                }
            )
        );

        Assert.Equal(1, cleanupCalls);
        Assert.Contains(
            "retained at least one ambiguous resource",
            ex.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(ex.InnerExceptions, inner => inner is IOException);
        Assert.Equal(
            "AclConfigured",
            ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
        );
    }

    [Fact]
    public async Task Unexpected_durable_CleanedUp_stage_fails_closed_without_cleanup_or_Failed_rewrite()
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        ReadDatabaseRegistry.SaveEntry(
            this.registryDirectory,
            aclEntry with
            {
                Stage = "CleanedUp",
                CleanedUpAtUtc = createdAt.AddMinutes(1),
            }
        );
        var cleanupCalls = 0;

        var ex = await Assert.ThrowsAsync<AggregateException>(() =>
            ReadProvisioningReadyTransition.HandleProvisioningFailureAsync(
                this.registryDirectory,
                aclEntry,
                new InvalidOperationException("Simulated pre-Ready failure."),
                cleanup: () =>
                {
                    cleanupCalls++;
                    return Task.FromResult(
                        new ReadCleanupOutcome(true, "database: absent", "role: absent")
                    );
                }
            )
        );

        Assert.Equal(0, cleanupCalls);
        Assert.Contains("failing closed", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(ex.InnerExceptions, inner => inner is InvalidOperationException);
        Assert.Equal(
            "CleanedUp",
            ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation)!.Stage
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cleanup_throw_on_confirmed_non_Ready_preserves_primary_and_cleanup_errors_with_neutral_output(
        bool faultedTask
    )
    {
        var aclEntry = this.SeedAclConfiguredEntry();
        const string primarySentinel = "PRIMARY_SENTINEL_ERROR_MARKER";
        const string cleanupSentinel = "CLEANUP_SENTINEL_ERROR_MARKER";
        var primaryError = new IOException($"Simulated marker failure: {primarySentinel}.");
        var cleanupError = new InvalidOperationException(
            $"Simulated cleanup failure: {cleanupSentinel}."
        );
        var cleanupCalls = 0;
        var saveCalls = 0;

        var ex = await Assert.ThrowsAsync<ReadProvisioningCleanupException>(() =>
            ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(
                this.registryDirectory,
                aclEntry,
                onReadyBeforePublish: _ => throw primaryError,
                publishSettingsAsync: () => Task.CompletedTask,
                cleanup: () =>
                {
                    cleanupCalls++;
                    if (faultedTask)
                    {
                        return Task.FromException<ReadCleanupOutcome>(cleanupError);
                    }

                    throw cleanupError;
                },
                saveEntry: (dir, entry) =>
                {
                    saveCalls++;
                    ReadDatabaseRegistry.SaveEntry(dir, entry);
                }
            )
        );

        Assert.Equal(1, cleanupCalls);
        Assert.Equal(0, saveCalls);
        Assert.IsAssignableFrom<AggregateException>(ex);
        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Same(primaryError, ex.InnerExceptions[0]);
        Assert.Same(cleanupError, ex.InnerExceptions[1]);

        Assert.Equal(
            "Provisioning failed and ownership-verified cleanup threw an exception; failing closed without Failed rewrite.",
            ex.Message
        );
        Assert.DoesNotContain(primarySentinel, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(cleanupSentinel, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(this.registryDirectory, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(nonce, ex.Message, StringComparison.Ordinal);

        var rendered = ex.ToString();
        Assert.Contains(
            nameof(ReadProvisioningCleanupException),
            rendered,
            StringComparison.Ordinal
        );
        Assert.Contains(ex.Message, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(primarySentinel, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(cleanupSentinel, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(this.registryDirectory, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(nonce, rendered, StringComparison.Ordinal);

        var durable = ReadDatabaseRegistry.FindEntry(this.registryDirectory, generation);
        Assert.NotNull(durable);
        Assert.Equal("AclConfigured", durable!.Stage);
        Assert.Null(durable.CleanedUpAtUtc);
    }

    private ReadDatabaseRegistryEntry SeedAclConfiguredEntry()
    {
        var entry = new ReadDatabaseRegistryEntry(
            generation,
            $"bbget_{generation}",
            101,
            $"bbgetr_{generation}",
            201,
            serverIdentity,
            nonce,
            "AclConfigured",
            schemaSha,
            fixtureSha,
            createdAt
        );
        ReadDatabaseRegistry.SaveEntry(this.registryDirectory, entry);
        return entry;
    }
}
