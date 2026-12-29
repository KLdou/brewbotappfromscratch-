using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentResourcesGetCommandTests
{
    [Fact]
    public async Task Program_routes_prepare_equipment_resources_get_and_reports_structured_argument_error()
    {
        var originalError = Console.Error;
        using var stderr = new StringWriter();
        try
        {
            Console.SetError(stderr);
            var exit = await BrewBotApp.TestSupport.Program.Main([
                "prepare-equipment-resources-get",
            ]);

            Assert.Equal(2, exit);
            var error = stderr.ToString();
            Assert.Contains(
                "operation=prepare-equipment-resources-get",
                error,
                StringComparison.Ordinal
            );
            Assert.Contains("failure=InvalidArguments", error, StringComparison.Ordinal);
        }
        finally
        {
            Console.SetError(originalError);
        }
    }

    [Theory]
    [InlineData()]
    [InlineData("prepare-equipment-resources-get")]
    [InlineData("prepare-equipment-resources-get", "--env-file")]
    [InlineData("prepare-equipment-resources-get", "--env-file", "./.env", "--extra")]
    [InlineData("prepare-equipment-resources-get", "--env-file", "--refresh")]
    [InlineData("prepare-equipment-resources-get", "--refresh", "./.env")]
    [InlineData("prepare-equipment-resources-get", "--settings-file", "./.env")]
    [InlineData("prepare-equipment-resources-get", "--env-file", " ")]
    [InlineData("select-equipment-resources-get", "activate")]
    [InlineData("select-equipment-resources-get", "rollback")]
    public async Task Rejects_invalid_extra_or_unsupported_arguments_with_exit_code_2(
        params string[] args
    )
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var invoked = false;

        var exit = await EquipmentResourcesGetCommands.RunPrepareAsync(
            args,
            (_, _) =>
            {
                invoked = true;
                return Task.FromResult(
                    new EquipmentResourcesGetPrepareResult(
                        "bbget_secret",
                        "gen_secret",
                        "bbgetr_secret",
                        EquipmentResourcesGetGuard.TargetSchemaSha256,
                        EquipmentResourcesGetGuard.TargetFixtureSha256,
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
            $"operation={EquipmentResourcesGetCommands.PrepareCommand}",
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

        var exit = await EquipmentResourcesGetCommands.RunPrepareAsync(
            [EquipmentResourcesGetCommands.PrepareCommand, "--env-file", "./.env"],
            (envFile, _) =>
            {
                Assert.Equal("./.env", envFile);
                return Task.FromResult(
                    new EquipmentResourcesGetPrepareResult(
                        "bbget_secret_db_name",
                        "secret_gen_id",
                        "bbgetr_secret_role",
                        EquipmentResourcesGetGuard.TargetSchemaSha256,
                        EquipmentResourcesGetGuard.TargetFixtureSha256,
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
            $"operation={EquipmentResourcesGetCommands.PrepareCommand}",
            output,
            StringComparison.Ordinal
        );
        Assert.Contains("profile=equipment-resources-v1", output, StringComparison.Ordinal);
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
            EquipmentResourcesGetCommands.PrepareCommand,
            "provision",
            "DatabaseError",
            "28P01",
            pgEx
        );

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await EquipmentResourcesGetCommands.RunPrepareAsync(
            [EquipmentResourcesGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) => Task.FromException<EquipmentResourcesGetPrepareResult>(opEx),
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
    [InlineData("prepare-session-analysis-get", "validate-a", "LiveIdentityMismatch", "42501")]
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

        var exit = await EquipmentResourcesGetCommands.RunPrepareAsync(
            [EquipmentResourcesGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) => Task.FromException<EquipmentResourcesGetPrepareResult>(opEx),
            stdout,
            stderr
        );

        Assert.Equal(1, exit);
        Assert.Empty(stdout.ToString());
        var expected = ActualResultGetOperationException.FormatSafeDiagnostic(
            EquipmentResourcesGetCommands.PrepareCommand,
            stage,
            failureKind,
            sqlState
        );
        var error = stderr.ToString().TrimEnd('\r', '\n');
        Assert.Equal(expected, error);
        Assert.DoesNotContain(foreignOperation, error, StringComparison.Ordinal);
        Assert.DoesNotContain(innerSecret, error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_exception_output_redacts_raw_message_and_secrets()
    {
        const string secret = "postgres://admin:very-secret@host/db";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = await EquipmentResourcesGetCommands.RunPrepareAsync(
            [EquipmentResourcesGetCommands.PrepareCommand, "--env-file", "./.env"],
            (_, _) =>
                Task.FromException<EquipmentResourcesGetPrepareResult>(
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
