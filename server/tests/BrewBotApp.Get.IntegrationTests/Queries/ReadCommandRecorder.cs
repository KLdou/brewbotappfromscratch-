using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class ReadCommandRecorder : DbCommandInterceptor
{
    private readonly List<string> commands = [];
    private int selectCount;
    private int writeCount;

    public IReadOnlyList<string> Commands => this.commands;
    public int SelectCount => this.selectCount;
    public int WriteCount => this.writeCount;

    public void Reset()
    {
        this.commands.Clear();
        this.selectCount = 0;
        this.writeCount = 0;
    }

    public void AssertZeroMutations()
    {
        Assert.Equal(0, this.writeCount);
        foreach (var cmd in this.commands)
        {
            var trimmed = cmd.TrimStart();
            Assert.False(
                trimmed.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("ALTER", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("DROP", StringComparison.OrdinalIgnoreCase)
                    || trimmed.StartsWith("TRUNCATE", StringComparison.OrdinalIgnoreCase),
                $"Unexpected mutation command recorded: {cmd}"
            );
        }
    }

    private void Record(DbCommand command)
    {
        this.commands.Add(command.CommandText);
        var trimmed = command.CommandText.TrimStart();
        if (trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            Interlocked.Increment(ref this.selectCount);
        }
        else
        {
            Interlocked.Increment(ref this.writeCount);
        }
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        this.Record(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        this.Record(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        this.Record(command);
        return base.ScalarExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        this.Record(command);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    )
    {
        this.Record(command);
        return base.NonQueryExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        this.Record(command);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}
