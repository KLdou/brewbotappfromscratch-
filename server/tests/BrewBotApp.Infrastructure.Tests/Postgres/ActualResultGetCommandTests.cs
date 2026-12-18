using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

[CollectionDefinition("ActualResultGet console", DisableParallelization = true)]
public sealed class ActualResultGetConsoleCollection;

[Collection("ActualResultGet console")]
public sealed class ActualResultGetCommandTests
{
    [Theory]
    [InlineData("prepare-actual-results-get")]
    [InlineData("prepare-actual-results-get", "--env-file")]
    [InlineData("prepare-actual-results-get", "--env-file", "./.env", "--env-file", "./.env")]
    [InlineData("prepare-actual-results-get", "--env-file", "./.env", "--refresh")]
    [InlineData(
        "prepare-actual-results-get",
        "--env-file",
        "./.env",
        "--profile",
        "actual-results-v1"
    )]
    [InlineData("prepare-actual-results-get", "--settings-file", ".env.get-tests.local")]
    [InlineData("prepare-actual-results-get", "--sql", "SELECT 1")]
    [InlineData("prepare-actual-results-get", "--host", "localhost")]
    [InlineData("prepare-actual-results-get", "--env-file", "--other")]
    public async Task Prepare_rejects_missing_duplicate_or_unknown_arguments_without_invoking_backend_or_leaking_values(
        params string[] args
    )
    {
        var invoked = false;
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await ActualResultGetCommands.RunPrepareAsync(
            args,
            (_, _) =>
            {
                invoked = true;
                return Task.FromResult(
                    new ActualResultGetPrepareResult("db", "gen", "role", "s", "f", false)
                );
            },
            stdout,
            stderr
        );

        Assert.Equal(2, exit);
        Assert.False(invoked);
        Assert.Empty(stdout.ToString());
        var error = stderr.ToString();
        Assert.Contains("operation=prepare-actual-results-get", error, StringComparison.Ordinal);
        Assert.Contains("stage=arguments", error, StringComparison.Ordinal);
        Assert.Contains("failure=InvalidArguments", error, StringComparison.Ordinal);
        Assert.Contains("sqlstate=none", error, StringComparison.Ordinal);
        foreach (var value in args.Skip(1))
        {
            if (value is not "--env-file")
            {
                Assert.DoesNotContain(value, error, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("select-actual-results-get")]
    [InlineData("select-actual-results-get", "unknown-secret-token")]
    [InlineData("select-actual-results-get", "activate", "activate")]
    [InlineData("select-actual-results-get", "rollback", "--force")]
    [InlineData("select-actual-results-get", "activate", "--env-file", "./.env")]
    [InlineData("select-actual-results-get", "rollback", "--target", "secret-path")]
    public async Task Select_rejects_invalid_arguments_before_creating_selection_and_redacts_input(
        params string[] args
    )
    {
        var created = false;
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await ActualResultGetCommands.RunSelectAsync(
            args,
            () =>
            {
                created = true;
                return new StubSelection();
            },
            stdout,
            stderr
        );

        Assert.Equal(2, exit);
        Assert.False(created);
        Assert.Empty(stdout.ToString());
        var error = stderr.ToString();
        Assert.Contains("operation=select-actual-results-get", error, StringComparison.Ordinal);
        Assert.Contains("stage=arguments", error, StringComparison.Ordinal);
        Assert.Contains("failure=InvalidArguments", error, StringComparison.Ordinal);
        Assert.Contains("sqlstate=none", error, StringComparison.Ordinal);
        Assert.DoesNotContain("unknown-secret-token", error, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-path", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prepare_runtime_failure_redacts_secrets_nonces_and_exception_details_while_keeping_sqlstate()
    {
        const string secretPassword = "SuperSecretSyntheticPassword98765!";
        const string secretNonce = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string secretConnection =
            $"Host=127.0.0.1;Port=5432;Database=bbget_test;Username=bbgetr_test;Password={secretPassword}";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var pgEx = new PostgresException(
            $"FATAL: password authentication failed {secretConnection} nonce={secretNonce}",
            "FATAL",
            "FATAL",
            "28P01"
        );

        var exit = await ActualResultGetCommands.RunPrepareAsync(
            ["prepare-actual-results-get", "--env-file", "./.env"],
            (_, _) =>
                Task.FromException<ActualResultGetPrepareResult>(
                    new ActualResultGetOperationException(
                        "prepare-actual-results-get",
                        "provision",
                        "DatabaseError",
                        "28P01",
                        pgEx
                    )
                ),
            stdout,
            stderr
        );

        Assert.Equal(1, exit);
        var error = stderr.ToString();
        Assert.Contains("operation=prepare-actual-results-get", error, StringComparison.Ordinal);
        Assert.Contains("stage=provision", error, StringComparison.Ordinal);
        Assert.Contains("failure=DatabaseError", error, StringComparison.Ordinal);
        Assert.Contains("sqlstate=28P01", error, StringComparison.Ordinal);
        Assert.DoesNotContain(secretPassword, error, StringComparison.Ordinal);
        Assert.DoesNotContain(secretNonce, error, StringComparison.Ordinal);
        Assert.DoesNotContain("Host=127.0.0.1", error, StringComparison.Ordinal);
        Assert.DoesNotContain("PostgresException", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Select_dispatches_activate_and_rollback_and_prints_safe_summary()
    {
        var selection = new StubSelection();
        using var stdoutActivate = new StringWriter();
        using var stderrActivate = new StringWriter();

        var exitActivate = await ActualResultGetCommands.RunSelectAsync(
            ["select-actual-results-get", "activate"],
            () => selection,
            stdoutActivate,
            stderrActivate
        );

        Assert.Equal(0, exitActivate);
        Assert.Equal(1, selection.ActivateCalls);
        Assert.Equal(0, selection.RollbackCalls);
        Assert.Empty(stderrActivate.ToString());
        Assert.Contains("activate", stdoutActivate.ToString(), StringComparison.Ordinal);

        using var stdoutRollback = new StringWriter();
        using var stderrRollback = new StringWriter();
        var exitRollback = await ActualResultGetCommands.RunSelectAsync(
            ["select-actual-results-get", "rollback"],
            () => selection,
            stdoutRollback,
            stderrRollback
        );

        Assert.Equal(0, exitRollback);
        Assert.Equal(1, selection.RollbackCalls);
        Assert.Empty(stderrRollback.ToString());
        Assert.Contains("rollback", stdoutRollback.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prepare_and_select_success_output_redacts_database_role_and_generation_while_reporting_stage_profile_and_hashes()
    {
        const string genA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string genB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string dbB = "bbget_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string roleB = "bbgetr_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        using var prepareOut = new StringWriter();
        using var prepareErr = new StringWriter();
        var prepareExit = await ActualResultGetCommands.RunPrepareAsync(
            ["prepare-actual-results-get", "--env-file", "./.env"],
            (_, _) =>
                Task.FromResult(
                    new ActualResultGetPrepareResult(
                        dbB,
                        genB,
                        roleB,
                        ActualResultGetSnapshot.TargetSchemaSha256,
                        ActualResultGetSnapshot.TargetFixtureSha256,
                        ReusedExisting: false
                    )
                ),
            prepareOut,
            prepareErr
        );

        Assert.Equal(0, prepareExit);
        var prepText = prepareOut.ToString();
        Assert.DoesNotContain(dbB, prepText, StringComparison.Ordinal);
        Assert.DoesNotContain(roleB, prepText, StringComparison.Ordinal);
        Assert.DoesNotContain(genB, prepText, StringComparison.Ordinal);
        Assert.Contains("stage=completed", prepText, StringComparison.Ordinal);
        Assert.Contains(
            $"profile={ActualResultGetSnapshot.TargetProfileId}",
            prepText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            ActualResultGetSnapshot.TargetSchemaSha256,
            prepText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            ActualResultGetSnapshot.TargetFixtureSha256,
            prepText,
            StringComparison.Ordinal
        );
        Assert.Contains("verified=true", prepText, StringComparison.Ordinal);

        var selection = new StubSelection();
        using var selectOut = new StringWriter();
        using var selectErr = new StringWriter();
        var selectExit = await ActualResultGetCommands.RunSelectAsync(
            ["select-actual-results-get", "activate"],
            () => selection,
            selectOut,
            selectErr
        );

        Assert.Equal(0, selectExit);
        var selText = selectOut.ToString();
        Assert.DoesNotContain(genA, selText, StringComparison.Ordinal);
        Assert.DoesNotContain(genB, selText, StringComparison.Ordinal);
        Assert.Contains("stage=completed", selText, StringComparison.Ordinal);
        Assert.Contains(ActualResultGetSnapshot.TargetProfileId, selText, StringComparison.Ordinal);
        Assert.Contains(
            ActualResultGetSnapshot.PredecessorProfileId,
            selText,
            StringComparison.Ordinal
        );
        Assert.Contains("verified=true", selText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Program_Main_dispatches_new_commands_and_help_preserves_prior_commands()
    {
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(TextWriter.Synchronized(writer));
        try
        {
            var helpExit = await Program.Main([]);
            Assert.Equal(2, helpExit);
            var help = writer.ToString();
            Assert.Contains(
                "prepare-actual-results-get --env-file ./.env",
                help,
                StringComparison.Ordinal
            );
            Assert.Contains("select-actual-results-get activate", help, StringComparison.Ordinal);
            Assert.Contains("select-actual-results-get rollback", help, StringComparison.Ordinal);
            Assert.Contains("prepare-get-database", help, StringComparison.Ordinal);
            Assert.Contains(
                "update-inventory-history-get-fixtures",
                help,
                StringComparison.Ordinal
            );

            var badPrepareExit = await Program.Main([
                "prepare-actual-results-get",
                "--unknown-flag",
            ]);
            Assert.Equal(2, badPrepareExit);

            var badSelectExit = await Program.Main(["select-actual-results-get", "invalid-action"]);
            Assert.Equal(2, badSelectExit);
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    private sealed class StubSelection : IActualResultGetSelection
    {
        public int ActivateCalls { get; private set; }

        public int RollbackCalls { get; private set; }

        public Task<ActualResultGetSelectionResult> ActivateAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.ActivateCalls++;
            return Task.FromResult(
                new ActualResultGetSelectionResult(
                    "activate",
                    "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                    "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                    false,
                    true
                )
            );
        }

        public Task<ActualResultGetSelectionResult> RollbackAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.RollbackCalls++;
            return Task.FromResult(
                new ActualResultGetSelectionResult(
                    "rollback",
                    "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                    "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                    false,
                    true
                )
            );
        }
    }
}
