using BrewBotApp.TestSupport.Postgres;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class OwnedDatabaseLeaseCleanupTests
{
    [Fact]
    public async Task Each_cleanup_step_runs_and_lock_release_runs_after_an_earlier_disposal_fails()
    {
        var migrationDisposed = false;
        var resourcesCleaned = false;
        var lockReleased = false;

        var findings = await OwnedDatabaseLease.RunCleanupStepsAsync(
            () => ValueTask.FromException(new InvalidOperationException("runtime failure")),
            () => { migrationDisposed = true; return ValueTask.CompletedTask; },
            () => { resourcesCleaned = true; return Task.CompletedTask; },
            () => lockReleased = true,
            TimeSpan.FromSeconds(1));

        Assert.True(migrationDisposed);
        Assert.True(resourcesCleaned);
        Assert.True(lockReleased);
        Assert.Contains(findings, finding => finding.Resource == "runtime-pool" && finding.Outcome == "failed");
    }

    [Fact]
    public async Task Hung_disposal_times_out_and_does_not_block_other_cleanup_steps()
    {
        var migrationDisposed = false;
        var resourcesCleaned = false;
        var lockReleased = false;

        var findings = await OwnedDatabaseLease.RunCleanupStepsAsync(
            () => new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan)),
            () => { migrationDisposed = true; return ValueTask.CompletedTask; },
            () => { resourcesCleaned = true; return Task.CompletedTask; },
            () => lockReleased = true,
            TimeSpan.FromMilliseconds(50));

        Assert.True(migrationDisposed);
        Assert.True(resourcesCleaned);
        Assert.True(lockReleased);
        Assert.Contains(findings, finding => finding.Resource == "runtime-pool" && finding.ReasonCode == "CleanupTimeout");
    }

    [Fact]
    public async Task Aggregate_resource_cleanup_errors_keep_each_safe_resource_reason()
    {
        var findings = await OwnedDatabaseLease.RunCleanupStepsAsync(
            () => ValueTask.CompletedTask,
            () => ValueTask.CompletedTask,
            () => Task.FromException(new AggregateException(
                new InvalidOperationException("database:OwnershipMismatch:"),
                new InvalidOperationException("role:PostgresError:2BP01"))),
            () => { },
            TimeSpan.FromSeconds(1));

        Assert.Contains(findings, finding => finding.Resource == "database" && finding.ReasonCode == "OwnershipMismatch");
        Assert.Contains(findings, finding => finding.Resource == "role" && finding.SqlState == "2BP01");
    }
}
