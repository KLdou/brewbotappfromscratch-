namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class SessionAnalysisGetCommands
{
    public const string PrepareCommand = "prepare-session-analysis-get";

    public static async Task<int> RunPrepareAsync(
        string[] args,
        Func<string, CancellationToken, Task<SessionAnalysisGetPrepareResult>>? executePrepare =
            null,
        TextWriter? stdout = null,
        TextWriter? stderr = null,
        CancellationToken cancellationToken = default
    )
    {
        var outWriter = stdout ?? Console.Out;
        var errWriter = stderr ?? Console.Error;

        if (!TryParsePrepareArgs(args, out var envFile))
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    PrepareCommand,
                    "arguments",
                    "InvalidArguments"
                )
            );
            return 2;
        }

        try
        {
            var runner = executePrepare ?? DefaultExecutePrepareAsync;
            var result = await runner(envFile!, cancellationToken);
            await outWriter.WriteLineAsync(
                $"operation={PrepareCommand} stage=completed profile={SessionAnalysisGetGuard.TargetProfileId} schema={result.SchemaSha256} fixture={result.FixtureSha256} reused={result.ReusedExisting} verified=true"
            );
            return 0;
        }
        catch (ActualResultGetOperationException ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    PrepareCommand,
                    ex.Stage,
                    ex.FailureKind,
                    ex.SqlState
                )
            );
            return 1;
        }
        catch (Exception ex)
        {
            await errWriter.WriteLineAsync(
                ActualResultGetOperationException.FormatSafeDiagnostic(
                    PrepareCommand,
                    "execute",
                    "OperationFailed",
                    ActualResultGetOperationException.TryExtractSqlState(ex)
                )
            );
            return 1;
        }
    }

    private static async Task<SessionAnalysisGetPrepareResult> DefaultExecutePrepareAsync(
        string requestedEnvFile,
        CancellationToken cancellationToken
    )
    {
        var paths = SessionAnalysisGetPaths.ForRepositoryRoot(
            SessionAnalysisGetPaths.FindRepositoryRoot()
        );
        var reader = new ActualResultGetReader();
        var seed = new SessionAnalysisGetSeed();

        return await SessionAnalysisGetMaintenance.PrepareAsync(
            paths,
            requestedEnvFile,
            reader,
            seed,
            async (request, ct) =>
            {
                var provisioner = new ReadTestDatabaseProvisioner(
                    request.AdminSettings,
                    request.ExpectedManifest,
                    request.TargetSettingsPathB,
                    request.RegistryDirectory,
                    fixtureProfileId: request.FixtureProfileId,
                    seedAction: (context, adminConn, token) =>
                        seed.SeedAllAsync(context, adminConn, token),
                    expectedServerIdentity: request.ExpectedServerIdentity,
                    skipBroadRecovery: request.SkipBroadRecovery,
                    acquireLifecycleLock: request.AcquireLifecycleLock,
                    onReadyBeforePublish: request.OnReadyBeforePublish
                );

                return await provisioner.PrepareAsync(request.Refresh, ct);
            },
            cancellationToken: cancellationToken
        );
    }

    private static bool TryParsePrepareArgs(string[] args, out string? envFile)
    {
        envFile = null;
        if (args is null || args.Length != 3)
        {
            return false;
        }

        if (
            !string.Equals(args[0], PrepareCommand, StringComparison.Ordinal)
            || !string.Equals(args[1], "--env-file", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(args[2])
            || args[2].StartsWith("--", StringComparison.Ordinal)
        )
        {
            return false;
        }

        envFile = args[2];
        return true;
    }
}
