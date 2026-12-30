using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Application.WaterChemistry.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class RecipeWaterDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Recipe_commands_persist_step_hierarchy_immutable_revisions_metadata_and_archive_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);

        var t0 = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        // 1. Create recipe with 3-level step hierarchy (child/grandchild preceding root)
        CreateRecipeResult created;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeAsync(
                    new CreateRecipeCommand(
                        IdempotencyKey: "  rw-rec-create-1  ",
                        Name: "  Classic Czech Pilsner  ",
                        Visibility: "unlisted",
                        Targets: new RecipeTargetsInput(
                            TargetVolumeMl: 20000m,
                            TargetVolumeBasis: "intofermenter",
                            TargetOgBrix: 12.1234567m,
                            TargetFgBrix: 2.5m,
                            TargetAbvPercent: 4.9m,
                            TargetIbu: 38m,
                            TargetColorEbc: 8.5m,
                            EfficiencyPercent: 75m,
                            EfficiencyBasis: "mashextraction"
                        ),
                        Source: new RecipeSourceInput(
                            SourceKind: "  manual ",
                            SourceName: "  BrewBook  ",
                            SourceRawJson: "{\"v\":1}"
                        ),
                        Ingredients:
                        [
                            new RecipeIngredientInput(
                                OriginalName: "  Weyermann Pilsner  ",
                                Amount: 4500m,
                                Unit: "G",
                                Position: 0,
                                Stage: "mash",
                                ClientKey: "malt-1",
                                IngredientKind: "malt",
                                ExtractPercent: 80m,
                                ExtractBasis: "drybasis"
                            ),
                            new RecipeIngredientInput(
                                OriginalName: "Saaz",
                                Amount: 60m,
                                Unit: "g",
                                Position: 1,
                                Stage: "boil",
                                ClientKey: "hop-1",
                                IngredientKind: "hop",
                                AlphaAcidPercent: 3.5m
                            ),
                        ],
                        Steps:
                        [
                            new RecipeStepInput(
                                Kind: "action",
                                Position: 0,
                                Name: "  Stir mash  ",
                                ClientKey: "grandchild-stir",
                                ParentStepClientKey: "child-mash-in"
                            ),
                            new RecipeStepInput(
                                Kind: "action",
                                Position: 0,
                                Name: "  Mash in  ",
                                ClientKey: "child-mash-in",
                                ParentStepClientKey: "root-mash",
                                IngredientClientKey: "malt-1"
                            ),
                            new RecipeStepInput(
                                Kind: "timed",
                                Position: 0,
                                Name: "Mash Phase",
                                ClientKey: "root-mash",
                                DurationSeconds: 3600,
                                TemperatureMinC: 65m,
                                TemperatureMaxC: 67m
                            ),
                            new RecipeStepInput(
                                Kind: "timed",
                                Position: 1,
                                Name: "Boil Hop Addition",
                                ClientKey: "boil-hop",
                                IngredientClientKey: "hop-1",
                                DurationSeconds: 3600,
                                RelativeOffsetSeconds: 0
                            ),
                        ],
                        InternalNotes: "  private note  ",
                        PublicNotes: "  crisp lager  "
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.False(created.WasReplayed);
        }

        var recipeId = created.Recipe.Recipe.RecipeId;
        var v1Id = created.Recipe.CurrentVersionId;

        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal(ownerA, recipe.UserId);
            Assert.Equal("Classic Czech Pilsner", recipe.Name);
            Assert.Equal("Unlisted", recipe.Visibility);
            Assert.Equal(v1Id, recipe.CurrentVersionId);
            Assert.Equal("private note", recipe.InternalNotes);
            Assert.Equal("crisp lager", recipe.PublicNotes);
            Assert.Equal(1L, recipe.ConcurrencyVersion);
            Assert.Null(recipe.ArchivedAt);
            Assert.Equal(t0, recipe.CreatedAt);
            Assert.Equal(t0, recipe.UpdatedAt);

            var v1 = await verify
                .Set<RecipeVersionRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == v1Id);
            Assert.Equal(1, v1.RevisionNumber);
            Assert.Null(v1.ParentVersionId);
            Assert.Equal(12.123457m, v1.TargetOgBrix);
            Assert.Equal("IntoFermenter", v1.TargetVolumeBasis);
            Assert.Equal("MashExtraction", v1.EfficiencyBasis);
            Assert.Equal("Manual", v1.SourceKind);
            Assert.Equal("BrewBook", v1.SourceName);

            var ingredients = await verify
                .Set<RecipeIngredientRow>()
                .AsNoTracking()
                .Where(x => x.RecipeVersionId == v1Id)
                .OrderBy(x => x.Position)
                .ToListAsync();
            Assert.Equal(2, ingredients.Count);
            var maltRow = ingredients.Single(x => x.OriginalName == "Weyermann Pilsner");
            var hopRow = ingredients.Single(x => x.OriginalName == "Saaz");

            var steps = await verify
                .Set<RecipeStepRow>()
                .AsNoTracking()
                .Where(x => x.RecipeVersionId == v1Id)
                .ToListAsync();
            Assert.Equal(4, steps.Count);
            var rootMash = steps.Single(x => x.Name == "Mash Phase");
            var childMashIn = steps.Single(x => x.Name == "Mash in");
            var grandchildStir = steps.Single(x => x.Name == "Stir mash");
            var boilHop = steps.Single(x => x.Name == "Boil Hop Addition");

            Assert.Null(rootMash.ParentStepId);
            Assert.Equal(rootMash.Id, childMashIn.ParentStepId);
            Assert.Equal(maltRow.Id, childMashIn.IngredientId);
            Assert.Equal(childMashIn.Id, grandchildStir.ParentStepId);
            Assert.Null(boilHop.ParentStepId);
            Assert.Equal(hopRow.Id, boilHop.IngredientId);
        }

        // 2. Create revision v2: v1 history must remain immutable while head advances to v2
        var t1 = t0.AddMinutes(10);
        clock.SetUtcNow(t1);
        CreateRecipeRevisionResult rev2;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand(
                        IdempotencyKey: "rw-rec-rev-2",
                        RecipeId: recipeId,
                        ExpectedConcurrencyVersion: 1L,
                        NameSnapshot: "Classic Czech Pilsner v2",
                        Ingredients:
                        [
                            new RecipeIngredientInput(
                                OriginalName: "Bohemian Pilsner",
                                Amount: 5000m,
                                Unit: "g",
                                Position: 0,
                                Stage: "mash",
                                IngredientKind: "malt"
                            ),
                        ],
                        Steps:
                        [
                            new RecipeStepInput(
                                Kind: "timed",
                                Position: 0,
                                Name: "Single Infusion",
                                DurationSeconds: 3600
                            ),
                        ]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            rev2 = res.Value!;
            Assert.False(rev2.WasReplayed);
        }

        var v2Id = rev2.Recipe.CurrentVersionId;
        Assert.NotEqual(v1Id, v2Id);

        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal(v2Id, recipe.CurrentVersionId);
            Assert.Equal(2L, recipe.ConcurrencyVersion);
            Assert.Equal(t1, recipe.UpdatedAt);

            var versions = await verify
                .Set<RecipeVersionRow>()
                .AsNoTracking()
                .Where(x => x.RecipeId == recipeId)
                .OrderBy(x => x.RevisionNumber)
                .ToListAsync();
            Assert.Equal(2, versions.Count);
            Assert.Equal(v1Id, versions[0].Id);
            Assert.Equal(1, versions[0].RevisionNumber);
            Assert.Equal("Classic Czech Pilsner", versions[0].NameSnapshot);
            Assert.Equal(v2Id, versions[1].Id);
            Assert.Equal(2, versions[1].RevisionNumber);
            Assert.Equal(v1Id, versions[1].ParentVersionId);
            Assert.Equal("Classic Czech Pilsner v2", versions[1].NameSnapshot);

            // v1 ingredients and steps untouched
            Assert.Equal(
                2,
                await verify.Set<RecipeIngredientRow>().CountAsync(x => x.RecipeVersionId == v1Id)
            );
            Assert.Equal(
                4,
                await verify.Set<RecipeStepRow>().CountAsync(x => x.RecipeVersionId == v1Id)
            );
            // v2 ingredients and steps persisted
            Assert.Equal(
                1,
                await verify.Set<RecipeIngredientRow>().CountAsync(x => x.RecipeVersionId == v2Id)
            );
            Assert.Equal(
                1,
                await verify.Set<RecipeStepRow>().CountAsync(x => x.RecipeVersionId == v2Id)
            );
        }

        // 3. Update metadata without creating a new revision
        var t2 = t1.AddMinutes(10);
        clock.SetUtcNow(t2);
        UpdateRecipeMetadataResult meta;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .UpdateRecipeMetadataAsync(
                    new UpdateRecipeMetadataCommand(
                        IdempotencyKey: "rw-rec-meta-1",
                        RecipeId: recipeId,
                        ExpectedConcurrencyVersion: 2L,
                        Name: RecipeFieldPatch<string>.Set("  Bohemian Pilsner  "),
                        Visibility: RecipeFieldPatch<string>.Set("private"),
                        InternalNotes: RecipeFieldPatch<string?>.Clear,
                        PublicNotes: RecipeFieldPatch<string?>.Set("  refined notes  ")
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            meta = res.Value!;
            Assert.False(meta.WasReplayed);
            Assert.False(meta.CreatedNewRevision);
        }

        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal("Bohemian Pilsner", recipe.Name);
            Assert.Equal("Private", recipe.Visibility);
            Assert.Null(recipe.InternalNotes);
            Assert.Equal("refined notes", recipe.PublicNotes);
            Assert.Equal(v2Id, recipe.CurrentVersionId);
            Assert.Equal(3L, recipe.ConcurrencyVersion);
            Assert.Equal(t2, recipe.UpdatedAt);
            Assert.Equal(
                2,
                await verify.Set<RecipeVersionRow>().CountAsync(x => x.RecipeId == recipeId)
            );
        }

        // 4. Archive recipe
        var t3 = t2.AddMinutes(10);
        clock.SetUtcNow(t3);
        ArchiveRecipeResult archived;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .ArchiveRecipeAsync(
                    new ArchiveRecipeCommand(
                        IdempotencyKey: "rw-rec-arch-1",
                        RecipeId: recipeId,
                        ExpectedConcurrencyVersion: 3L
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archived = res.Value!;
            Assert.False(archived.WasReplayed);
            Assert.Equal(t3, archived.ArchivedAt);
            Assert.Equal(4L, archived.ConcurrencyVersion);
        }

        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal(t3, recipe.ArchivedAt);
            Assert.Equal(4L, recipe.ConcurrencyVersion);
            Assert.Equal(t3, recipe.UpdatedAt);
        }
    }

    [Fact]
    public async Task Recipe_commands_enforce_replay_cross_owner_isolation_and_stale_version_conflict_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedOwnerAsync(ownerB);

        var t0 = new DateTimeOffset(2026, 12, 29, 11, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        var createCmd = new CreateRecipeCommand(
            IdempotencyKey: "rw-rec-iso-create",
            Name: "Owner A IPA",
            Ingredients:
            [
                new RecipeIngredientInput(
                    "Pale Malt",
                    5000m,
                    "g",
                    0,
                    "mash",
                    IngredientKind: "malt"
                ),
            ]
        );

        CreateRecipeResult created;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeAsync(createCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.False(created.WasReplayed);
        }

        var recipeId = created.Recipe.Recipe.RecipeId;

        // Replay CreateRecipeAsync without duplicate effects
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeAsync(createCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(created.OperationId, replay.Value.OperationId);
            Assert.Equal(recipeId, replay.Value.Recipe.Recipe.RecipeId);
        }

        await using (var verify = this.CreateDbContext())
        {
            Assert.Equal(1, await verify.Set<RecipeRow>().CountAsync(x => x.UserId == ownerA));
        }

        // Cross-owner isolation: ownerB cannot revise, update metadata, or archive ownerA's recipe
        await using (var scope = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var revRes = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand(
                        "rw-rec-iso-b-rev",
                        recipeId,
                        1L,
                        [new RecipeIngredientInput("Pilsner", 4000m, "g", 0, "mash")]
                    )
                );
            Assert.False(revRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, revRes.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var metaRes = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .UpdateRecipeMetadataAsync(
                    new UpdateRecipeMetadataCommand(
                        "rw-rec-iso-b-meta",
                        recipeId,
                        1L,
                        Name: RecipeFieldPatch<string>.Set("Hijacked")
                    )
                );
            Assert.False(metaRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, metaRes.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var archRes = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .ArchiveRecipeAsync(new ArchiveRecipeCommand("rw-rec-iso-b-arch", recipeId, 1L));
            Assert.False(archRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, archRes.Error!.Kind);
        }

        // Advance ownerA recipe to version 2 via UpdateRecipeMetadataAsync + replay
        var metaCmd = new UpdateRecipeMetadataCommand(
            "rw-rec-iso-meta",
            recipeId,
            1L,
            Name: RecipeFieldPatch<string>.Set("Owner A IPA Updated")
        );
        UpdateRecipeMetadataResult metaResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .UpdateRecipeMetadataAsync(metaCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            metaResult = res.Value!;
            Assert.False(metaResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .UpdateRecipeMetadataAsync(metaCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(metaResult.OperationId, replay.Value.OperationId);
        }

        // Stale-version conflict (expected 1L when current is 2L)
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleRev = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeRevisionAsync(
                    new CreateRecipeRevisionCommand(
                        "rw-rec-stale-rev",
                        recipeId,
                        1L,
                        [new RecipeIngredientInput("Maris Otter", 5000m, "g", 0, "mash")]
                    )
                );
            Assert.False(staleRev.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleRev.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleMeta = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .UpdateRecipeMetadataAsync(
                    new UpdateRecipeMetadataCommand(
                        "rw-rec-stale-meta",
                        recipeId,
                        1L,
                        Name: RecipeFieldPatch<string>.Set("Stale Name")
                    )
                );
            Assert.False(staleMeta.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleMeta.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleArch = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .ArchiveRecipeAsync(new ArchiveRecipeCommand("rw-rec-stale-arch", recipeId, 1L));
            Assert.False(staleArch.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleArch.Error!.Kind);
        }

        // Verify persisted state remained intact after cross-owner and stale-version rejections
        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal("Owner A IPA Updated", recipe.Name);
            Assert.Equal(2L, recipe.ConcurrencyVersion);
            Assert.Null(recipe.ArchivedAt);
            Assert.Equal(
                1,
                await verify.Set<RecipeVersionRow>().CountAsync(x => x.RecipeId == recipeId)
            );
        }

        // CreateRecipeRevisionAsync + replay
        var revCmd = new CreateRecipeRevisionCommand(
            "rw-rec-iso-rev",
            recipeId,
            2L,
            [new RecipeIngredientInput("Golden Promise", 5200m, "g", 0, "mash")]
        );
        CreateRecipeRevisionResult revResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeRevisionAsync(revCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            revResult = res.Value!;
            Assert.False(revResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .CreateRecipeRevisionAsync(revCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(revResult.OperationId, replay.Value.OperationId);
        }

        // ArchiveRecipeAsync + replay
        var archCmd = new ArchiveRecipeCommand("rw-rec-iso-arch", recipeId, 3L);
        ArchiveRecipeResult archResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .ArchiveRecipeAsync(archCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archResult = res.Value!;
            Assert.False(archResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IRecipeCommands>()
                .ArchiveRecipeAsync(archCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(archResult.OperationId, replay.Value.OperationId);
        }

        await using (var verify = this.CreateDbContext())
        {
            var recipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipeId);
            Assert.Equal(4L, recipe.ConcurrencyVersion);
            Assert.NotNull(recipe.ArchivedAt);
            Assert.Equal(
                2,
                await verify.Set<RecipeVersionRow>().CountAsync(x => x.RecipeId == recipeId)
            );
        }
    }

    [Fact]
    public async Task Water_profile_commands_persist_normalization_patch_semantics_and_archive_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);

        var t0 = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        // 1. Create water profile with chemistry normalization/precision
        CreateWaterProfileResult created;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .CreateProfileAsync(
                    new CreateWaterProfileCommand(
                        IdempotencyKey: "  rw-wp-create-1  ",
                        Name: "  Minsk Tap Water  ",
                        CaPpm: 55.1234567m,
                        MgPpm: 12.9876543m,
                        NaPpm: 8.5m,
                        ClPpm: 14.25m,
                        So4Ppm: 22.75m,
                        Hco3Ppm: 180.5m,
                        Ph: 7.4567891m,
                        Notes: "  municipal supply  "
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.False(created.WasReplayed);
            Assert.Equal(7.456789m, created.Profile.Ph);
        }

        var profileId = created.Profile.WaterProfileId;

        await using (var verify = this.CreateDbContext())
        {
            var row = await verify
                .Set<WaterProfileRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == profileId);
            Assert.Equal(ownerA, row.UserId);
            Assert.Equal("Minsk Tap Water", row.Name);
            Assert.Equal(55.123457m, row.CaPpm);
            Assert.Equal(12.987654m, row.MgPpm);
            Assert.Equal(8.5m, row.NaPpm);
            Assert.Equal(14.25m, row.ClPpm);
            Assert.Equal(22.75m, row.So4Ppm);
            Assert.Equal(180.5m, row.Hco3Ppm);
            Assert.Equal(7.456789m, row.Ph);
            Assert.Equal("municipal supply", row.Notes);
            Assert.Equal(1L, row.ConcurrencyVersion);
            Assert.Null(row.ArchivedAt);
            Assert.Equal(t0, row.CreatedAt);
            Assert.Equal(t0, row.UpdatedAt);
        }

        // 2. Patch semantics: Set CaPpm, Clear MgPpm & Notes, leave unrelated fields Unchanged
        var t1 = t0.AddMinutes(15);
        clock.SetUtcNow(t1);
        UpdateWaterProfileResult updated;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        IdempotencyKey: "rw-wp-update-1",
                        WaterProfileId: profileId,
                        ExpectedConcurrencyVersion: 1L,
                        CaPpm: WaterProfileFieldPatch<decimal?>.Set(60.1234567m),
                        MgPpm: WaterProfileFieldPatch<decimal?>.Clear,
                        Notes: WaterProfileFieldPatch<string>.Clear
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            updated = res.Value!;
            Assert.False(updated.WasReplayed);
        }

        await using (var verify = this.CreateDbContext())
        {
            var row = await verify
                .Set<WaterProfileRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == profileId);
            Assert.Equal(60.123457m, row.CaPpm);
            Assert.Null(row.MgPpm);
            Assert.Null(row.Notes);
            // Unrelated fields preserved
            Assert.Equal("Minsk Tap Water", row.Name);
            Assert.Equal(8.5m, row.NaPpm);
            Assert.Equal(14.25m, row.ClPpm);
            Assert.Equal(22.75m, row.So4Ppm);
            Assert.Equal(180.5m, row.Hco3Ppm);
            Assert.Equal(7.456789m, row.Ph);
            Assert.Equal(2L, row.ConcurrencyVersion);
            Assert.Equal(t1, row.UpdatedAt);
            Assert.Null(row.ArchivedAt);
        }

        // 3. Archive water profile
        var t2 = t1.AddMinutes(15);
        clock.SetUtcNow(t2);
        ArchiveWaterProfileResult archived;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .ArchiveProfileAsync(
                    new ArchiveWaterProfileCommand(
                        IdempotencyKey: "rw-wp-arch-1",
                        WaterProfileId: profileId,
                        ExpectedConcurrencyVersion: 2L,
                        Reason: "  replaced by RO  "
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archived = res.Value!;
            Assert.False(archived.WasReplayed);
            Assert.Equal(t2, archived.ArchivedAt);
            Assert.Equal(3L, archived.ConcurrencyVersion);
        }

        await using (var verify = this.CreateDbContext())
        {
            var row = await verify
                .Set<WaterProfileRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == profileId);
            Assert.Equal(t2, row.ArchivedAt);
            Assert.Equal(3L, row.ConcurrencyVersion);
            Assert.Equal(t2, row.UpdatedAt);
        }
    }

    [Fact]
    public async Task Water_profile_commands_enforce_replay_cross_owner_isolation_and_stale_version_conflict_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedOwnerAsync(ownerB);

        var t0 = new DateTimeOffset(2026, 12, 29, 13, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        CreateWaterProfileResult created;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .CreateProfileAsync(
                    new CreateWaterProfileCommand(
                        IdempotencyKey: "rw-wp-iso-create",
                        Name: "Owner A RO",
                        CaPpm: 55.1234567m,
                        ClPpm: 10m
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.False(created.WasReplayed);
        }

        var profileId = created.Profile.WaterProfileId;

        // Replay CreateProfileAsync with equivalent normalized precision without duplicate effects
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .CreateProfileAsync(
                    new CreateWaterProfileCommand(
                        IdempotencyKey: "rw-wp-iso-create",
                        Name: "Owner A RO",
                        CaPpm: 55.123457m,
                        ClPpm: 10m
                    )
                );
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(created.OperationId, replay.Value.OperationId);
            Assert.Equal(profileId, replay.Value.Profile.WaterProfileId);
        }

        await using (var verify = this.CreateDbContext())
        {
            Assert.Equal(
                1,
                await verify.Set<WaterProfileRow>().CountAsync(x => x.UserId == ownerA)
            );
        }

        // Cross-owner isolation: ownerB cannot update or archive ownerA's profile
        await using (var scope = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var updRes = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "rw-wp-iso-b-upd",
                        profileId,
                        1L,
                        Name: WaterProfileFieldPatch<string>.Set("Hijacked")
                    )
                );
            Assert.False(updRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, updRes.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var archRes = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .ArchiveProfileAsync(
                    new ArchiveWaterProfileCommand("rw-wp-iso-b-arch", profileId, 1L)
                );
            Assert.False(archRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, archRes.Error!.Kind);
        }

        // Update as ownerA (v1 -> v2) + replay
        var updCmd = new UpdateWaterProfileCommand(
            "rw-wp-iso-upd",
            profileId,
            1L,
            CaPpm: WaterProfileFieldPatch<decimal?>.Set(75m)
        );
        UpdateWaterProfileResult updResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .UpdateProfileAsync(updCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            updResult = res.Value!;
            Assert.False(updResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .UpdateProfileAsync(updCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(updResult.OperationId, replay.Value.OperationId);
        }

        // Stale-version conflict (expected 1L when current is 2L)
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleUpd = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .UpdateProfileAsync(
                    new UpdateWaterProfileCommand(
                        "rw-wp-stale-upd",
                        profileId,
                        1L,
                        CaPpm: WaterProfileFieldPatch<decimal?>.Set(99m)
                    )
                );
            Assert.False(staleUpd.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleUpd.Error!.Kind);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleArch = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .ArchiveProfileAsync(
                    new ArchiveWaterProfileCommand("rw-wp-stale-arch", profileId, 1L)
                );
            Assert.False(staleArch.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleArch.Error!.Kind);
        }

        // Verify persisted state remained intact after cross-owner and stale-version rejections
        await using (var verify = this.CreateDbContext())
        {
            var row = await verify
                .Set<WaterProfileRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == profileId);
            Assert.Equal("Owner A RO", row.Name);
            Assert.Equal(75m, row.CaPpm);
            Assert.Equal(10m, row.ClPpm);
            Assert.Equal(2L, row.ConcurrencyVersion);
            Assert.Null(row.ArchivedAt);
        }

        // Archive as ownerA (v2 -> v3) + replay
        var archCmd = new ArchiveWaterProfileCommand("rw-wp-iso-arch", profileId, 2L, "done");
        ArchiveWaterProfileResult archResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .ArchiveProfileAsync(archCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archResult = res.Value!;
            Assert.False(archResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IWaterProfileCommands>()
                .ArchiveProfileAsync(archCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(archResult.OperationId, replay.Value.OperationId);
        }

        await using (var verify = this.CreateDbContext())
        {
            var row = await verify
                .Set<WaterProfileRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == profileId);
            Assert.Equal(3L, row.ConcurrencyVersion);
            Assert.NotNull(row.ArchivedAt);
        }
    }

    private BrewBotDbContext CreateDbContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
                .Options
        );

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        await using var connection =
            await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select current_database()";
        var currentDatabase = (string?)await command.ExecuteScalarAsync();
        Assert.Equal(this.fixture.Lease.DatabaseName, currentDatabase);
    }

    private async Task SeedOwnerAsync(Guid ownerId)
    {
        await using var context = this.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        context
            .Set<AppUserRow>()
            .Add(
                new AppUserRow
                {
                    Id = ownerId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private sealed class ControlledTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => this.utcNow;

        public void SetUtcNow(DateTimeOffset value) => this.utcNow = value;
    }
}
