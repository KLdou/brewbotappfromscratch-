using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureMaintenanceExtraTests
{
    [Fact]
    public void Baseline_rejects_consistently_zero_live_and_configured_oids()
    {
        var entry = BrewPlanFixtureMaintenanceGuardTests.Entry() with
        {
            DatabaseOid = 0,
            ReaderRoleOid = 0,
        };
        var settings = ReadTestDatabaseSettings.Create(
            BrewPlanFixtureMaintenanceGuardTests.Connection(),
            entry.Generation,
            0,
            0,
            entry.ServerIdentity,
            entry.OwnershipNonce
        );
        var marker = $"BrewBotAppRead:v1:{entry.Generation}:{entry.OwnershipNonce}";
        var ownership = new EquipmentFixtureOwnershipSnapshot(
            entry.DatabaseName,
            0,
            entry.ReaderRoleName,
            0,
            entry.ServerIdentity,
            marker,
            marker
        );

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                settings,
                entry,
                ownership,
                "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b"
            )
        );
    }

    [Fact]
    public void Baseline_rejects_a_malformed_nonce_shared_by_every_identity_source()
    {
        var entry = BrewPlanFixtureMaintenanceGuardTests.Entry() with { OwnershipNonce = "short" };
        var settings = ReadTestDatabaseSettings.Create(
            BrewPlanFixtureMaintenanceGuardTests.Connection(),
            entry.Generation,
            entry.DatabaseOid,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce
        );
        var marker = $"BrewBotAppRead:v1:{entry.Generation}:{entry.OwnershipNonce}";
        var ownership = new EquipmentFixtureOwnershipSnapshot(
            entry.DatabaseName,
            entry.DatabaseOid,
            entry.ReaderRoleName,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            marker,
            marker
        );

        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateBaseline(
                settings,
                entry,
                ownership,
                "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b"
            )
        );
    }

    [Fact]
    public void Evidence_path_rejects_a_reparse_point_before_following_it()
    {
        var repositoryRoot = Path.GetFullPath(Directory.GetCurrentDirectory());
        var allowed = Path.Combine(repositoryRoot, ".artifacts", "brew-plan-fixtures-01");
        var id = Guid.NewGuid().ToString("N");
        var outside = Path.Combine(repositoryRoot, ".artifacts", "brew-plan-reparse-test-" + id);
        var link = Path.Combine(allowed, "link-" + id);
        Directory.CreateDirectory(allowed);
        Directory.CreateDirectory(outside);
        try
        {
            try
            {
                Directory.CreateSymbolicLink(link, outside);
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
            catch (PlatformNotSupportedException)
            {
                return;
            }
            catch (IOException)
            {
                Console.WriteLine(
                    "The current Windows token cannot create a directory reparse point; the path guard remains covered by direct ancestor and boundary checks."
                );
                return;
            }

            Assert.Throws<InvalidOperationException>(() =>
                BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
                    Path.Combine(link, "run"),
                    repositoryRoot,
                    true
                )
            );
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            if (Directory.Exists(outside))
            {
                Directory.Delete(outside);
            }
        }
    }
}
