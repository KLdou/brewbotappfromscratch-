using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

internal static class ActualResultFixtureIdentity
{
    internal const string InventoryHistorySchemaSha256 =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    internal const string InventoryHistoryFixtureSha256 =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

    internal const string ActualResultsSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";
    internal const string ActualResultsFixtureSha256 =
        "7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7";

    internal static bool IsVerifiedActualResultsProfile(ReadDatabaseIdentity? identity)
    {
        if (identity is null)
        {
            return false;
        }

        if (
            !string.Equals(
                identity.SchemaSha256,
                ActualResultsSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                identity.FixtureSha256,
                ActualResultsFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        var manifest = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.ActualResultsId)
            .LoadExpectedManifest();
        return string.Equals(
                manifest.SchemaSha256,
                ActualResultsSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                manifest.FixtureSha256,
                ActualResultsFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            );
    }

    internal static void AssertInventoryHistoryOrActualResultsProfileActive(
        ReadDatabaseIdentity? identity
    )
    {
        Assert.NotNull(identity);

        if (
            string.Equals(
                identity!.SchemaSha256,
                InventoryHistorySchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            && string.Equals(
                identity.FixtureSha256,
                InventoryHistoryFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            var manifest = ReadFixtureProfiles
                .Resolve(ReadFixtureProfiles.InventoryHistoryId)
                .LoadExpectedManifest();
            Assert.Equal(manifest.SchemaSha256, identity.SchemaSha256);
            Assert.Equal(manifest.FixtureSha256, identity.FixtureSha256);
            Assert.Equal(InventoryHistoryFixtureSha256, identity.FixtureSha256);
            return;
        }

        if (IsVerifiedActualResultsProfile(identity))
        {
            var manifest = ReadFixtureProfiles
                .Resolve(ReadFixtureProfiles.ActualResultsId)
                .LoadExpectedManifest();
            Assert.Equal(manifest.SchemaSha256, identity.SchemaSha256);
            Assert.Equal(manifest.FixtureSha256, identity.FixtureSha256);
            Assert.Equal(ActualResultsFixtureSha256, identity.FixtureSha256);
            return;
        }

        Assert.Fail(
            "A verified inventory-history-v1 or actual-results-v1 fixture profile and schema are required."
        );
    }
}
