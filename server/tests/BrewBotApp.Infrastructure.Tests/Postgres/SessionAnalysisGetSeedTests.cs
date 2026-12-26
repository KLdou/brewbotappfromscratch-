using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetSeedTests
{
    [Fact]
    public void Seed_pins_expected_migrations_and_rejects_mismatched_assembly_migrations()
    {
        var seed = new SessionAnalysisGetSeed();
        var expected = seed.GetExpectedMigrations();
        Assert.Equal(
            ["20261007192548_InitialFullSchema", "20261215090725_ActualResultInputs"],
            expected
        );

        seed.VerifyAssemblyMigrations(expected);
        Assert.Throws<InvalidOperationException>(() =>
            seed.VerifyAssemblyMigrations(["20261007192548_InitialFullSchema"])
        );
    }

    [Fact]
    public void Seed_batch_inserts_in_fk_order_with_typed_parameters_and_two_phase_restores()
    {
        var seed = new SessionAnalysisGetSeed();
        using var batch = seed.CreateSessionAnalysisBatch();
        Assert.True(batch.BatchCommands.Count > 0);

        var commands = batch.BatchCommands.Cast<Npgsql.NpgsqlBatchCommand>().ToList();
        var sqls = commands.Select(c => c.CommandText).ToList();
        var idxDocInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.knowledge_document (", StringComparison.Ordinal)
        );
        var idxDocVerInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.knowledge_document_version (", StringComparison.Ordinal)
        );
        var idxDocRestore = sqls.FindIndex(s =>
            s.StartsWith(
                "UPDATE brew.knowledge_document SET current_version_id",
                StringComparison.Ordinal
            )
        );
        var idxRefInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.ingredient_reference (", StringComparison.Ordinal)
        );
        var idxOpInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.domain_operation (", StringComparison.Ordinal)
        );
        var idxUsageInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_ingredient_usage (", StringComparison.Ordinal)
        );
        var idxUsageRevInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_usage_revision (", StringComparison.Ordinal)
        );
        var idxUsageRestore = sqls.FindIndex(s =>
            s.StartsWith(
                "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                StringComparison.Ordinal
            )
        );
        var idxEventInsert = sqls.FindIndex(s =>
            s.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
        );

        Assert.True(idxDocInsert >= 0 && idxDocVerInsert > idxDocInsert);
        Assert.True(idxDocRestore > idxDocVerInsert);
        Assert.True(idxRefInsert > idxDocVerInsert);
        Assert.True(idxOpInsert >= 0 && idxUsageInsert > idxOpInsert);
        Assert.True(idxUsageRevInsert > idxUsageInsert && idxUsageRestore > idxUsageRevInsert);
        Assert.True(idxEventInsert > idxOpInsert);

        // Exact counts match fixture data (2 refs, 2 ops, 1 usage, 2 revs, 2 events, 1 doc, 1 docVer, 2 restores)
        Assert.Equal(
            2,
            sqls.Count(s =>
                s.StartsWith("INSERT INTO brew.ingredient_reference (", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            2,
            sqls.Count(s =>
                s.StartsWith("INSERT INTO brew.brew_usage_revision (", StringComparison.Ordinal)
            )
        );
        Assert.Equal(
            2,
            sqls.Count(s => s.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal))
        );
        Assert.Equal(
            0,
            sqls.Count(s => s.Contains("usage_ledger_allocation", StringComparison.Ordinal))
        );

        // Verify seeded parameter links match real fixture rows (v1 correction -> late-mapped usage rev2)
        static object? ParamValue(Npgsql.NpgsqlBatchCommand cmd, string name) =>
            cmd
                .Parameters.Cast<Npgsql.NpgsqlParameter>()
                .Single(p => p.ParameterName == name)
                .Value;

        var usageCmd = Assert.Single(
            commands,
            c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_ingredient_usage (",
                    StringComparison.Ordinal
                )
        );
        var restoreCmd = Assert.Single(
            commands,
            c =>
                c.CommandText.StartsWith(
                    "UPDATE brew.brew_ingredient_usage SET current_revision_id",
                    StringComparison.Ordinal
                )
        );
        var revCmds = commands
            .Where(c =>
                c.CommandText.StartsWith(
                    "INSERT INTO brew.brew_usage_revision (",
                    StringComparison.Ordinal
                )
            )
            .ToArray();
        var seededUsageId = (Guid)ParamValue(usageCmd, "id")!;
        Assert.Equal(2L, (long)ParamValue(usageCmd, "concurrency_version")!);
        Assert.Equal(DBNull.Value, ParamValue(usageCmd, "plan_ingredient_id"));
        var rev2Cmd = Assert.Single(revCmds, c => (int)ParamValue(c, "revision_number")! == 2);
        var rev1Cmd = Assert.Single(revCmds, c => (int)ParamValue(c, "revision_number")! == 1);
        Assert.Equal(seededUsageId, (Guid)ParamValue(restoreCmd, "id")!);
        Assert.Equal(
            (Guid)ParamValue(rev2Cmd, "id")!,
            (Guid)ParamValue(restoreCmd, "current_revision_id")!
        );
        Assert.Equal(
            (DateTimeOffset)ParamValue(rev2Cmd, "created_at")!,
            (DateTimeOffset)ParamValue(usageCmd, "updated_at")!
        );

        // Typed jsonb parameter on brew_event metadata + v1 link verification
        var eventCmds = commands
            .Where(c =>
                c.CommandText.StartsWith("INSERT INTO brew.brew_event (", StringComparison.Ordinal)
            )
            .ToArray();
        Assert.All(
            eventCmds,
            cmd =>
            {
                var metadataParam = cmd
                    .Parameters.Cast<Npgsql.NpgsqlParameter>()
                    .Single(p => p.ParameterName == "metadata");
                Assert.Equal(NpgsqlDbType.Jsonb, metadataParam.NpgsqlDbType);
            }
        );

        var v1EventCmd = Assert.Single(eventCmds, c => ParamValue(c, "metadata") is string);
        Assert.Equal(seededUsageId, (Guid)ParamValue(v1EventCmd, "usage_id")!);
        Assert.Equal(
            (Guid)ParamValue(rev2Cmd, "operation_id")!,
            (Guid)ParamValue(v1EventCmd, "operation_id")!
        );
        Assert.Equal(
            (DateTimeOffset)ParamValue(rev2Cmd, "occurred_at")!,
            (DateTimeOffset)ParamValue(v1EventCmd, "occurred_at")!
        );
        Assert.Equal(
            (DateTimeOffset)ParamValue(rev2Cmd, "created_at")!,
            (DateTimeOffset)ParamValue(v1EventCmd, "created_at")!
        );
        using (
            var metaDoc = System.Text.Json.JsonDocument.Parse(
                (string)ParamValue(v1EventCmd, "metadata")!
            )
        )
        {
            var root = metaDoc.RootElement;
            Assert.Equal(
                ((Guid)ParamValue(rev1Cmd, "id")!).ToString("D"),
                root.GetProperty("before").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                ((Guid)ParamValue(rev2Cmd, "id")!).ToString("D"),
                root.GetProperty("after").GetProperty("revisionId").GetString()
            );
            Assert.Equal(
                System.Text.Json.JsonValueKind.Null,
                root.GetProperty("before").GetProperty("planIngredientId").ValueKind
            );
            Assert.Equal(
                System.Text.Json.JsonValueKind.Null,
                root.GetProperty("after").GetProperty("planIngredientId").ValueKind
            );
            Assert.Equal(
                ["notes"],
                root.GetProperty("changes").EnumerateObject().Select(p => p.Name).ToArray()
            );
        }

        // No DDL / migration statements inside seed batch
        Assert.All(
            sqls,
            s =>
            {
                Assert.DoesNotContain("CREATE ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("ALTER ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("DROP ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("GRANT ", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "__EFMigrationsHistory",
                    s,
                    StringComparison.OrdinalIgnoreCase
                );
            }
        );
    }

    [Fact]
    public async Task Seed_checks_null_arguments_and_cancellation()
    {
        var seed = new SessionAnalysisGetSeed();
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            seed.SeedAllAsync(null!, new Npgsql.NpgsqlConnection())
        );

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using var conn = new Npgsql.NpgsqlConnection();
        var options =
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<BrewBotApp.Infrastructure.Persistence.BrewBotDbContext>()
                .UseNpgsql(conn, contextOwnsConnection: false)
                .Options;
        await using var db = new BrewBotApp.Infrastructure.Persistence.BrewBotDbContext(options);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            seed.SeedAllAsync(db, conn, cts.Token)
        );
    }
}
