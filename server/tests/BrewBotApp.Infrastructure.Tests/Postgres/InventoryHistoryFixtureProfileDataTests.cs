using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class InventoryHistoryFixtureProfileDataTests
{
    private const string expectedPredecessorOperationsSha256 =
        "e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b";

    private const string expectedLedgerSha256 =
        "6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1";

    private static readonly string[] transactionPropertyNames =
    [
        "Id",
        "UserId",
        "InventoryItemId",
        "OperationId",
        "LineNumber",
        "Kind",
        "AmountDelta",
        "CorrectionOfId",
        "OccurredAt",
        "Reason",
        "CreatedAt",
    ];

    private static readonly string[] transactionColumnNames =
    [
        "id",
        "user_id",
        "inventory_item_id",
        "operation_id",
        "line_number",
        "kind",
        "amount_delta",
        "correction_of_id",
        "occurred_at",
        "reason",
        "created_at",
    ];

    private static readonly string[] operationPropertyNames =
    [
        "Id",
        "UserId",
        "Kind",
        "IdempotencyKey",
        "RequestHash",
        "Status",
        "SourceMessageId",
        "TargetPlanId",
        "TargetSessionId",
        "CandidateRecipeVersionId",
        "CandidateMeasurementRevisionId",
        "CandidateUsageRevisionId",
        "ExpiresAt",
        "CommittedAt",
        "ConfirmedPreviewHash",
        "ConfirmedAt",
        "ConfirmationSourceMessageId",
        "ConfirmationCallbackDigest",
        "ErrorCode",
        "CreatedAt",
        "UpdatedAt",
        "ConcurrencyVersion",
    ];

    [Fact]
    public void EncodeTransaction_covers_every_persisted_field_in_schema_order()
    {
        using var context = CreateContext();
        var entity = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(typeof(InventoryTransactionRow))!;
        Assert.Equal("brew", entity.GetSchema());
        Assert.Equal("inventory_transaction", entity.GetTableName());

        var orderedEntityProperties = entity
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder())
            .ToArray();
        Assert.Equal(
            transactionPropertyNames,
            orderedEntityProperties.Select(property => property.Name)
        );
        Assert.Equal(
            transactionColumnNames,
            orderedEntityProperties.Select(property => property.GetColumnName())
        );

        var fullRow = CreatePopulatedTransaction(seedOffset: 0);
        var fullEncoded = InventoryHistoryFixtureEncoder.EncodeTransaction(fullRow);
        Assert.Equal(EncodeExpected(fullRow, transactionPropertyNames), fullEncoded);

        // Mutate each field individually so omissions and reorderings are detected.
        for (var i = 0; i < transactionPropertyNames.Length; i++)
        {
            var mutated = CreatePopulatedTransaction(seedOffset: 0);
            var property = typeof(InventoryTransactionRow).GetProperty(
                transactionPropertyNames[i]
            )!;
            var isNullable =
                Nullable.GetUnderlyingType(property.PropertyType) is not null
                || (
                    !property.PropertyType.IsValueType
                    && IsNullableReferenceProperty(entity, property.Name)
                );
            var replacement = isNullable ? null : CreateValue(property.PropertyType, 100 + i);
            property.SetValue(mutated, replacement);

            var mutatedEncoded = InventoryHistoryFixtureEncoder.EncodeTransaction(mutated);
            Assert.NotEqual(fullEncoded, mutatedEncoded);
            Assert.Equal(EncodeExpected(mutated, transactionPropertyNames), mutatedEncoded);
        }

        var ex = Assert.Throws<ArgumentNullException>(() =>
            InventoryHistoryFixtureEncoder.EncodeTransaction(null!)
        );
        Assert.Equal("row", ex.ParamName);
    }

    [Fact]
    public void EncodeTransaction_preserves_signed_decimals_nulls_utc_offsets_and_verbatim_reasons()
    {
        var transactions = InventoryHistoryFixtureData.CreateTransactions();
        var receipt = transactions[0];
        var recount = transactions[1];
        var correction = transactions[2];
        var discard = transactions[3];

        Assert.Null(receipt.CorrectionOfId);
        Assert.Null(receipt.OccurredAt);
        Assert.Equal(-400.125m, recount.AmountDelta);
        Assert.NotNull(recount.OccurredAt);
        Assert.Equal(0.125m, correction.AmountDelta);
        Assert.NotNull(correction.CorrectionOfId);
        Assert.Equal(-100m, discard.AmountDelta);

        foreach (var tx in transactions)
        {
            Assert.Equal(
                EncodeExpected(tx, transactionPropertyNames),
                InventoryHistoryFixtureEncoder.EncodeTransaction(tx)
            );
        }

        // Nonzero UTC offset normalizes to the same UTC instant encoding.
        var shiftedOffset = InventoryHistoryFixtureData.CreateTransactions()[1];
        shiftedOffset.OccurredAt = recount.OccurredAt!.Value.ToOffset(TimeSpan.FromHours(3));
        shiftedOffset.CreatedAt = recount.CreatedAt.ToOffset(TimeSpan.FromHours(-5));
        Assert.Equal(
            InventoryHistoryFixtureEncoder.EncodeTransaction(recount),
            InventoryHistoryFixtureEncoder.EncodeTransaction(shiftedOffset)
        );

        // Trailing decimal zeros normalize without losing fractional precision.
        var trailingZeros = InventoryHistoryFixtureData.CreateTransactions()[1];
        trailingZeros.AmountDelta = -400.125000m;
        Assert.Equal(
            InventoryHistoryFixtureEncoder.EncodeTransaction(recount),
            InventoryHistoryFixtureEncoder.EncodeTransaction(trailingZeros)
        );

        // Verbatim reason differences (including whitespace/case/punctuation) change encoding.
        var alteredReason = InventoryHistoryFixtureData.CreateTransactions()[0];
        alteredReason.Reason = "  Fixture receipt ";
        Assert.NotEqual(
            InventoryHistoryFixtureEncoder.EncodeTransaction(receipt),
            InventoryHistoryFixtureEncoder.EncodeTransaction(alteredReason)
        );
    }

    [Fact]
    public void ComputeTableManifests_matches_fixed_digests_and_checked_in_measurement_manifest()
    {
        var predecessorCheckedIn = LoadCheckedInMeasurementManifest();
        var predecessorComputed = BrewMeasurementFixtureProfileData.ComputeTableManifests();
        Assert.Equal(29, predecessorCheckedIn.Tables.Count);
        Assert.Equal(predecessorCheckedIn.Tables, predecessorComputed);

        // Confirm predecessor 22-operation subset matches its committed digest independently.
        var predecessorOperations = PredecessorOperations();
        var predecessorOperationsManifest = Manifest(
            "domain_operation",
            predecessorOperations,
            operationPropertyNames
        );
        Assert.Equal(22, predecessorOperationsManifest.RowCount);
        Assert.Equal(
            expectedPredecessorOperationsSha256,
            predecessorOperationsManifest.ContentSha256
        );
        Assert.Equal(
            predecessorOperationsManifest,
            Assert.Single(
                predecessorCheckedIn.Tables,
                table => table.TableName == "domain_operation"
            )
        );

        // Independently verify 6-row ledger digest and 28-row combined operation digest.
        var transactions = InventoryHistoryFixtureData.CreateTransactions();
        var expectedLedgerManifest = Manifest(
            "inventory_transaction",
            transactions,
            transactionPropertyNames
        );
        Assert.Equal(6, expectedLedgerManifest.RowCount);
        Assert.Equal(expectedLedgerSha256, expectedLedgerManifest.ContentSha256);

        var combinedOperations = AllCombinedOperations();
        var expectedCombinedOperationsManifest = Manifest(
            "domain_operation",
            combinedOperations,
            operationPropertyNames
        );
        Assert.Equal(28, expectedCombinedOperationsManifest.RowCount);

        var actual = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        Assert.Equal(30, actual.Count);

        var actualNames = actual.Select(table => table.TableName).ToArray();
        Assert.Equal(actualNames.Order(StringComparer.Ordinal), actualNames);
        Assert.Equal(30, actualNames.Distinct(StringComparer.Ordinal).Count());

        var unchangedPredecessor = predecessorCheckedIn
            .Tables.Where(table => table.TableName != "domain_operation")
            .ToArray();
        Assert.Equal(28, unchangedPredecessor.Length);
        foreach (var expectedEntry in unchangedPredecessor)
        {
            Assert.Equal(
                expectedEntry,
                Assert.Single(actual, table => table.TableName == expectedEntry.TableName)
            );
        }

        Assert.Equal(
            expectedCombinedOperationsManifest,
            Assert.Single(actual, table => table.TableName == "domain_operation")
        );
        Assert.Equal(
            expectedLedgerManifest,
            Assert.Single(actual, table => table.TableName == "inventory_transaction")
        );
    }

    [Fact]
    public void Compose_ignores_input_order_and_passes_through_modified_unchanged_predecessor()
    {
        var predecessor = LoadCheckedInMeasurementManifest().Tables;
        var operations = AllCombinedOperations();
        var transactions = InventoryHistoryFixtureData.CreateTransactions();

        var baseline = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        Assert.Equal(30, baseline.Count);

        var reordered = InventoryHistoryFixtureProfileData.Compose(
            predecessor.Reverse().ToArray(),
            operations.Reverse(),
            transactions.Reverse()
        );
        Assert.Equal(baseline, reordered);

        var customUnchanged = new ReadTableManifest("inventory_item", 999, new string('a', 64));
        var customOperation = new ReadTableManifest("domain_operation", 777, new string('b', 64));
        var customizedPredecessor = predecessor
            .Select(table =>
                table.TableName switch
                {
                    "inventory_item" => customUnchanged,
                    "domain_operation" => customOperation,
                    _ => table,
                }
            )
            .ToArray();

        var composedCustom = InventoryHistoryFixtureProfileData.Compose(
            customizedPredecessor,
            operations,
            transactions
        );

        Assert.Equal(
            customUnchanged,
            Assert.Single(composedCustom, table => table.TableName == "inventory_item")
        );
        Assert.Equal(
            Assert.Single(baseline, table => table.TableName == "domain_operation"),
            Assert.Single(composedCustom, table => table.TableName == "domain_operation")
        );
        Assert.NotEqual(
            customOperation,
            Assert.Single(composedCustom, table => table.TableName == "domain_operation")
        );
    }

    [Fact]
    public void Compose_uses_only_supplied_rows_for_empty_removed_altered_and_duplicate_inputs()
    {
        var predecessor = LoadCheckedInMeasurementManifest().Tables;
        var baseline = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        Assert.Equal(30, baseline.Count);

        var operations = AllCombinedOperations().ToList();
        var transactions = InventoryHistoryFixtureData.CreateTransactions().ToList();

        // Empty ledger check
        var emptyComposed = InventoryHistoryFixtureProfileData.Compose(predecessor, operations, []);
        Assert.Equal(
            new ReadTableManifest(
                "inventory_transaction",
                0,
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
            ),
            Assert.Single(emptyComposed, table => table.TableName == "inventory_transaction")
        );

        // Removed, duplicate, and altered rows
        operations.RemoveAt(operations.Count - 1);
        operations[0].ErrorCode = "ObservedDriftError";
        transactions.RemoveAt(transactions.Count - 1);
        transactions.Add(InventoryHistoryFixtureData.CreateTransactions()[0]);
        transactions[1].AmountDelta = -399.5m;

        var composed = InventoryHistoryFixtureProfileData.Compose(
            predecessor,
            operations,
            transactions
        );

        Assert.Equal(30, composed.Count);
        var opManifest = Assert.Single(composed, table => table.TableName == "domain_operation");
        Assert.Equal(27, opManifest.RowCount);
        Assert.Equal(Manifest("domain_operation", operations, operationPropertyNames), opManifest);
        Assert.NotEqual(
            Assert.Single(baseline, table => table.TableName == "domain_operation").ContentSha256,
            opManifest.ContentSha256
        );

        var txManifest = Assert.Single(
            composed,
            table => table.TableName == "inventory_transaction"
        );
        Assert.Equal(6, txManifest.RowCount);
        Assert.Equal(
            Manifest("inventory_transaction", transactions, transactionPropertyNames),
            txManifest
        );
        Assert.NotEqual(
            Assert
                .Single(baseline, table => table.TableName == "inventory_transaction")
                .ContentSha256,
            txManifest.ContentSha256
        );
    }

    [Fact]
    public void Compose_rejects_null_arguments_and_malformed_predecessor_shapes()
    {
        var predecessor = LoadCheckedInMeasurementManifest().Tables;

        AssertNullParam(
            "predecessor",
            () => InventoryHistoryFixtureProfileData.Compose(null!, [], [])
        );
        AssertNullParam(
            "operations",
            () => InventoryHistoryFixtureProfileData.Compose(predecessor, null!, [])
        );
        AssertNullParam(
            "transactions",
            () => InventoryHistoryFixtureProfileData.Compose(predecessor, [], null!)
        );

        var tooShort = predecessor.Take(28).ToArray();
        var tooLong = predecessor
            .Append(new ReadTableManifest("extra_table", 0, new string('0', 64)))
            .ToArray();
        var withoutOperation = predecessor
            .Select(table =>
                table.TableName == "domain_operation"
                    ? new ReadTableManifest("unrelated_table", 0, new string('0', 64))
                    : table
            )
            .ToArray();
        var withoutWaterProfile = predecessor
            .Where(table => table.TableName != "water_profile")
            .ToArray();
        var nullEntry = withoutWaterProfile.Append<ReadTableManifest>(null!).ToArray();
        var blankName = withoutWaterProfile
            .Append(new ReadTableManifest("   ", 0, new string('0', 64)))
            .ToArray();
        var duplicateName = withoutWaterProfile.Append(withoutWaterProfile[0]).ToArray();
        var alreadyHasTransaction = withoutWaterProfile
            .Append(new ReadTableManifest("inventory_transaction", 0, new string('0', 64)))
            .ToArray();

        IReadOnlyList<ReadTableManifest>[] invalidShapes =
        [
            tooShort,
            tooLong,
            withoutOperation,
            nullEntry,
            blankName,
            duplicateName,
            alreadyHasTransaction,
        ];

        foreach (var invalid in invalidShapes)
        {
            var ex = Assert.Throws<ArgumentException>(() =>
                InventoryHistoryFixtureProfileData.Compose(invalid, [], [])
            );
            Assert.Equal("predecessor", ex.ParamName);
        }
    }

    [Fact]
    public void Transactions_query_translates_complete_untracked_scalar_select_on_closed_connection()
    {
        using var context = CreateContext();
        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);

        var query = InventoryHistoryFixtureQueries.Transactions(context);
        var sql = query.ToQueryString();

        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);

        var fromIndex = sql.IndexOf("FROM", StringComparison.Ordinal);
        Assert.True(fromIndex > 0);
        var selectClause = sql[..fromIndex];

        Assert.Contains("brew.inventory_transaction", sql, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(sql, @"\bSELECT\b", RegexOptions.IgnoreCase).Cast<Match>());
        Assert.DoesNotMatch(
            @"(?i)\b(?:JOIN|WHERE|LIMIT|OFFSET|ORDER\s+BY|GROUP\s+BY)\b|SELECT\s+\*",
            sql
        );

        var entity = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(typeof(InventoryTransactionRow))!;
        var entityColumns = entity
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder())
            .Select(property => property.GetColumnName())
            .ToArray();
        Assert.Equal(transactionColumnNames, entityColumns);

        foreach (var column in transactionColumnNames)
        {
            Assert.Matches(
                @"(?<![A-Za-z0-9_])" + Regex.Escape(column) + @"(?![A-Za-z0-9_])",
                selectClause
            );
        }

        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        var select = Assert.IsAssignableFrom<MethodCallExpression>(query.Expression);
        Assert.Equal("Select", select.Method.Name);
        var lambda = Assert.IsAssignableFrom<LambdaExpression>(
            Assert.IsAssignableFrom<UnaryExpression>(select.Arguments[1]).Operand
        );
        var initialization = Assert.IsAssignableFrom<MemberInitExpression>(lambda.Body);
        Assert.Equal(typeof(InventoryTransactionRow), initialization.Type);
        Assert.Equal(
            transactionPropertyNames.Order(StringComparer.Ordinal),
            initialization
                .Bindings.Select(binding => binding.Member.Name)
                .Order(StringComparer.Ordinal)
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

        var ex = Assert.Throws<ArgumentNullException>(() =>
            InventoryHistoryFixtureQueries.Transactions(null!)
        );
        Assert.Equal("context", ex.ParamName);
    }

    private static BrewBotDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );

    private static IReadOnlyList<DomainOperationRow> PredecessorOperations() =>
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
        ];

    private static IReadOnlyList<DomainOperationRow> AllCombinedOperations() =>
        [.. PredecessorOperations(), .. InventoryHistoryFixtureData.CreateOperations()];

    private static ReadDatabaseManifest LoadCheckedInMeasurementManifest()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "brew-measurement-fixtures.manifest.json"
            ),
            Path.Combine(
                FindRepositoryRoot(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "brew-measurement-fixtures.manifest.json"
            ),
        };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return ReadDatabaseManifest.FromJson(File.ReadAllText(path));
            }
        }

        throw new FileNotFoundException(
            "Could not find checked-in brew-measurement-fixtures.manifest.json."
        );
    }

    private static string FindRepositoryRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root is unavailable.");
    }

    private static InventoryTransactionRow CreatePopulatedTransaction(int seedOffset)
    {
        var row = new InventoryTransactionRow();
        for (var i = 0; i < transactionPropertyNames.Length; i++)
        {
            var property = typeof(InventoryTransactionRow).GetProperty(
                transactionPropertyNames[i]
            )!;
            var valueType =
                Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            property.SetValue(row, CreateValue(valueType, seedOffset + i + 1));
        }

        return row;
    }

    private static object CreateValue(Type type, int number)
    {
        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(
                2026,
                10,
                1 + (number % 28),
                number % 24,
                number % 60,
                6,
                TimeSpan.FromHours(3)
            );
        }

        if (type == typeof(Guid))
        {
            return new Guid(number, 0, 0, new byte[8]);
        }

        if (type == typeof(string))
        {
            return $"движение-{number}:\n\u001e🍺";
        }

        if (type == typeof(decimal))
        {
            return number + 0.125000m;
        }

        return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
    }

    private static bool IsNullableReferenceProperty(
        IReadOnlyEntityType entity,
        string propertyName
    ) => entity.FindProperty(propertyName)!.IsNullable;

    private static string EncodeExpected(object row, IEnumerable<string> propertyNames) =>
        string.Join(
            '\u001e',
            propertyNames.Select(name => Frame(row.GetType().GetProperty(name)!.GetValue(row)))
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
            DateOnly date => date.ToString("O", CultureInfo.InvariantCulture),
            decimal number => number.ToString("G29", CultureInfo.InvariantCulture),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };
        return string.Create(CultureInfo.InvariantCulture, $"{text.Length}:{text}");
    }

    private static ReadTableManifest Manifest(
        string tableName,
        IEnumerable<object> rows,
        IEnumerable<string> propertyNames
    )
    {
        var encoded = rows.Select(row => EncodeExpected(row, propertyNames))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', encoded)));
        return new ReadTableManifest(
            tableName,
            encoded.LongLength,
            Convert.ToHexString(hash).ToLowerInvariant()
        );
    }

    private static void AssertNullParam(string expectedParamName, Action action)
    {
        var ex = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(expectedParamName, ex.ParamName);
    }
}
