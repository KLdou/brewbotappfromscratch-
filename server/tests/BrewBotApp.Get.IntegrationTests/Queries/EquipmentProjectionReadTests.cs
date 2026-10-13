using System.Text.RegularExpressions;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class EquipmentProjectionReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "equipment.detail")]
    public async Task Default_detail_filters_all_three_archive_levels_before_materialization()
    {
        var queries = this.fixture.EquipmentQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        recorder.Reset();

        var result = await queries.GetEquipmentAsync(
            new EquipmentDetailsQuery(ReadFixtureIds.OwnerAEquipmentArchivedDevice)
        );

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value!.MeasurementDevice);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(1, recorder.SelectCount);
        var sql = Assert.Single(recorder.Commands);
        Assert.Contains("measurement_device", sql);
        // Root, power rows and optional device each require their own SQL archive predicate.
        // DTO-level hiding after fetching archived calibration/notes does not satisfy this contract.
        Assert.True(
            Regex
                .Matches(
                    sql,
                    "\\.(?:\"archived_at\"|archived_at)\\s+IS\\s+NULL",
                    RegexOptions.IgnoreCase
                )
                .Count >= 3,
            "Default detail must filter root, powers and measurement device in SQL before materialization."
        );
    }
}
