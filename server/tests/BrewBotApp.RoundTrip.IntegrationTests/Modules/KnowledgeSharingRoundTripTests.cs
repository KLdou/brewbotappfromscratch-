using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class KnowledgeSharingRoundTripTests
{
    [Fact]
    public async Task Documents_and_sharing_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = KnowledgeSharingGraph.Create();
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    write.AppUsers.Add(graph.User);
                    write.AppUsers.Add(graph.RecipePlan.User);
                    write.AppUsers.Add(graph.Communication.User);
                    write.Set<DomainOperationRow>().Add(graph.RecipePlan.Operation);
                    write.Set<RecipeRow>().Add(graph.RecipePlan.Recipe);
                    write.Set<RecipeVersionRow>().Add(graph.RecipePlan.RecipeVersion);
                    write.BrewPlans.Add(graph.RecipePlan.Plan);
                    write.Set<UserIdentityRow>().Add(graph.Communication.Identity);
                    write.Set<TelegramInboxRow>().Add(graph.Communication.Inbox);
                    write.Set<ConversationRow>().Add(graph.Communication.Conversation);
                    write.Set<KnowledgeDocumentRow>().Add(graph.Document);
                    write.Set<AssetRow>().Add(graph.Asset);
                    await scope.FlushAsync(token);
                    graph.RecipePlan.Recipe.CurrentVersionId = graph.RecipePlan.RecipeVersion.Id;
                    graph.RecipePlan.Revision.BrewPlan = graph.RecipePlan.Plan;
                    graph.RecipePlan.Plan.FrozenRevisionId = graph.RecipePlan.Revision.Id;
                    graph.RecipePlan.Plan.FrozenAt = graph.Session.StartedAt;
                    write.Set<BrewPlanRevisionRow>().Add(graph.RecipePlan.Revision);
                    graph.Document.CurrentVersionId = graph.Version.Id;
                    graph.Document.KnowledgeDocumentVersion = graph.Version;
                    write.Set<KnowledgeDocumentVersionRow>().Add(graph.Version);
                    write.Set<KnowledgeChunkRow>().Add(graph.Chunk);
                    await scope.FlushAsync(token);
                    write.Set<ConversationMessageRow>().Add(graph.Communication.Message);
                    write.Set<BrewSessionRow>().Add(graph.Session);
                    write.Set<AnswerSourceRow>().Add(graph.AnswerSource);
                    write.Set<RecipeShareRow>().Add(graph.RecipeShare);
                    write.Set<BrewSessionShareRow>().Add(graph.SessionShare);
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var document = await read.Set<KnowledgeDocumentRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.KnowledgeDocumentVersion)
            .Include(row => row.KnowledgeDocumentVersionItems)
                .ThenInclude(version => version.KnowledgeChunkItems)
            .SingleAsync(row => row.Id == graph.Document.Id);
        Assert.Equal(graph.Version.Id, document.CurrentVersionId);
        Assert.Equal(graph.Version.Id, document.KnowledgeDocumentVersion!.Id);
        Assert.Equal(
            graph.Chunk.Id,
            document.KnowledgeDocumentVersionItems.Single().KnowledgeChunkItems.Single().Id
        );
        Assert.Contains(
            "pilsner",
            document
                .KnowledgeDocumentVersionItems.Single()
                .KnowledgeChunkItems.Single()
                .SearchText.ToString(),
            StringComparison.OrdinalIgnoreCase
        );
        var chunk = await read.Set<KnowledgeChunkRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Chunk.Id);
        Assert.Equal("Pilsner malt needs measured water chemistry.", chunk.Text);
        Assert.Contains("pilsner", chunk.SearchText.ToString(), StringComparison.OrdinalIgnoreCase);
        var asset = await read.Set<AssetRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Asset.Id);
        Assert.Equal(2048, asset.SizeBytes);
        Assert.Equal(new string('e', 64), asset.ContentHash);
        var version = await read.Set<KnowledgeDocumentVersionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Version.Id);
        Assert.Equal("2026.10", version.Edition);
        Assert.Equal(new string('c', 64), version.ContentHash);

        var answerSource = await read.Set<AnswerSourceRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.ConversationMessage)
                .ThenInclude(message => message.AnswerSourceItems)
            .Include(row => row.KnowledgeChunk)
            .SingleAsync(row => row.Id == graph.AnswerSource.Id);
        Assert.Equal(graph.Communication.Message.Id, answerSource.MessageId);
        Assert.Equal(graph.Chunk.Id, answerSource.KnowledgeChunk!.Id);
        Assert.Equal("Rag", answerSource.Kind);
        Assert.Equal(0.987654m, answerSource.RetrievalScore);
        Assert.Same(answerSource, answerSource.ConversationMessage.AnswerSourceItems.Single());

        var recipeShare = await read.Set<RecipeShareRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.Recipe)
                .ThenInclude(recipe => recipe.RecipeShareItems)
            .Include(row => row.RecipeVersion)
            .SingleAsync(row => row.Id == graph.RecipeShare.Id);
        Assert.Equal(graph.RecipePlan.RecipeVersion.Id, recipeShare.RecipeVersionId);
        Assert.Equal(32, recipeShare.TokenDigest.Length);
        Assert.Equal(graph.RecipePlan.Recipe.Id, recipeShare.Recipe.Id);
        Assert.Equal(graph.RecipePlan.RecipeVersion.Id, recipeShare.RecipeVersion.Id);
        Assert.Same(recipeShare, recipeShare.Recipe.RecipeShareItems.Single());

        var sessionShare = await read.Set<BrewSessionShareRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSession)
                .ThenInclude(session => session.BrewSessionShareItems)
            .SingleAsync(row => row.Id == graph.SessionShare.Id);
        Assert.Equal(graph.Session.Id, sessionShare.BrewSessionId);
        Assert.Equal(32, sessionShare.TokenDigest.Length);
        Assert.Equal("Shared brew session", sessionShare.BrewSession.Name);
        Assert.Same(sessionShare, sessionShare.BrewSession.BrewSessionShareItems.Single());
    }
}
