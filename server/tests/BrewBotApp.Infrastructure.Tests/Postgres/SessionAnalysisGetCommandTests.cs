using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisGetCommandTests
{
    [Theory]
    [InlineData()]
    [InlineData("prepare-session-analysis-get")]
    [InlineData("prepare-session-analysis-get", "--env-file")]
    [InlineData("prepare-session-analysis-get", "--env-file", "./.env", "--extra")]
    [InlineData("prepare-session-analysis-get", "--env-file", "--refresh")]
    [InlineData("prepare-session-analysis-get", "--refresh", "./.env")]
    [InlineData("prepare-session-analysis-get", "--settings-file", "./.env")]
    [InlineData("prepare-session-analysis-get", "--env-file", " ")]
    [InlineData("select-session-analysis-get", "activate")]
    [InlineData("select-session-analysis-get", "rollback")]
    public async Task Rejects_invalid_extra_or_unsupported_arguments_with_exit_code_2(
        params string[] args
    )
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var invoked = false;

        var exit = await SessionAnalysisGetCommands.RunPrepareAsync(
            args,
            (_, _) =>
            {
                invoked = true;
                return Task.FromResult(
                    new SessionAnalysisGetPrepareResult(
                        "bbget_secret",
                        "gen_secret",
                        "bbgetr_secret",
                        SessionAnalysisGetGuard.TargetSchemaSha256,
                        SessionAnalysisGetGuard.TargetFixtureSha256,
                        ReusedExisting: false
                    )
                );
            },
            stdout,
            stderr
        );

        Assert.Equal(2, exit);
        Assert.False(invoked);
        Assert.Contains(
            $"operation={SessionAnalysisGetCommands.PrepareCommand}",
            stderr.ToString(),
            StringComparison.Ordinal
        );
        Assert.Contains("failure=InvalidArguments", stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(stdout.ToString());
    }

    [Fact]
    public async Task Success_output_redacts_database_role_generation_and_secrets()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await SessionAnalysisGetCommands.RunPrepareAsync(
            [SessionAnalysisGetCommands.PrepareCommand, "--env-file", "./.env"],
            (envFile, _) =>
            {
                Assert.Equal("./.env", envFile);
                return Task.FromResult(
                    new SessionAnalysisGetPrepareResult(
                        "bbget_secret_db_name",
                        "secret_gen_id",
                        "bbgetr_secret_role",
                        SessionAnalysisGetGuard.TargetSchemaSha256,
                        SessionAnalysisGetGuard.TargetFixtureSha256,
                        ReusedExisting: true
                    )
                );
            },
            stdout,
            stderr
        );

        Assert.Equal(0, exit);
        var output = stdout.ToString();
        Assert.Contains(
            $"operation={SessionAnalysisGetCommands.PrepareCommand}",
            output,
            StringComparison.Ordinal
        );
        Assert.Contains("profile=session-analysis-v1", output, StringComparison.Ordinal);
        Assert.Contains("reused=True", output, StringComparison.Ordinal);
        Assert.Contains("verified=true", output, StringComparison.Ordinal);
        Assert.DoesNotContain("bbget_secret_db_name", output, StringComparison.Ordinal);
        Assert.DoesNotContain("secret_gen_id", output, StringComparison.Ordinal);
        Assert.DoesNotContain("bbgetr_secret_role", output, StringComparison.Ordinal);
        Assert.Empty(stderr.ToString());
    }

    [Fact]
    public async Task Failure_output_redacts_raw_exception_message_and_preserves_sqlstate()
    {
        const string secretPassword = "super-secret-password-987";
        var pgEx = new PostgresException(
            $"FATAL: password authentication failed for {secretPassword}",
            "FATAL",
            "FATAL",
            "28P01"
        );
        var opEx = new ActualResultGetOperationException(
            SessionAnalysisGetCommands.PrepareCommand,
            "provision",
            "DatabaseError",
            "28P01",
            pgEx
        );

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await SessionAnalysisGetCommands.RunPrepareAsync(
            [SessionAnalysisGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) => Task.FromException<SessionAnalysisGetPrepareResult>(opEx),
            stdout,
            stderr
        );

        Assert.Equal(1, exit);
        var error = stderr.ToString();
        Assert.Contains("stage=provision", error, StringComparison.Ordinal);
        Assert.Contains("failure=DatabaseError", error, StringComparison.Ordinal);
        Assert.Contains("sqlstate=28P01", error, StringComparison.Ordinal);
        Assert.DoesNotContain(secretPassword, error, StringComparison.Ordinal);
        Assert.DoesNotContain("password authentication failed", error, StringComparison.Ordinal);
        Assert.Empty(stdout.ToString());
    }

    [Theory]
    [InlineData("actual-results-get", "paths", "PathNotGitIgnored", "28P01")]
    [InlineData("prepare-actual-results-get", "validate-a", "LiveIdentityMismatch", "42501")]
    public async Task Foreign_operation_label_is_rewritten_to_prepare_command_preserving_diagnostic_fields(
        string foreignOperation,
        string stage,
        string failureKind,
        string sqlState
    )
    {
        const string innerSecret = "super-secret-inner-detail-456";
        var innerEx = new PostgresException(
            $"FATAL: leaked detail {innerSecret}",
            "FATAL",
            "FATAL",
            sqlState
        );
        var opEx = new ActualResultGetOperationException(
            foreignOperation,
            stage,
            failureKind,
            sqlState,
            innerEx
        );

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await SessionAnalysisGetCommands.RunPrepareAsync(
            [SessionAnalysisGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) => Task.FromException<SessionAnalysisGetPrepareResult>(opEx),
            stdout,
            stderr
        );

        Assert.Equal(1, exit);
        Assert.Empty(stdout.ToString());
        var expected = ActualResultGetOperationException.FormatSafeDiagnostic(
            SessionAnalysisGetCommands.PrepareCommand,
            stage,
            failureKind,
            sqlState
        );
        var error = stderr.ToString().TrimEnd('\r', '\n');
        Assert.Equal(expected, error);
        Assert.Contains(
            $"operation={SessionAnalysisGetCommands.PrepareCommand}",
            error,
            StringComparison.Ordinal
        );
        Assert.Contains($"stage={stage}", error, StringComparison.Ordinal);
        Assert.Contains($"failure={failureKind}", error, StringComparison.Ordinal);
        Assert.Contains($"sqlstate={sqlState}", error, StringComparison.Ordinal);
        Assert.DoesNotContain(foreignOperation, error, StringComparison.Ordinal);
        Assert.DoesNotContain(innerSecret, error, StringComparison.Ordinal);
        Assert.DoesNotContain("leaked detail", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_exception_output_redacts_raw_message_and_secrets()
    {
        const string secret = "postgres://admin:very-secret@host/db";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await SessionAnalysisGetCommands.RunPrepareAsync(
            [SessionAnalysisGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) =>
                Task.FromException<SessionAnalysisGetPrepareResult>(
                    new InvalidOperationException($"Boom {secret}")
                ),
            stdout,
            stderr
        );

        Assert.Equal(1, exit);
        var error = stderr.ToString();
        Assert.Contains("failure=OperationFailed", error, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, error, StringComparison.Ordinal);
        Assert.DoesNotContain("Boom", error, StringComparison.Ordinal);
    }
}
