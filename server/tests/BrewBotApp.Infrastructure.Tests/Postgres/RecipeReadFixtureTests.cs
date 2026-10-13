using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class RecipeReadFixtureTests
{
    private static readonly IReadOnlyDictionary<
        string,
        (int RowCount, string ContentSha256)
    > expectedNonRecipeTables = new Dictionary<string, (int, string)>(StringComparer.Ordinal)
    {
        ["app_user"] = (2, "15e489a271b82ad4c35daaa6fe4cc1c9d32e5e8c72d7da4dbb3cb5b2ba6d8f90"),
        ["brew_plan"] = (2, "e76f3724b6cd11a56844266ceddfaebbd6178b96ea2f50cb6e1e206fa517b187"),
        ["brew_plan_ingredient"] = (
            6,
            "49fa345de4c59ceb5ad942f79142a8b60038926d2ba130d299f8d0c26b80739a"
        ),
        ["brew_plan_revision"] = (
            2,
            "fd50e262362d118b6287ee1c071aa4cbcee5aa66fbfb2b93098f9a5e0b465680"
        ),
        ["canonical_ingredient"] = (
            369,
            "16ef86ea42ac48c5258e75254c96254206581016426e61439ec456ba21a311e7"
        ),
        ["domain_operation"] = (
            2,
            "deefdbf6ffa322b247c974acad663ce35392035de0e35c37de8410f3c153ea11"
        ),
        ["inventory_item"] = (
            10,
            "324e0226400943e775c584e3dcbc5db6177ca683853e4afd5d67d353d0742cb4"
        ),
        ["inventory_reservation"] = (
            6,
            "b23442d132a8efe7fceb59a50e6bc9f87fc71e045c79b30bf8f9455c204e6d46"
        ),
    };

    [Fact]
    public void Expected_manifest_contains_all_sixteen_tables_including_five_recipe_and_three_equipment_tables()
    {
        var tables = ReadFixtureData.ComputeTableManifests();
        Assert.Equal(16, tables.Count);

        var tableNames = tables.Select(t => t.TableName).ToHashSet(StringComparer.Ordinal);
        var expectedNames = new[]
        {
            "app_user",
            "domain_operation",
            "beer_style",
            "recipe",
            "recipe_version",
            "recipe_ingredient",
            "recipe_step",
            "brew_plan",
            "brew_plan_revision",
            "canonical_ingredient",
            "brew_plan_ingredient",
            "inventory_item",
            "inventory_reservation",
            "equipment",
            "equipment_power",
            "measurement_device",
        };

        foreach (var expectedName in expectedNames)
        {
            Assert.Contains(expectedName, tableNames);
        }
    }

    [Fact]
    public void Non_recipe_tables_match_known_row_counts_and_content_hashes()
    {
        var tables = ReadFixtureData.ComputeTableManifests();
        var tableDict = tables.ToDictionary(t => t.TableName, StringComparer.Ordinal);

        foreach (var (tableName, (expectedCount, expectedHash)) in expectedNonRecipeTables)
        {
            Assert.True(
                tableDict.TryGetValue(tableName, out var manifest),
                $"Table '{tableName}' should exist."
            );
            Assert.Equal(expectedCount, manifest.RowCount);
            Assert.Equal(expectedHash, manifest.ContentSha256);
        }
    }

    [Fact]
    public void Recipe_tables_have_matching_counts_and_valid_hashes()
    {
        var tables = ReadFixtureData.ComputeTableManifests();
        var tableDict = tables.ToDictionary(t => t.TableName, StringComparer.Ordinal);

        var beerStyles = ReadFixtureData.CreateBeerStyles();
        var recipes = ReadFixtureData.CreateRecipes();
        var recipeVersions = ReadFixtureData.CreateRecipeVersions();
        var recipeIngredients = ReadFixtureData.CreateRecipeIngredients();
        var recipeSteps = ReadFixtureData.CreateRecipeSteps();

        Assert.Equal(beerStyles.Count, tableDict["beer_style"].RowCount);
        Assert.Equal(recipes.Count, tableDict["recipe"].RowCount);
        Assert.Equal(recipeVersions.Count, tableDict["recipe_version"].RowCount);
        Assert.Equal(recipeIngredients.Count, tableDict["recipe_ingredient"].RowCount);
        Assert.Equal(recipeSteps.Count, tableDict["recipe_step"].RowCount);

        foreach (
            var name in new[]
            {
                "beer_style",
                "recipe",
                "recipe_version",
                "recipe_ingredient",
                "recipe_step",
            }
        )
        {
            var hash = tableDict[name].ContentSha256;
            Assert.Equal(64, hash.Length);
        }
    }

    [Fact]
    public void Cross_references_in_recipe_fixture_data_resolve_cleanly()
    {
        var users = ReadFixtureData.CreateUsers().Select(u => u.Id).ToHashSet();
        var beerStyles = ReadFixtureData.CreateBeerStyles().Select(b => b.Id).ToHashSet();
        var recipes = ReadFixtureData.CreateRecipes().ToDictionary(r => r.Id);
        var recipeVersions = ReadFixtureData.CreateRecipeVersions().ToDictionary(v => v.Id);
        var canonicalIngredients = ReadFixtureData
            .CreateCanonicalIngredients()
            .Select(c => c.Id)
            .ToHashSet();
        var recipeIngredients = ReadFixtureData.CreateRecipeIngredients().ToDictionary(i => i.Id);
        var recipeSteps = ReadFixtureData.CreateRecipeSteps();

        // 1. Recipes check
        foreach (var (_, recipe) in recipes)
        {
            Assert.Contains(recipe.UserId, users);
            if (recipe.CurrentVersionId.HasValue)
            {
                Assert.Contains(recipe.CurrentVersionId.Value, recipeVersions.Keys);
            }
        }

        // 2. Recipe versions check
        foreach (var (_, version) in recipeVersions)
        {
            Assert.Contains(version.UserId, users);
            Assert.Contains(version.RecipeId, recipes.Keys);
            if (version.BeerStyleId.HasValue)
            {
                Assert.Contains(version.BeerStyleId.Value, beerStyles);
            }
            if (version.ParentVersionId.HasValue)
            {
                Assert.Contains(version.ParentVersionId.Value, recipeVersions.Keys);
            }
        }

        // 3. Recipe ingredients check
        foreach (var (_, ingredient) in recipeIngredients)
        {
            Assert.Contains(ingredient.UserId, users);
            Assert.Contains(ingredient.RecipeVersionId, recipeVersions.Keys);
            if (ingredient.CanonicalIngredientId.HasValue)
            {
                Assert.Contains(ingredient.CanonicalIngredientId.Value, canonicalIngredients);
            }
        }

        // 4. Recipe steps check
        var stepIds = recipeSteps.Select(s => s.Id).ToHashSet();
        foreach (var step in recipeSteps)
        {
            Assert.Contains(step.UserId, users);
            Assert.Contains(step.RecipeVersionId, recipeVersions.Keys);
            if (step.ParentStepId.HasValue)
            {
                Assert.Contains(step.ParentStepId.Value, stepIds);
            }
            if (step.IngredientId.HasValue)
            {
                Assert.Contains(step.IngredientId.Value, recipeIngredients.Keys);
            }
        }
    }

    [Fact]
    public void Accepted_and_candidate_semantics_are_strictly_modeled()
    {
        var recipes = ReadFixtureData.CreateRecipes().ToDictionary(r => r.Id);
        var recipeVersions = ReadFixtureData.CreateRecipeVersions().ToDictionary(v => v.Id);

        // Standard accepted recipe
        var ownerARecipe = recipes[ReadFixtureIds.OwnerARecipe];
        Assert.NotNull(ownerARecipe.CurrentVersionId);
        var ownerAVersion = recipeVersions[ownerARecipe.CurrentVersionId.Value];
        Assert.NotNull(ownerAVersion.AcceptedAt);

        // Candidate-only version exists and has null AcceptedAt
        var candidateVersion = recipeVersions[ReadFixtureIds.OwnerACorruptedCandidateVersion];
        Assert.Null(candidateVersion.AcceptedAt);

        // Proposed recipe has null current version
        var proposedRecipe = recipes[ReadFixtureIds.OwnerAProposedRecipe];
        Assert.Null(proposedRecipe.CurrentVersionId);
        Assert.Equal("Proposed", proposedRecipe.State);

        // Corrupted recipe points to unaccepted candidate version
        var corruptedRecipe = recipes[ReadFixtureIds.OwnerACorruptedCurrentRecipe];
        Assert.NotNull(corruptedRecipe.CurrentVersionId);
        var corruptedPointerVersion = recipeVersions[corruptedRecipe.CurrentVersionId.Value];
        Assert.Null(corruptedPointerVersion.AcceptedAt);
    }

    private static string ResolveCatalogPath()
    {
        var catalogPath = Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../docs/architecture/schema/catalog.json"
            )
        );
        if (!File.Exists(catalogPath))
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (
                dir != null
                && !File.Exists(
                    Path.Combine(dir.FullName, "docs", "architecture", "schema", "catalog.json")
                )
            )
            {
                dir = dir.Parent;
            }
            if (dir != null)
            {
                catalogPath = Path.Combine(
                    dir.FullName,
                    "docs",
                    "architecture",
                    "schema",
                    "catalog.json"
                );
            }
        }

        Assert.True(File.Exists(catalogPath), $"Catalog file should exist at {catalogPath}");
        return catalogPath;
    }

    [Fact]
    public void Recipe_fixture_enums_strictly_match_catalog_check_constraint_vocabulary()
    {
        var catalogPath = ResolveCatalogPath();
        using var doc = JsonDocument.Parse(File.ReadAllText(catalogPath));
        var tables = doc.RootElement.GetProperty("tables");

        HashSet<string> GetAllowedValues(string tableName, string checkName)
        {
            foreach (var table in tables.EnumerateArray())
            {
                if (table.GetProperty("name").GetString() == tableName)
                {
                    foreach (var check in table.GetProperty("checks").EnumerateArray())
                    {
                        if (check.GetProperty("name").GetString() == checkName)
                        {
                            var expr = check.GetProperty("expression").GetString()!;
                            var matches = Regex.Matches(expr, @"'([^']+)'");
                            return matches
                                .Select(m => m.Groups[1].Value)
                                .ToHashSet(StringComparer.Ordinal);
                        }
                    }
                }
            }
            throw new InvalidOperationException(
                $"Check '{checkName}' on '{tableName}' was not found in catalog."
            );
        }

        // 1. Recipe
        var allowedRecipeStates = GetAllowedValues("recipe", "ck_recipe_value_state");
        var allowedRecipeVisibilities = GetAllowedValues("recipe", "ck_recipe_value_visibility");
        var recipes = ReadFixtureData.CreateRecipes();
        Assert.NotEmpty(recipes);
        foreach (var recipe in recipes)
        {
            Assert.Contains(recipe.State, allowedRecipeStates);
            Assert.Contains(recipe.Visibility, allowedRecipeVisibilities);
        }

        // 2. Recipe Version
        var allowedTargetVolumeBases = GetAllowedValues(
            "recipe_version",
            "ck_recipe_version_value_target_volume_basis"
        );
        var allowedEfficiencyBases = GetAllowedValues(
            "recipe_version",
            "ck_recipe_version_value_efficiency_basis"
        );
        var versions = ReadFixtureData.CreateRecipeVersions();
        Assert.NotEmpty(versions);
        foreach (var version in versions)
        {
            if (version.TargetVolumeBasis != null)
            {
                Assert.Contains(version.TargetVolumeBasis, allowedTargetVolumeBases);
            }
            if (version.EfficiencyBasis != null)
            {
                Assert.Contains(version.EfficiencyBasis, allowedEfficiencyBases);
            }
        }

        // 3. Recipe Ingredient
        var allowedUnits = GetAllowedValues("recipe_ingredient", "ck_recipe_ingredient_value_unit");
        var allowedIngredientKinds = GetAllowedValues(
            "recipe_ingredient",
            "ck_recipe_ingredient_value_ingredient_kind"
        );
        var allowedStages = GetAllowedValues(
            "recipe_ingredient",
            "ck_recipe_ingredient_value_stage"
        );
        var allowedExtractBases = GetAllowedValues(
            "recipe_ingredient",
            "ck_recipe_ingredient_value_extract_basis"
        );
        var allowedConcentrationBases = GetAllowedValues(
            "recipe_ingredient",
            "ck_recipe_ingredient_value_concentration_basis"
        );
        var allowedGrainStates = GetAllowedValues(
            "recipe_ingredient",
            "ck_recipe_ingredient_value_grain_state"
        );
        var ingredients = ReadFixtureData.CreateRecipeIngredients();
        Assert.NotEmpty(ingredients);
        foreach (var ingredient in ingredients)
        {
            Assert.Contains(ingredient.Unit, allowedUnits);
            if (ingredient.IngredientKind != null)
            {
                Assert.Contains(ingredient.IngredientKind, allowedIngredientKinds);
            }
            if (ingredient.Stage != null)
            {
                Assert.Contains(ingredient.Stage, allowedStages);
            }
            if (ingredient.ExtractBasis != null)
            {
                Assert.Contains(ingredient.ExtractBasis, allowedExtractBases);
            }
            if (ingredient.ConcentrationBasis != null)
            {
                Assert.Contains(ingredient.ConcentrationBasis, allowedConcentrationBases);
            }
            if (ingredient.GrainState != null)
            {
                Assert.Contains(ingredient.GrainState, allowedGrainStates);
            }
        }

        // 4. Recipe Step
        var allowedStepKinds = GetAllowedValues("recipe_step", "ck_recipe_step_value_kind");
        var allowedMeasurements = GetAllowedValues(
            "recipe_step",
            "ck_recipe_step_value_expected_measurement"
        );
        var steps = ReadFixtureData.CreateRecipeSteps();
        Assert.NotEmpty(steps);
        foreach (var step in steps)
        {
            Assert.Contains(step.Kind, allowedStepKinds);
            if (step.ExpectedMeasurement != null)
            {
                Assert.Contains(step.ExpectedMeasurement, allowedMeasurements);
            }
        }
    }

    [Fact]
    public void Recipe_step_kinds_strictly_match_catalog_check_constraint_vocabulary()
    {
        var catalogPath = ResolveCatalogPath();

        using var doc = JsonDocument.Parse(File.ReadAllText(catalogPath));
        var tables = doc.RootElement.GetProperty("tables");
        JsonElement? stepTable = null;
        foreach (var t in tables.EnumerateArray())
        {
            if (t.GetProperty("name").GetString() == "recipe_step")
            {
                stepTable = t;
                break;
            }
        }

        Assert.NotNull(stepTable);
        var checks = stepTable.Value.GetProperty("checks");
        string? kindConstraintExpr = null;
        foreach (var c in checks.EnumerateArray())
        {
            if (c.GetProperty("name").GetString() == "ck_recipe_step_value_kind")
            {
                kindConstraintExpr = c.GetProperty("expression").GetString();
                break;
            }
        }

        Assert.NotNull(kindConstraintExpr);
        var matches = Regex.Matches(kindConstraintExpr, @"'([^']+)'");
        var allowedKinds = matches.Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Action", allowedKinds);
        Assert.Contains("Timed", allowedKinds);
        Assert.Contains("Wait", allowedKinds);
        Assert.Contains("Measurement", allowedKinds);
        Assert.Contains("Heating", allowedKinds);
        Assert.Contains("Fermentation", allowedKinds);
        Assert.DoesNotContain("Mash", allowedKinds);
        Assert.DoesNotContain("Rest", allowedKinds);
        Assert.DoesNotContain("Boil", allowedKinds);

        var steps = ReadFixtureData.CreateRecipeSteps();
        Assert.NotEmpty(steps);
        foreach (var step in steps)
        {
            Assert.Contains(step.Kind, allowedKinds);
        }
    }

    [Fact]
    public void Contextual_recipe_hierarchy_and_ownership_invariants_hold()
    {
        var recipes = ReadFixtureData.CreateRecipes().ToDictionary(r => r.Id);
        var recipeVersions = ReadFixtureData.CreateRecipeVersions().ToDictionary(v => v.Id);
        var ingredients = ReadFixtureData.CreateRecipeIngredients().ToDictionary(i => i.Id);
        var steps = ReadFixtureData.CreateRecipeSteps().ToDictionary(s => s.Id);

        // Recipe current pointer consistency
        foreach (var (_, recipe) in recipes)
        {
            if (recipe.CurrentVersionId.HasValue)
            {
                Assert.True(
                    recipeVersions.TryGetValue(
                        recipe.CurrentVersionId.Value,
                        out var currentVersion
                    )
                );
                Assert.Equal(recipe.UserId, currentVersion.UserId);
                Assert.Equal(recipe.Id, currentVersion.RecipeId);
            }
        }

        // Version parent consistency
        foreach (var (_, version) in recipeVersions)
        {
            if (version.ParentVersionId.HasValue)
            {
                Assert.True(
                    recipeVersions.TryGetValue(version.ParentVersionId.Value, out var parentVersion)
                );
                Assert.Equal(version.UserId, parentVersion.UserId);
                Assert.Equal(version.RecipeId, parentVersion.RecipeId);
                Assert.NotEqual(version.Id, parentVersion.Id);
            }
        }

        // Ingredient version consistency
        foreach (var (_, ingredient) in ingredients)
        {
            Assert.True(recipeVersions.TryGetValue(ingredient.RecipeVersionId, out var version));
            Assert.Equal(version.UserId, ingredient.UserId);
        }

        // Step hierarchy and contextual references consistency
        foreach (var (_, step) in steps)
        {
            Assert.True(recipeVersions.TryGetValue(step.RecipeVersionId, out var version));
            Assert.Equal(version.UserId, step.UserId);

            if (step.ParentStepId.HasValue)
            {
                Assert.True(steps.TryGetValue(step.ParentStepId.Value, out var parentStep));
                Assert.Equal(step.RecipeVersionId, parentStep.RecipeVersionId);
                Assert.Equal(step.UserId, parentStep.UserId);
                Assert.NotEqual(step.Id, parentStep.Id);
            }

            if (step.IngredientId.HasValue)
            {
                Assert.True(ingredients.TryGetValue(step.IngredientId.Value, out var ingredient));
                Assert.Equal(step.RecipeVersionId, ingredient.RecipeVersionId);
                Assert.Equal(step.UserId, ingredient.UserId);
            }
        }
    }
}
