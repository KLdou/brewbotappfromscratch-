// Requirement-driven composition tests; core factories/encoders were accepted independently.
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureProfileDataTests
{
    [Fact]
    public void Candidate_composes_old_and_additional_facts_without_duplicate_tables()
    {
        var tables = BrewPlanFixtureProfileData.ComputeTableManifests();

        Assert.Equal(18, tables.Count);
        Assert.Equal(18, tables.Select(table => table.TableName).Distinct().Count());
        Assert.Equal(10, Assert.Single(tables, table => table.TableName == "brew_plan").RowCount);
        Assert.Equal(
            12,
            Assert.Single(tables, table => table.TableName == "brew_plan_revision").RowCount
        );
        Assert.Equal(
            16,
            Assert.Single(tables, table => table.TableName == "brew_plan_ingredient").RowCount
        );
        Assert.Equal(
            10,
            Assert.Single(tables, table => table.TableName == "brew_plan_step").RowCount
        );
        Assert.Equal(5, Assert.Single(tables, table => table.TableName == "brew_session").RowCount);
    }

    [Fact]
    public void Candidate_preserves_every_unaffected_baseline_table_hash()
    {
        var baseline = ReadFixtureData.ComputeTableManifests();
        var candidate = BrewPlanFixtureProfileData.ComputeTableManifests();
        var changedNames = new[] { "brew_plan", "brew_plan_revision", "brew_plan_ingredient" };
        var unchanged = baseline.Where(table => !changedNames.Contains(table.TableName)).ToArray();

        Assert.Equal(13, unchanged.Length);
        foreach (var expected in unchanged)
        {
            Assert.Equal(
                expected,
                Assert.Single(candidate, table => table.TableName == expected.TableName)
            );
        }
        Assert.Equal(baseline, ReadFixtureData.ComputeTableManifests());
    }

    [Fact]
    public void Plan_hash_includes_baseline_rows_using_full_scalar_encoding()
    {
        var encodedRows = ReadFixtureData
            .CreateBrewPlans()
            .Concat(BrewPlanReadFixtureData.CreateBrewPlans())
            .Select(BrewPlanReadFixtureData.EncodeBrewPlan);
        var expected = HashNewlineRows(encodedRows);
        var actual = Assert.Single(
            BrewPlanFixtureProfileData.ComputeTableManifests(),
            table => table.TableName == "brew_plan"
        );

        Assert.Equal(expected, actual.ContentSha256);
        Assert.NotEqual(
            Assert
                .Single(
                    ReadFixtureData.ComputeTableManifests(),
                    table => table.TableName == "brew_plan"
                )
                .ContentSha256,
            actual.ContentSha256
        );
    }

    [Fact]
    public void Revision_hash_includes_both_old_rows_and_every_additional_revision()
    {
        var rows = ReadFixtureData
            .CreateBrewPlanRevisions()
            .Concat(BrewPlanReadFixtureData.CreateBrewPlanRevisions())
            .Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision);

        Assert.Equal(
            HashNewlineRows(rows),
            Assert
                .Single(
                    BrewPlanFixtureProfileData.ComputeTableManifests(),
                    table => table.TableName == "brew_plan_revision"
                )
                .ContentSha256
        );
    }

    [Fact]
    public void Ingredient_hash_includes_all_six_old_ingredients()
    {
        var rows = ReadFixtureData
            .CreateBrewPlanIngredients()
            .Concat(BrewPlanReadFixtureData.CreateBrewPlanIngredients())
            .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient);

        Assert.Equal(
            HashNewlineRows(rows),
            Assert
                .Single(
                    BrewPlanFixtureProfileData.ComputeTableManifests(),
                    table => table.TableName == "brew_plan_ingredient"
                )
                .ContentSha256
        );
    }

    [Fact]
    public void Steps_and_sessions_keep_the_accepted_core_hashes()
    {
        var candidate = BrewPlanFixtureProfileData.ComputeTableManifests();
        foreach (
            var expected in BrewPlanReadFixtureData
                .ComputeAdditionalTableManifests()
                .Where(table => table.TableName is "brew_plan_step" or "brew_session")
        )
        {
            Assert.Equal(
                expected,
                Assert.Single(candidate, table => table.TableName == expected.TableName)
            );
        }
    }

    [Theory]
    [InlineData("brew_plan", 10)]
    [InlineData("brew_plan_revision", 12)]
    [InlineData("brew_plan_ingredient", 16)]
    [InlineData("brew_plan_step", 10)]
    [InlineData("brew_session", 5)]
    public void Combined_factories_include_every_saved_scalar_and_row_once(string table, int count)
    {
        var actual = EncodeCombinedRows(table)
            .OrderBy(row => row, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(count, actual.Length);
        Assert.Equal(count, actual.Distinct(StringComparer.Ordinal).Count());
        var expected = EncodeAcceptedRows(table)
            .OrderBy(row => row, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("brew_plan")]
    [InlineData("brew_plan_revision")]
    [InlineData("brew_plan_ingredient")]
    [InlineData("brew_plan_step")]
    [InlineData("brew_session")]
    public void Combined_factories_do_not_share_mutable_rows_between_calls(string table)
    {
        var before = EncodeCombinedRows(table).ToArray();
        Assert.NotEmpty(before);
        switch (table)
        {
            case "brew_plan":
                BrewPlanFixtureProfileData.CreateBrewPlans()[0].Name = "Changed by one caller";
                break;
            case "brew_plan_revision":
                BrewPlanFixtureProfileData.CreateBrewPlanRevisions()[0].NameSnapshot =
                    "Changed by one caller";
                break;
            case "brew_plan_ingredient":
                BrewPlanFixtureProfileData.CreateBrewPlanIngredients()[0].Amount = 999999m;
                break;
            case "brew_plan_step":
                BrewPlanFixtureProfileData.CreateBrewPlanSteps()[0].Name = "Changed by one caller";
                break;
            case "brew_session":
                BrewPlanFixtureProfileData.CreateBrewSessions()[0].InternalNotes =
                    "Changed by one caller";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(table));
        }
        Assert.Equal(before, EncodeCombinedRows(table));
        Assert.Equal(
            EncodeAcceptedRows(table).OrderBy(row => row, StringComparer.Ordinal),
            EncodeCombinedRows(table).OrderBy(row => row, StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Table_manifests_are_stable_and_have_ordinal_unique_order()
    {
        var first = BrewPlanFixtureProfileData.ComputeTableManifests();
        Assert.Equal(18, first.Count);
        Assert.Equal(first, BrewPlanFixtureProfileData.ComputeTableManifests());
        Assert.Equal(
            first.Select(table => table.TableName).OrderBy(name => name, StringComparer.Ordinal),
            first.Select(table => table.TableName)
        );
        Assert.All(first, table => Assert.Matches("^[0-9a-f]{64}$", table.ContentSha256));
    }

    private static IEnumerable<string> EncodeCombinedRows(string table) =>
        table switch
        {
            "brew_plan" => BrewPlanFixtureProfileData
                .CreateBrewPlans()
                .Select(BrewPlanReadFixtureData.EncodeBrewPlan),
            "brew_plan_revision" => BrewPlanFixtureProfileData
                .CreateBrewPlanRevisions()
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision),
            "brew_plan_ingredient" => BrewPlanFixtureProfileData
                .CreateBrewPlanIngredients()
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient),
            "brew_plan_step" => BrewPlanFixtureProfileData
                .CreateBrewPlanSteps()
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanStep),
            "brew_session" => BrewPlanFixtureProfileData
                .CreateBrewSessions()
                .Select(BrewPlanReadFixtureData.EncodeBrewSession),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };

    private static IEnumerable<string> EncodeAcceptedRows(string table) =>
        table switch
        {
            "brew_plan" => ReadFixtureData
                .CreateBrewPlans()
                .Concat(BrewPlanReadFixtureData.CreateBrewPlans())
                .Select(BrewPlanReadFixtureData.EncodeBrewPlan),
            "brew_plan_revision" => ReadFixtureData
                .CreateBrewPlanRevisions()
                .Concat(BrewPlanReadFixtureData.CreateBrewPlanRevisions())
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision),
            "brew_plan_ingredient" => ReadFixtureData
                .CreateBrewPlanIngredients()
                .Concat(BrewPlanReadFixtureData.CreateBrewPlanIngredients())
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient),
            "brew_plan_step" => BrewPlanReadFixtureData
                .CreateBrewPlanSteps()
                .Select(BrewPlanReadFixtureData.EncodeBrewPlanStep),
            "brew_session" => BrewPlanReadFixtureData
                .CreateBrewSessions()
                .Select(BrewPlanReadFixtureData.EncodeBrewSession),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };

    private static string HashNewlineRows(IEnumerable<string> rows)
    {
        return Convert
            .ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(
                        string.Join("\n", rows.OrderBy(row => row, StringComparer.Ordinal))
                    )
                )
            )
            .ToLowerInvariant();
    }
}
