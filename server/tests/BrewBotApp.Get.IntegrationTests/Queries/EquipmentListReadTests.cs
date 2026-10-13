using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class EquipmentListReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Owner_list_has_exact_visibility_and_stable_order()
    {
        foreach (
            var (archived, expected) in new[]
            {
                (false, "1,2,3,4,5,6,7,8,9"),
                (true, "10,1,2,3,4,5,6,7,8,9"),
            }
        )
        {
            var page = await this.ReadAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(IncludeArchived: archived)
            );
            AssertIds(expected, page);
            Assert.Equal(archived ? 10 : 9, page.TotalRows);
            Assert.False(page.HasMore);
            Assert.Equal(new EquipmentListQuery(IncludeArchived: archived), page.Query);
            if (archived)
            {
                Assert.Equal(
                    DateTimeOffset.Parse("2026-10-12T12:00:00Z"),
                    page.Items[0].ArchivedAt
                );
            }
            else
            {
                Assert.All(page.Items, item => Assert.Null(item.ArchivedAt));
            }
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Other_owner_same_name_is_isolated_and_empty_owner_has_empty_page()
    {
        var page = await this.ReadAsync(ReadFixtureIds.OwnerB, new EquipmentListQuery());
        AssertIds("11,12", page);
        Assert.Equal(2, page.TotalRows);
        Assert.Equal("Fixture Kettle A", page.Items[0].Name);
        var empty = await this.ReadAsync(
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            new EquipmentListQuery()
        );
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalRows);
        Assert.False(empty.HasMore);
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Kind_filters_use_canonical_spelling_and_exact_groups()
    {
        foreach (
            var (input, normalized, expected) in new[]
            {
                (" kettle ", "Kettle", "1,2"),
                ("FERMENTER", "Fermenter", "3"),
                ("Mill", "Mill", "4"),
                ("Chiller", "Chiller", "5"),
                ("temperaturecontroller", "TemperatureController", "6"),
                ("MeasuringDevice", "MeasuringDevice", "7,8"),
                ("Other", "Other", "9"),
            }
        )
        {
            var page = await this.ReadAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(Kind: input)
            );
            AssertIds(expected, page);
            Assert.Equal(page.Items.Count, page.TotalRows);
            Assert.Equal(normalized, page.Query.Kind);
            Assert.All(page.Items, item => Assert.Equal(normalized, item.Kind));
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Technical_status_is_independent_of_archive()
    {
        foreach (
            var (input, normalized, expected) in new[]
            {
                (" unknown ", "Unknown", "2,5,8,9"),
                ("SERVICEABLE", "Serviceable", "1,6,7"),
                ("Faulty", "Faulty", "3"),
                ("maintenance", "Maintenance", "4"),
            }
        )
        {
            var page = await this.ReadAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(OperationalStatus: input)
            );
            AssertIds(expected, page);
            Assert.Equal(page.Items.Count, page.TotalRows);
            Assert.Equal(normalized, page.Query.OperationalStatus);
            Assert.All(page.Items, item => Assert.Equal(normalized, item.OperationalStatus));
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Name_search_is_case_insensitive_literal_and_does_not_search_notes()
    {
        foreach (
            var (text, expected) in new[]
            {
                ("  fIxTuRe KeTtLe A  ", "1"),
                ("%", "9"),
                ("_", "9"),
                ("!", "9"),
                ("\\", "9"),
                ("%_!\\", "9"),
                ("Primary brew kettle notes", ""),
                ("Temperature controller communication fault", ""),
                ("' OR 1=1 --", ""),
            }
        )
        {
            var page = await this.ReadAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(Text: text)
            );
            AssertIds(expected, page);
            Assert.Equal(page.Items.Count, page.TotalRows);
            Assert.Equal(text.Trim(), page.Query.Text);
            Assert.False(page.HasMore);
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Filters_combine_with_and_and_archive_inclusion()
    {
        var page = await this.ReadAsync(
            ReadFixtureIds.OwnerA,
            new EquipmentListQuery(" fixture ", " kettle ", " serviceable ", true)
        );
        AssertIds("10,1", page);
        Assert.Equal(2, page.TotalRows);
        var empty = await this.ReadAsync(
            ReadFixtureIds.OwnerA,
            new EquipmentListQuery("fixture", "Kettle", "Faulty", true)
        );
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalRows);
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Paging_preserves_count_tie_order_and_overflow_safe_has_more()
    {
        foreach (
            var (offset, limit, ids, hasMore) in new[]
            {
                (0, 1, "1", true),
                (1, 1, "2", true),
                (2, 2, "3,4", true),
                (8, 2, "9", false),
                (9, 2, "", false),
                (int.MaxValue, 200, "", false),
            }
        )
        {
            var page = await this.ReadAsync(
                ReadFixtureIds.OwnerA,
                new EquipmentListQuery(Offset: offset, Limit: limit)
            );
            AssertIds(ids, page);
            Assert.Equal(9, page.TotalRows);
            Assert.Equal(hasMore, page.HasMore);
        }
    }

    [Fact]
    [Trait("GetScenario", "equipment.list")]
    public async Task Summary_preserves_saved_precise_capacities_and_unknowns()
    {
        var page = await this.ReadAsync(
            ReadFixtureIds.OwnerA,
            new EquipmentListQuery(Kind: "Kettle")
        );
        var known = page.Items[0];
        Assert.Equal(EquipmentId(1), known.EquipmentId);
        Assert.Equal(40000m, known.CapacityMl);
        Assert.Equal(10000m, known.WorkingMinMl);
        Assert.Equal(25000.5m, known.WorkingRecommendedMl);
        Assert.Equal(35000m, known.WorkingMaxMl);
        Assert.Equal(30000m, known.FermentationMaxMl);
        Assert.Null(known.StatusNote);
        Assert.Equal(DateTimeOffset.Parse("2026-10-11T12:00:00Z"), known.CreatedAt);
        Assert.Equal(DateTimeOffset.Parse("2026-10-11T12:20:00Z"), known.UpdatedAt);
        var unknown = page.Items[1];
        Assert.Equal("Unknown", unknown.OperationalStatus);
        Assert.Null(unknown.CapacityMl);
        Assert.Null(unknown.WorkingMinMl);
        Assert.Null(unknown.WorkingRecommendedMl);
        Assert.Null(unknown.WorkingMaxMl);
        Assert.Null(unknown.FermentationMaxMl);
    }

    private async Task<EquipmentPage> ReadAsync(Guid owner, EquipmentListQuery query)
    {
        var queries = this.fixture.EquipmentQueriesFor(owner, out var recorder, out var context);
        recorder.Reset();
        var result = await queries.ListEquipmentAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.InRange(recorder.SelectCount, 1, 2);
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.All(
            recorder.Commands,
            command =>
            {
                Assert.DoesNotContain("equipment_power", command);
                Assert.DoesNotContain("measurement_device", command);
                Assert.DoesNotContain("equipment_performance", command);
                Assert.DoesNotContain("metadata", command);
            }
        );
        return Assert.IsType<EquipmentPage>(result.Value);
    }

    private static void AssertIds(string expected, EquipmentPage page) =>
        Assert.Equal(
            expected.Length == 0
                ? []
                : expected.Split(',').Select(value => EquipmentId(int.Parse(value))).ToArray(),
            page.Items.Select(item => item.EquipmentId)
        );

    internal static Guid EquipmentId(int value) =>
        Guid.Parse($"0000000c-0000-0000-0000-{value:D12}");
}
