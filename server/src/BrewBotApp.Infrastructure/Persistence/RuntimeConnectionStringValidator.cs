using Npgsql;

namespace BrewBotApp.Infrastructure.Persistence;

public static class RuntimeConnectionStringValidator
{
    private const int minPort = 1;
    private const int maxPort = 65535;

    public static bool IsValid(string? connectionString)
    {
        if (
            string.IsNullOrWhiteSpace(connectionString)
            || !string.Equals(connectionString, connectionString.Trim(), StringComparison.Ordinal)
            || connectionString.Contains('\0', StringComparison.Ordinal)
            || connectionString.Contains('\r', StringComparison.Ordinal)
            || connectionString.Contains('\n', StringComparison.Ordinal)
        )
        {
            return false;
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (Exception exception)
            when (exception is ArgumentException or FormatException or OverflowException)
        {
            return false;
        }

        if (
            string.IsNullOrWhiteSpace(builder.Host)
            || string.IsNullOrWhiteSpace(builder.Database)
            || string.IsNullOrWhiteSpace(builder.Username)
        )
        {
            return false;
        }

        return builder.Port >= RuntimeConnectionStringValidator.minPort
            && builder.Port <= RuntimeConnectionStringValidator.maxPort;
    }
}
