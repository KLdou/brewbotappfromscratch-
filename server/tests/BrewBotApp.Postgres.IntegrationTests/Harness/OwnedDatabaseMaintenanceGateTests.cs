using System.Diagnostics;
using BrewBotApp.TestSupport.Postgres;
using Xunit;

namespace BrewBotApp.Postgres.IntegrationTests.Harness;

public sealed class OwnedDatabaseMaintenanceGateTests
{
    [Fact]
    public async Task Cross_process_maintenance_gate_times_out_cancels_and_reacquires_after_holder_dies_without_deleting_lock_file()
    {
        var serverIdentity = $"isolated-maintenance-gate-test-{Guid.NewGuid():N}";
        var gatePath = OwnedDatabaseMaintenanceGate.GetGatePath(serverIdentity);
        var process = StartGateHolder(serverIdentity);
        try
        {
            var ready = await process
                .StandardOutput.ReadLineAsync()
                .WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal("gate-held", ready);
            Assert.True(File.Exists(gatePath));

            await Assert.ThrowsAnyAsync<TimeoutException>(() =>
                OwnedDatabaseMaintenanceGate.AcquireForTestAsync(
                    serverIdentity,
                    TimeSpan.FromMilliseconds(400),
                    TimeSpan.FromMilliseconds(50),
                    CancellationToken.None
                )
            );
            using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(250)))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    OwnedDatabaseMaintenanceGate.AcquireForTestAsync(
                        serverIdentity,
                        TimeSpan.FromSeconds(10),
                        TimeSpan.FromMilliseconds(50),
                        cancellation.Token
                    )
                );
            }

            Assert.False(process.HasExited);
            Assert.True(File.Exists(gatePath));
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

            await using var acquired = await OwnedDatabaseMaintenanceGate.AcquireForTestAsync(
                serverIdentity,
                TimeSpan.FromSeconds(5),
                TimeSpan.FromMilliseconds(50),
                CancellationToken.None
            );
            Assert.True(File.Exists(gatePath));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            process.Dispose();
        }
    }

    private static Process StartGateHolder(string serverIdentity)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = Directory.GetCurrentDirectory(),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        process.StartInfo.ArgumentList.Add(typeof(OwnedDatabaseLease).Assembly.Location);
        process.StartInfo.ArgumentList.Add("hold-maintenance-gate");
        process.StartInfo.ArgumentList.Add(serverIdentity);
        Assert.True(process.Start());
        return process;
    }
}
