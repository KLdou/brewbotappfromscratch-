using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureParityTests
{
    [Fact]
    public void Independent_verification_path_matches_generator_and_snapshot_across_all_33_tables()
    {
        var independentTables = ComputeIndependentVerificationTables();
        var independentFixtureSha = ReadDatabaseManifest.ComputeFixtureSha256(independentTables);

        var generatorTables = ActualResultFixtureProfileData.ComputeTableManifests();
        var generatorFixtureSha = ReadDatabaseManifest.ComputeFixtureSha256(generatorTables);

        var snapshotManifest = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.ActualResultsId)
            .LoadExpectedManifest();

        Assert.Equal(33, independentTables.Count);
        Assert.Equal(33, generatorTables.Count);
        Assert.Equal(33, snapshotManifest.Tables.Count);

        Assert.Equal(
            independentTables.Select(t => t.TableName).ToArray(),
            generatorTables.Select(t => t.TableName).ToArray()
        );
        Assert.Equal(
            independentTables.Select(t => t.TableName).ToArray(),
            snapshotManifest.Tables.Select(t => t.TableName).ToArray()
        );

        for (var i = 0; i < independentTables.Count; i++)
        {
            Assert.Equal(independentTables[i], generatorTables[i]);
            Assert.Equal(independentTables[i], snapshotManifest.Tables[i]);
        }

        Assert.Equal(independentFixtureSha, generatorFixtureSha);
        Assert.Equal(independentFixtureSha, snapshotManifest.FixtureSha256);

        Assert.Equal(3L, independentTables.Single(t => t.TableName == "app_user").RowCount);
        Assert.Equal(10L, independentTables.Single(t => t.TableName == "recipe").RowCount);
        Assert.Equal(12L, independentTables.Single(t => t.TableName == "recipe_version").RowCount);
    }

    [Fact]
    public void AppUser_recipe_and_recipe_version_detect_permutation_addition_removal_and_every_field_mutation()
    {
        var predecessor = InventoryHistoryFixtureProfileData.ComputeTableManifests();
        var baselineSessions = BrewPlanFixtureProfileData
            .CreateBrewSessions()
            .Concat(ActualResultFixtureData.CreateBrewSessions())
            .ToArray();
        var baselineCalcs = ActualResultFixtureData.CreateCalculations();
        var baselineMeasInputs = ActualResultFixtureData.CreateCalculationMeasurementInputs();
        var baselineUsageInputs = ActualResultFixtureData.CreateCalculationUsageInputs();

        ReadTableManifest ComposeAppUser(IEnumerable<AppUserRow> rows) =>
            ActualResultFixtureProfileData
                .Compose(
                    predecessor,
                    rows,
                    baselineSessions,
                    baselineCalcs,
                    baselineMeasInputs,
                    baselineUsageInputs
                )
                .Single(t => t.TableName == "app_user");

        var allUsers = CombineUsers();
        var expectedBaselineUsers = HashLf("app_user", allUsers, EncodeAppUserIndependent);
        var baselineUsers = ComposeAppUser(allUsers);
        Assert.Equal(expectedBaselineUsers, baselineUsers);

        var reversedUsers = allUsers.AsEnumerable().Reverse().ToArray();
        var shuffledUsers = ComposeAppUser(reversedUsers);
        Assert.Equal(HashLf("app_user", reversedUsers, EncodeAppUserIndependent), shuffledUsers);
        Assert.Equal(baselineUsers, shuffledUsers);

        var addedUserRows = allUsers
            .Append(
                new AppUserRow
                {
                    Id = Guid.Parse("00000099-0000-0000-0000-000000000001"),
                    DisplayName = "Extra Synthetic Owner",
                    IsAdmin = false,
                    CreatedAt = allUsers[0].CreatedAt,
                    UpdatedAt = allUsers[0].UpdatedAt,
                    ConcurrencyVersion = 1,
                    ArchivedAt = null,
                }
            )
            .ToArray();
        var addedUser = ComposeAppUser(addedUserRows);
        Assert.Equal(HashLf("app_user", addedUserRows, EncodeAppUserIndependent), addedUser);
        Assert.NotEqual(baselineUsers, addedUser);
        Assert.Equal(4L, addedUser.RowCount);

        var removedUserRows = allUsers.Take(2).ToArray();
        var removedUser = ComposeAppUser(removedUserRows);
        Assert.Equal(HashLf("app_user", removedUserRows, EncodeAppUserIndependent), removedUser);
        Assert.NotEqual(baselineUsers, removedUser);
        Assert.Equal(2L, removedUser.RowCount);

        // Isolated ArchivedAt mutation for EACH of the 3 owners (OwnerA, OwnerB, OwnerC)
        foreach (
            var ownerId in new[]
            {
                ReadFixtureIds.OwnerA,
                ReadFixtureIds.OwnerB,
                ActualResultFixtureIds.OwnerC,
            }
        )
        {
            var mutated = CombineUsers();
            var target = mutated.Single(u => u.Id == ownerId);
            target.ArchivedAt = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
            var mutatedManifest = ComposeAppUser(mutated);
            Assert.Equal(HashLf("app_user", mutated, EncodeAppUserIndependent), mutatedManifest);
            Assert.NotEqual(baselineUsers.ContentSha256, mutatedManifest.ContentSha256);
        }

        // Isolated mutation of every other persisted AppUserRow field
        Action<AppUserRow>[] userFieldMutators =
        [
            u => u.Id = Guid.Parse("00000099-0000-0000-0000-000000000002"),
            u => u.DisplayName = "Mutated Display Name",
            u => u.IsAdmin = !u.IsAdmin,
            u => u.CreatedAt = u.CreatedAt.AddMinutes(1),
            u => u.UpdatedAt = u.UpdatedAt.AddMinutes(1),
            u => u.ConcurrencyVersion += 1,
        ];
        foreach (var mutate in userFieldMutators)
        {
            var mutated = CombineUsers();
            mutate(mutated[0]);
            var mutatedManifest = ComposeAppUser(mutated);
            Assert.Equal(HashLf("app_user", mutated, EncodeAppUserIndependent), mutatedManifest);
            Assert.NotEqual(baselineUsers.ContentSha256, mutatedManifest.ContentSha256);
        }

        // Recipe (10 rows, real generator ComputeOuterEncodedManifest vs independent reference)
        var allRecipes = CombineRecipes();
        var baselineRecipes = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe",
            allRecipes,
            RecipeReadFixtureData.EncodeRecipe
        );
        Assert.Equal(
            HashOuterEncoded("recipe", allRecipes, RecipeReadFixtureData.EncodeRecipe),
            baselineRecipes
        );

        var reversedRecipes = allRecipes.AsEnumerable().Reverse().ToArray();
        var shuffledRecipes = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe",
            reversedRecipes,
            RecipeReadFixtureData.EncodeRecipe
        );
        Assert.Equal(
            HashOuterEncoded("recipe", reversedRecipes, RecipeReadFixtureData.EncodeRecipe),
            shuffledRecipes
        );
        Assert.Equal(baselineRecipes, shuffledRecipes);

        var addedRecipeRows = allRecipes
            .Append(CloneRecipe(allRecipes[0], Guid.Parse("00000099-0000-0000-0000-000000000010")))
            .ToArray();
        var addedRecipe = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe",
            addedRecipeRows,
            RecipeReadFixtureData.EncodeRecipe
        );
        Assert.Equal(
            HashOuterEncoded("recipe", addedRecipeRows, RecipeReadFixtureData.EncodeRecipe),
            addedRecipe
        );
        Assert.NotEqual(baselineRecipes, addedRecipe);
        Assert.Equal(11L, addedRecipe.RowCount);

        var removedRecipeRows = allRecipes.Take(9).ToArray();
        var removedRecipe = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe",
            removedRecipeRows,
            RecipeReadFixtureData.EncodeRecipe
        );
        Assert.Equal(
            HashOuterEncoded("recipe", removedRecipeRows, RecipeReadFixtureData.EncodeRecipe),
            removedRecipe
        );
        Assert.NotEqual(baselineRecipes, removedRecipe);
        Assert.Equal(9L, removedRecipe.RowCount);

        Action<RecipeRow>[] recipeFieldMutators =
        [
            r => r.Id = Guid.Parse("00000099-0000-0000-0000-000000000011"),
            r => r.UserId = ReadFixtureIds.OwnerB,
            r => r.Name = "Mutated Recipe Name",
            r => r.State = "Archived",
            r => r.Visibility = "Public",
            r => r.CurrentVersionId = Guid.Parse("00000099-0000-0000-0000-000000000012"),
            r => r.CopiedFromRecipeId = Guid.Parse("00000099-0000-0000-0000-000000000013"),
            r => r.InternalNotes = "Mutated internal note",
            r => r.PublicNotes = "Mutated public note",
            r => r.CreatedAt = r.CreatedAt.AddMinutes(1),
            r => r.UpdatedAt = r.UpdatedAt.AddMinutes(1),
            r => r.ConcurrencyVersion += 1,
            r => r.ArchivedAt = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero),
        ];
        foreach (var mutate in recipeFieldMutators)
        {
            var mutated = CombineRecipes();
            mutate(mutated.Single(r => r.Id == ActualResultFixtureIds.OwnerCRecipe));
            var mutatedManifest = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
                "recipe",
                mutated,
                RecipeReadFixtureData.EncodeRecipe
            );
            Assert.Equal(
                HashOuterEncoded("recipe", mutated, RecipeReadFixtureData.EncodeRecipe),
                mutatedManifest
            );
            Assert.NotEqual(baselineRecipes.ContentSha256, mutatedManifest.ContentSha256);
        }

        // RecipeVersion (12 rows, real generator ComputeOuterEncodedManifest vs independent reference)
        var allVersions = CombineRecipeVersions();
        var baselineVersions = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe_version",
            allVersions,
            RecipeReadFixtureData.EncodeRecipeVersion
        );
        Assert.Equal(
            HashOuterEncoded(
                "recipe_version",
                allVersions,
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            baselineVersions
        );

        var reversedVersions = allVersions.AsEnumerable().Reverse().ToArray();
        var shuffledVersions = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe_version",
            reversedVersions,
            RecipeReadFixtureData.EncodeRecipeVersion
        );
        Assert.Equal(
            HashOuterEncoded(
                "recipe_version",
                reversedVersions,
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            shuffledVersions
        );
        Assert.Equal(baselineVersions, shuffledVersions);

        var addedVersionRows = allVersions
            .Append(
                CloneRecipeVersion(
                    allVersions[0],
                    Guid.Parse("00000099-0000-0000-0000-000000000020")
                )
            )
            .ToArray();
        var addedVersion = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe_version",
            addedVersionRows,
            RecipeReadFixtureData.EncodeRecipeVersion
        );
        Assert.Equal(
            HashOuterEncoded(
                "recipe_version",
                addedVersionRows,
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            addedVersion
        );
        Assert.NotEqual(baselineVersions, addedVersion);
        Assert.Equal(13L, addedVersion.RowCount);

        var removedVersionRows = allVersions.Take(11).ToArray();
        var removedVersion = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
            "recipe_version",
            removedVersionRows,
            RecipeReadFixtureData.EncodeRecipeVersion
        );
        Assert.Equal(
            HashOuterEncoded(
                "recipe_version",
                removedVersionRows,
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            removedVersion
        );
        Assert.NotEqual(baselineVersions, removedVersion);
        Assert.Equal(11L, removedVersion.RowCount);

        Action<RecipeVersionRow>[] versionFieldMutators =
        [
            v => v.Id = Guid.Parse("00000099-0000-0000-0000-000000000021"),
            v => v.UserId = ReadFixtureIds.OwnerB,
            v => v.RecipeId = Guid.Parse("00000099-0000-0000-0000-000000000022"),
            v => v.RevisionNumber += 1,
            v => v.ParentVersionId = Guid.Parse("00000099-0000-0000-0000-000000000023"),
            v => v.NameSnapshot = "Mutated Snapshot",
            v => v.BeerStyleId = Guid.Parse("00000099-0000-0000-0000-000000000024"),
            v => v.TargetVolumeMl = 25000m,
            v => v.TargetVolumeBasis = "PostBoil",
            v => v.TargetOgBrix = 13.5m,
            v => v.TargetFgBrix = 3.1m,
            v => v.TargetAbvPercent = 5.6m,
            v => v.TargetIbu = 35m,
            v => v.TargetColorEbc = 14m,
            v => v.EfficiencyPercent = 72m,
            v => v.EfficiencyBasis = "Brewhouse",
            v => v.CalculationPolicyId = Guid.Parse("00000099-0000-0000-0000-000000000025"),
            v => v.SourceKind = "Manual",
            v => v.SourceUrl = "https://example.invalid/recipe",
            v => v.SourceName = "Mutated Source",
            v => v.SourceAuthor = "Mutated Author",
            v => v.SourceFormat = "BeerXML",
            v => v.SourceRaw = JsonDocument.Parse("{\"k\":1}"),
            v => v.ProposalOperationId = Guid.Parse("00000099-0000-0000-0000-000000000026"),
            v => v.AcceptedAt = v.AcceptedAt?.AddMinutes(1),
            v => v.CreatedAt = v.CreatedAt.AddMinutes(1),
        ];
        foreach (var mutate in versionFieldMutators)
        {
            var mutated = CombineRecipeVersions();
            mutate(mutated.Single(v => v.Id == ActualResultFixtureIds.OwnerCRecipeVersion));
            var mutatedManifest = ActualResultFixtureProfileData.ComputeOuterEncodedManifest(
                "recipe_version",
                mutated,
                RecipeReadFixtureData.EncodeRecipeVersion
            );
            Assert.Equal(
                HashOuterEncoded(
                    "recipe_version",
                    mutated,
                    RecipeReadFixtureData.EncodeRecipeVersion
                ),
                mutatedManifest
            );
            Assert.NotEqual(baselineVersions.ContentSha256, mutatedManifest.ContentSha256);
        }
    }

    [Fact]
    public void Actual_results_manifest_serialization_uses_explicit_os_independent_crlf_and_utf8_no_bom()
    {
        Assert.Equal("\r\n", ReadDatabaseManifest.CrlfSerializerNewLine);

        var manifest = ReadFixtureProfiles.GenerateExpectedManifest(
            ReadFixtureProfiles.ActualResultsId
        );
        var crlfJson = manifest.ToCrlfJson();

        // Explicit CRLF check: must contain CRLF and zero standalone LF or CR
        Assert.Contains("\r\n", crlfJson, StringComparison.Ordinal);
        Assert.DoesNotContain(
            '\n',
            crlfJson.Replace("\r\n", string.Empty, StringComparison.Ordinal)
        );
        Assert.DoesNotContain(
            '\r',
            crlfJson.Replace("\r\n", string.Empty, StringComparison.Ordinal)
        );

        // Prove independence from platform Environment.NewLine by comparing against explicit LF serialization normalized to CRLF
        var lfOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            NewLine = "\n",
        };
        var lfJson = JsonSerializer.Serialize(manifest, lfOptions);
        Assert.Equal(lfJson.Replace("\n", "\r\n", StringComparison.Ordinal), crlfJson);

        // Verify checked-in snapshot bytes: exact UTF-8 without BOM, exact CRLF
        var snapshotPath = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "tests",
            "BrewBotApp.TestSupport",
            "Fixtures",
            "Reads",
            "actual-results-fixtures.manifest.json"
        );
        var bytes = File.ReadAllBytes(snapshotPath);
        Assert.False(
            bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
            "actual-results-fixtures.manifest.json must not contain a UTF-8 BOM."
        );
        Assert.Equal(Encoding.UTF8.GetBytes(crlfJson), bytes);
    }

    private static IReadOnlyList<ReadTableManifest> ComputeIndependentVerificationTables()
    {
        var updatedNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "app_user",
            "domain_operation",
            "recipe",
            "recipe_version",
            "brew_plan",
            "brew_plan_revision",
            "brew_plan_step",
            "brew_session",
            "brew_session_step",
            "brew_ingredient_usage",
            "brew_usage_revision",
            "brew_measurement",
            "measurement_revision",
            "measurement_correction",
            "brew_measurement_selection",
        };

        var unchangedFromPredecessor = InventoryHistoryFixtureProfileData
            .ComputeTableManifests()
            .Where(t => !updatedNames.Contains(t.TableName));

        var expandedAndNew = new[]
        {
            // New 7-column app_user SELECT (Ordinal + LF)
            HashLf("app_user", CombineUsers(), EncodeAppUserIndependent),
            // Predecessor SELECT for recipe and recipe_version (Ordinal + outer DeterministicRowEncoder.EncodeRow)
            HashOuterEncoded("recipe", CombineRecipes(), RecipeReadFixtureData.EncodeRecipe),
            HashOuterEncoded(
                "recipe_version",
                CombineRecipeVersions(),
                RecipeReadFixtureData.EncodeRecipeVersion
            ),
            // Predecessor EF SELECT profiles (Ordinal + LF)
            HashLf(
                "domain_operation",
                [
                    .. ReadFixtureData.CreateOperations(),
                    .. BrewSessionDetailFixtureData.CreateOperations(),
                    .. BrewMeasurementFixtureData.CreateOperations(),
                    .. InventoryHistoryFixtureData.CreateOperations(),
                    .. ActualResultFixtureData.CreateOperations(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeOperation
            ),
            HashLf(
                "brew_plan",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlans(),
                    .. ActualResultFixtureData.CreateBrewPlans(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlan
            ),
            HashLf(
                "brew_plan_revision",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlanRevisions(),
                    .. ActualResultFixtureData.CreateBrewPlanRevisions(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlanRevision
            ),
            HashLf(
                "brew_plan_step",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewPlanSteps(),
                    .. ActualResultFixtureData.CreateBrewPlanSteps(),
                ],
                BrewPlanReadFixtureData.EncodeBrewPlanStep
            ),
            HashLf(
                "brew_session",
                [
                    .. BrewPlanFixtureProfileData.CreateBrewSessions(),
                    .. ActualResultFixtureData.CreateBrewSessions(),
                ],
                ActualResultSessionFixtureEncoder.EncodeBrewSession
            ),
            HashLf(
                "brew_session_step",
                [
                    .. BrewSessionDetailFixtureData.CreateSteps(),
                    .. ActualResultFixtureData.CreateBrewSessionSteps(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeStep
            ),
            HashLf(
                "brew_ingredient_usage",
                [
                    .. BrewSessionDetailFixtureData.CreateUsages(),
                    .. ActualResultFixtureData.CreateUsages(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeUsage
            ),
            HashLf(
                "brew_usage_revision",
                [
                    .. BrewSessionDetailFixtureData.CreateRevisions(),
                    .. ActualResultFixtureData.CreateUsageRevisions(),
                ],
                BrewSessionDetailFixtureEncoder.EncodeRevision
            ),
            HashLf(
                "brew_measurement",
                [
                    .. BrewMeasurementFixtureData.CreateMeasurements(),
                    .. ActualResultFixtureData.CreateMeasurements(),
                ],
                BrewMeasurementFixtureEncoder.EncodeMeasurement
            ),
            HashLf(
                "measurement_revision",
                [
                    .. BrewMeasurementFixtureData.CreateRevisions(),
                    .. ActualResultFixtureData.CreateMeasurementRevisions(),
                ],
                BrewMeasurementFixtureEncoder.EncodeRevision
            ),
            HashLf(
                "measurement_correction",
                [
                    .. BrewMeasurementFixtureData.CreateCorrections(),
                    .. ActualResultFixtureData.CreateMeasurementCorrections(),
                ],
                BrewMeasurementFixtureEncoder.EncodeCorrection
            ),
            HashLf(
                "brew_measurement_selection",
                [
                    .. BrewMeasurementFixtureData.CreateSelections(),
                    .. ActualResultFixtureData.CreateMeasurementSelections(),
                ],
                BrewMeasurementFixtureEncoder.EncodeSelection
            ),
            HashLf(
                "brew_calculation",
                ActualResultFixtureData.CreateCalculations(),
                ActualResultFixtureEncoder.EncodeCalculation
            ),
            HashLf(
                "calculation_measurement_input",
                ActualResultFixtureData.CreateCalculationMeasurementInputs(),
                ActualResultFixtureEncoder.EncodeMeasurementInput
            ),
            HashLf(
                "calculation_usage_input",
                ActualResultFixtureData.CreateCalculationUsageInputs(),
                ActualResultFixtureEncoder.EncodeUsageInput
            ),
        };

        return unchangedFromPredecessor
            .Concat(expandedAndNew)
            .OrderBy(t => t.TableName, StringComparer.Ordinal)
            .ToArray();
    }

    private static string EncodeAppUserIndependent(AppUserRow row) =>
        DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.DisplayName,
            row.IsAdmin,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt
        );

    private static ReadTableManifest HashLf<T>(
        string tableName,
        IEnumerable<T> rows,
        Func<T, string> encode
    )
    {
        var sorted = rows.Select(encode).OrderBy(r => r, StringComparer.Ordinal).ToArray();
        var content = string.Join('\n', sorted);
        var sha = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, sorted.LongLength, sha);
    }

    private static ReadTableManifest HashOuterEncoded<T>(
        string tableName,
        IEnumerable<T> rows,
        Func<T, string> encode
    )
    {
        var sorted = rows.Select(encode).OrderBy(r => r, StringComparer.Ordinal).ToArray();
        var joined = DeterministicRowEncoder.EncodeRow(sorted.Cast<object?>().ToArray());
        var sha = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, sorted.LongLength, sha);
    }

    private static List<AppUserRow> CombineUsers() =>
        [.. ReadFixtureData.CreateUsers(), .. ActualResultFixtureData.CreateUsers()];

    private static List<RecipeRow> CombineRecipes() =>
        [.. ReadFixtureData.CreateRecipes(), .. ActualResultFixtureData.CreateRecipes()];

    private static List<RecipeVersionRow> CombineRecipeVersions() =>
        [
            .. ReadFixtureData.CreateRecipeVersions(),
            .. ActualResultFixtureData.CreateRecipeVersions(),
        ];

    private static RecipeRow CloneRecipe(RecipeRow source, Guid id) =>
        new()
        {
            Id = id,
            UserId = source.UserId,
            Name = source.Name,
            State = source.State,
            Visibility = source.Visibility,
            CurrentVersionId = source.CurrentVersionId,
            CopiedFromRecipeId = source.CopiedFromRecipeId,
            InternalNotes = source.InternalNotes,
            PublicNotes = source.PublicNotes,
            CreatedAt = source.CreatedAt,
            UpdatedAt = source.UpdatedAt,
            ConcurrencyVersion = source.ConcurrencyVersion,
            ArchivedAt = source.ArchivedAt,
        };

    private static RecipeVersionRow CloneRecipeVersion(RecipeVersionRow source, Guid id) =>
        new()
        {
            Id = id,
            UserId = source.UserId,
            RecipeId = source.RecipeId,
            RevisionNumber = source.RevisionNumber,
            ParentVersionId = source.ParentVersionId,
            NameSnapshot = source.NameSnapshot,
            BeerStyleId = source.BeerStyleId,
            TargetVolumeMl = source.TargetVolumeMl,
            TargetVolumeBasis = source.TargetVolumeBasis,
            TargetOgBrix = source.TargetOgBrix,
            TargetFgBrix = source.TargetFgBrix,
            TargetAbvPercent = source.TargetAbvPercent,
            TargetIbu = source.TargetIbu,
            TargetColorEbc = source.TargetColorEbc,
            EfficiencyPercent = source.EfficiencyPercent,
            EfficiencyBasis = source.EfficiencyBasis,
            CalculationPolicyId = source.CalculationPolicyId,
            SourceKind = source.SourceKind,
            SourceUrl = source.SourceUrl,
            SourceName = source.SourceName,
            SourceAuthor = source.SourceAuthor,
            SourceFormat = source.SourceFormat,
            SourceRaw = source.SourceRaw,
            ProposalOperationId = source.ProposalOperationId,
            AcceptedAt = source.AcceptedAt,
            CreatedAt = source.CreatedAt,
        };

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
}
