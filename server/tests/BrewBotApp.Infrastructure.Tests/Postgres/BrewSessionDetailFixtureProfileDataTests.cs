using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailFixtureProfileDataTests
{
    private static readonly string[][] physicalProperties =
    [
        "Id UserId Kind IdempotencyKey RequestHash Status SourceMessageId TargetPlanId TargetSessionId CandidateRecipeVersionId CandidateMeasurementRevisionId CandidateUsageRevisionId ExpiresAt CommittedAt ConfirmedPreviewHash ConfirmedAt ConfirmationSourceMessageId ConfirmationCallbackDigest ErrorCode CreatedAt UpdatedAt ConcurrencyVersion".Split(
            ' '
        ),
        "Id UserId BrewSessionId BrewPlanId PlanStepId ParentStepId Kind NameSnapshot Position Status EstimatedStartAt EstimatedEndAt ActualStartAt ActualEndAt ConfirmedAt Notes CreatedAt UpdatedAt ConcurrencyVersion PlanRevisionId".Split(
            ' '
        ),
        "Id UserId BrewSessionId BrewPlanId PlanIngredientId InventoryItemId CanonicalIngredientId StockMode CurrentRevisionId CreatedAt UpdatedAt ConcurrencyVersion PlanRevisionId".Split(
            ' '
        ),
        "Id UserId UsageId BrewSessionId RevisionNumber OperationId OriginalName CanonicalAtUseId Amount Unit IngredientKind ManufacturerName CountryOfOrigin Form CropYear AlphaAcidPercent ColorEbc ExtractPercent ExtractBasis MoisturePercent ConcentrationPercent ConcentrationBasis DensityGPerMl GrainState ValuationId OccurredAt IsVoid Notes CreatedAt".Split(
            ' '
        ),
    ];

    [Theory]
    [InlineData(0, "domain_operation", typeof(DomainOperationRow))]
    [InlineData(1, "brew_session_step", typeof(BrewSessionStepRow))]
    [InlineData(2, "brew_ingredient_usage", typeof(BrewIngredientUsageRow))]
    [InlineData(3, "brew_usage_revision", typeof(BrewUsageRevisionRow))]
    public void Codecs_cover_every_persisted_field_in_physical_order(
        int index,
        string table,
        Type type
    )
    {
        using var context = CreateContext();
        var properties = physicalProperties[index];
        var entity = context.Model.FindEntityType(type)!;
        Assert.Equal(table, entity.GetTableName());
        Assert.Equal(
            properties.Order(StringComparer.Ordinal),
            entity.GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal)
        );
        var row = Activator.CreateInstance(type)!;
        for (var i = 0; i < properties.Length; i++)
        {
            var property = type.GetProperty(properties[i])!;
            property.SetValue(
                row,
                CreateValue(
                    Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType,
                    i + 1
                )
            );
        }

        Assert.Equal(EncodeExpected(row, index), Encode(row, index));
        Assert.Throws<ArgumentNullException>(() => Encode(null!, index));
    }

    [Fact]
    public void Binary_confirmation_digest_distinguishes_null_empty_and_different_byte_values()
    {
        var operation = ReadFixtureData.CreateOperations()[0];
        List<string> encodings = [];
        foreach (var digest in new byte[]?[] { null, [], [0, 0xfe, 0xff], [0, 0xfe, 0x00] })
        {
            operation.ConfirmationCallbackDigest = digest;
            var encoded = BrewSessionDetailFixtureEncoder.EncodeOperation(operation);
            Assert.Equal(EncodeExpected(operation, 0), encoded);
            encodings.Add(encoded);
        }
        Assert.Equal(4, encodings.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Expected_manifest_preserves_twenty_one_predecessor_tables_and_adds_exact_data()
    {
        var predecessor = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        var operations = ReadFixtureData
            .CreateOperations()
            .Concat(BrewSessionDetailFixtureData.CreateOperations());
        var newTables = new[]
        {
            Manifest("domain_operation", operations, 0),
            Manifest("brew_session_step", BrewSessionDetailFixtureData.CreateSteps(), 1),
            Manifest("brew_ingredient_usage", BrewSessionDetailFixtureData.CreateUsages(), 2),
            Manifest("brew_usage_revision", BrewSessionDetailFixtureData.CreateRevisions(), 3),
        };
        var expected = predecessor
            .Where(t => t.TableName != "domain_operation")
            .Concat(newTables)
            .OrderBy(t => t.TableName, StringComparer.Ordinal);

        var actual = BrewSessionDetailFixtureProfileData.ComputeTableManifests();

        Assert.Equal(25, actual.Count);
        Assert.Equal(expected, actual);
        Assert.Equal(new long[] { 8, 3, 5, 6 }, newTables.Select(t => t.RowCount));
    }

    [Fact]
    public void Compose_hashes_actual_rows_including_missing_rows_and_ignores_input_order()
    {
        var predecessor = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        var operations = ReadFixtureData
            .CreateOperations()
            .Concat(BrewSessionDetailFixtureData.CreateOperations())
            .ToArray();
        var steps = BrewSessionDetailFixtureData.CreateSteps();
        var usages = BrewSessionDetailFixtureData.CreateUsages();
        var revisions = BrewSessionDetailFixtureData.CreateRevisions();
        var known = BrewSessionDetailFixtureProfileData.ComputeTableManifests();
        Assert.Equal(
            known,
            BrewSessionDetailFixtureProfileData.Compose(
                predecessor.Reverse().ToArray(),
                operations.Reverse(),
                steps.Reverse(),
                usages.Reverse(),
                revisions.Reverse()
            )
        );

        operations[0].ConfirmationCallbackDigest = [0x19, 0];
        usages[2].CurrentRevisionId = revisions[3].Id;
        var drift = BrewSessionDetailFixtureProfileData.Compose(
            predecessor,
            operations,
            [],
            usages,
            revisions
        );

        Assert.Equal(
            Manifest("domain_operation", operations, 0),
            Assert.Single(drift, x => x.TableName == "domain_operation")
        );
        Assert.Equal(
            Manifest("brew_ingredient_usage", usages, 2),
            Assert.Single(drift, x => x.TableName == "brew_ingredient_usage")
        );
        Assert.Equal(
            Manifest("brew_session_step", Array.Empty<BrewSessionStepRow>(), 1),
            Assert.Single(drift, x => x.TableName == "brew_session_step")
        );
        Assert.Equal(
            new[] { "brew_ingredient_usage", "brew_session_step", "domain_operation" },
            drift.Except(known).Select(t => t.TableName)
        );
    }

    [Fact]
    public void Compose_rejects_a_predecessor_with_missing_duplicate_or_candidate_tables()
    {
        var predecessor = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        var missing = predecessor.Where(t => t.TableName != "domain_operation").ToArray();
        var withoutWaterProfile = predecessor.Where(t => t.TableName != "water_profile").ToArray();
        var duplicated = withoutWaterProfile.Append(withoutWaterProfile[0]).ToArray();
        var candidate = withoutWaterProfile
            .Append(new ReadTableManifest("brew_session_step", 0, new string('0', 64)))
            .ToArray();

        foreach (var bad in new[] { missing, duplicated, candidate })
        {
            Assert.Throws<ArgumentException>(() =>
                BrewSessionDetailFixtureProfileData.Compose(bad, [], [], [], [])
            );
        }
    }

    [Fact]
    public void Compose_requires_all_five_inputs()
    {
        var predecessor = BrewPlanResourcesFixtureProfileData.ComputeTableManifests();
        Assert.Throws<ArgumentNullException>(() =>
            BrewSessionDetailFixtureProfileData.Compose(null!, [], [], [], [])
        );
        Assert.Throws<ArgumentNullException>(() =>
            BrewSessionDetailFixtureProfileData.Compose(predecessor, null!, [], [], [])
        );
        Assert.Throws<ArgumentNullException>(() =>
            BrewSessionDetailFixtureProfileData.Compose(predecessor, [], null!, [], [])
        );
        Assert.Throws<ArgumentNullException>(() =>
            BrewSessionDetailFixtureProfileData.Compose(predecessor, [], [], null!, [])
        );
        Assert.Throws<ArgumentNullException>(() =>
            BrewSessionDetailFixtureProfileData.Compose(predecessor, [], [], [], null!)
        );
    }

    [Theory]
    [InlineData(0, "domain_operation", typeof(DomainOperationRow))]
    [InlineData(1, "brew_session_step", typeof(BrewSessionStepRow))]
    [InlineData(2, "brew_ingredient_usage", typeof(BrewIngredientUsageRow))]
    [InlineData(3, "brew_usage_revision", typeof(BrewUsageRevisionRow))]
    public void Npgsql_translates_a_complete_untracked_scalar_select(
        int index,
        string table,
        Type type
    )
    {
        using var context = CreateContext();
        var query = Query(context, index);
        var sql = query.ToQueryString();
        var from = sql.IndexOf("FROM", StringComparison.Ordinal);
        Assert.True(from > 0);
        Assert.Contains("brew." + table, sql, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?i)\b(?:JOIN|WHERE|LIMIT|OFFSET)\b|SELECT\s+\*", sql);
        Assert.Single(Regex.Matches(sql, @"\bSELECT\b", RegexOptions.IgnoreCase).Cast<Match>());
        var entity = context.Model.FindEntityType(type)!;
        foreach (var name in physicalProperties[index])
        {
            var column = entity.FindProperty(name)!.GetColumnName();
            Assert.Matches(@"\b" + Regex.Escape(column!) + @"\b", sql[..from]);
        }

        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        var select = Assert.IsAssignableFrom<MethodCallExpression>(query.Expression);
        Assert.Equal("Select", select.Method.Name);
        var lambda = Assert.IsAssignableFrom<LambdaExpression>(
            Assert.IsAssignableFrom<UnaryExpression>(select.Arguments[1]).Operand
        );
        var initialization = Assert.IsAssignableFrom<MemberInitExpression>(lambda.Body);
        Assert.Equal(type, initialization.Type);
        Assert.Equal(
            physicalProperties[index].Order(StringComparer.Ordinal),
            initialization.Bindings.Select(b => b.Member.Name).Order(StringComparer.Ordinal)
        );
        foreach (var binding in initialization.Bindings)
        {
            var source = Assert.IsAssignableFrom<MemberExpression>(
                Assert.IsAssignableFrom<MemberAssignment>(binding).Expression
            );
            Assert.Equal(binding.Member.Name, source.Member.Name);
            Assert.Same(Assert.Single(lambda.Parameters), source.Expression);
        }
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Throws<ArgumentNullException>(() => Query(null!, index));
    }

    private static BrewBotDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );

    private static IQueryable Query(BrewBotDbContext db, int index) =>
        index switch
        {
            0 => BrewSessionDetailFixtureQueries.Operations(db),
            1 => BrewSessionDetailFixtureQueries.Steps(db),
            2 => BrewSessionDetailFixtureQueries.Usages(db),
            3 => BrewSessionDetailFixtureQueries.Revisions(db),
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };

    private static string Encode(object row, int index) =>
        index switch
        {
            0 => BrewSessionDetailFixtureEncoder.EncodeOperation((DomainOperationRow)row),
            1 => BrewSessionDetailFixtureEncoder.EncodeStep((BrewSessionStepRow)row),
            2 => BrewSessionDetailFixtureEncoder.EncodeUsage((BrewIngredientUsageRow)row),
            3 => BrewSessionDetailFixtureEncoder.EncodeRevision((BrewUsageRevisionRow)row),
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };

    private static object CreateValue(Type type, int number)
    {
        if (type == typeof(byte[]))
        {
            return new byte[] { 0x00, 0xfe, (byte)number };
        }
        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(2026, 10, 13, 12, number, 6, TimeSpan.FromHours(3));
        }
        if (type == typeof(Guid))
        {
            return new Guid(number, 0, 0, new byte[8]);
        }
        if (type == typeof(string))
        {
            return $"сырьё-{number}:\n\u001e🍺";
        }
        if (type == typeof(decimal))
        {
            return number + 0.125000m;
        }
        if (type == typeof(bool))
        {
            return true;
        }
        return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
    }

    private static string EncodeExpected(object row, int index) =>
        string.Join(
            '\u001e',
            physicalProperties[index]
                .Select(name => Frame(row.GetType().GetProperty(name)!.GetValue(row)))
        );

    private static string Frame(object? value)
    {
        if (value is null)
        {
            return "-1:";
        }
        var text = value switch
        {
            byte[] bytes => Convert.ToHexString(bytes).ToLowerInvariant(),
            DateTimeOffset time => time.ToUniversalTime()
                .ToString("O", CultureInfo.InvariantCulture),
            decimal number => number.ToString("G29", CultureInfo.InvariantCulture),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };
        return string.Create(CultureInfo.InvariantCulture, $"{text.Length}:{text}");
    }

    private static ReadTableManifest Manifest(string table, IEnumerable<object> rows, int index)
    {
        var encoded = rows.Select(row => EncodeExpected(row, index))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', encoded)));
        return new ReadTableManifest(
            table,
            encoded.LongLength,
            Convert.ToHexString(hash).ToLowerInvariant()
        );
    }
}
