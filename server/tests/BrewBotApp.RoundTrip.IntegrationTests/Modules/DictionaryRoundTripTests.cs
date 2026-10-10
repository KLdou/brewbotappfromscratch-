using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class DictionaryRoundTripTests
{
    [Fact]
    public async Task Canonical_and_reference_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = DictionaryGraph.Create();
        await using (var context = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(context);
            await new EfUnitOfWork(context, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    context.Set<KnowledgeDocumentRow>().Add(graph.Document);
                    context.Set<CanonicalIngredientRow>().Add(graph.Parent);
                    context.Set<IngredientTagRow>().Add(graph.Tag);
                    context.Set<BeerStyleRow>().Add(graph.Style);
                    await scope.FlushAsync(token);

                    graph.Document.KnowledgeDocumentVersion = graph.DocumentVersion;
                    graph.Document.CurrentVersionId = graph.DocumentVersion.Id;
                    graph.Child.CanonicalIngredient = graph.Parent;
                    graph.TagMap.CanonicalIngredient = graph.Child;
                    graph.TagMap.IngredientTag = graph.Tag;
                    context.Set<KnowledgeDocumentVersionRow>().Add(graph.DocumentVersion);
                    context.Set<CanonicalIngredientRow>().Add(graph.Child);
                    context.Set<CanonicalIngredientTagRow>().Add(graph.TagMap);
                    context.Set<IngredientReferenceRow>().Add(graph.Reference);
                    context.Set<CalculationPolicyRow>().Add(graph.Policy);
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var child = await read.Set<CanonicalIngredientRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.CanonicalIngredient)
            .Include(row => row.CanonicalIngredientTagItems)
                .ThenInclude(map => map.IngredientTag)
            .SingleAsync(row => row.Id == graph.Child.Id);
        Assert.Equal("Pilsner malt", child.Name);
        Assert.Equal(new[] { "Pils", "Pilsener" }, child.Aliases);
        Assert.Equal(graph.Parent.Id, child.ParentId);
        Assert.Equal("Base Malt", child.CanonicalIngredient!.Name);
        Assert.Equal("Base malt", child.CanonicalIngredientTagItems.Single().IngredientTag.Name);

        var reference = await read.Set<IngredientReferenceRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Reference.Id);
        Assert.Equal(80.123456m, reference.ExtractPercent);
        Assert.Null(reference.ColorEbc);
        var policy = await read.Set<CalculationPolicyRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Policy.Id);
        Assert.Equal(72.123456m, policy.InitialEfficiencyPercent);
        var style = await read.Set<BeerStyleRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Style.Id);
        Assert.Equal(10.000001m, style.OgBrixMin);
        var document = await read.Set<KnowledgeDocumentRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.KnowledgeDocumentVersion)
            .Include(row => row.KnowledgeDocumentVersionItems)
            .SingleAsync(row => row.Id == graph.Document.Id);
        Assert.Equal(graph.DocumentVersion.Id, document.CurrentVersionId);
        Assert.Equal(
            "canonical Pilsner malt facts",
            document.KnowledgeDocumentVersion!.ContentText
        );
        Assert.Equal(graph.DocumentVersion.Id, document.KnowledgeDocumentVersionItems.Single().Id);
        Assert.Equal(
            graph.Tag.Id,
            (
                await read.Set<IngredientTagRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.Id == graph.Tag.Id)
            ).Id
        );
        Assert.Equal(
            graph.Tag.Id,
            (
                await read.Set<CanonicalIngredientTagRow>()
                    .AsNoTracking()
                    .SingleAsync(row => row.CanonicalIngredientId == graph.Child.Id)
            ).TagId
        );
    }
}
