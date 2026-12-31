namespace BrewBotApp.Api;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        _ = args;
        return await Program
            .RunAsync(Environment.GetEnvironmentVariable, Console.Error)
            .ConfigureAwait(false);
    }

    internal static async Task<int> RunAsync(
        Func<string, string?> getEnvironmentVariable,
        TextWriter errorWriter
    )
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(errorWriter);

        var parseResult = TelegramHostConfigParser.Parse(getEnvironmentVariable);
        if (!parseResult.IsSuccess)
        {
            await errorWriter.WriteLineAsync(parseResult.Diagnostic).ConfigureAwait(false);
            return parseResult.ExitCode;
        }

        try
        {
            await using var app = TelegramHostBuilder.BuildProductionApp(parseResult.Settings!);
            await app.RunAsync().ConfigureAwait(false);
            return 0;
        }
        catch (Exception)
        {
            await errorWriter
                .WriteLineAsync(TelegramHostConfigParser.StartupFailedDiagnostic)
                .ConfigureAwait(false);
            return 1;
        }
    }
}
