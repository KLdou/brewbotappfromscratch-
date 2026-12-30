namespace BrewBotApp.Application.Communication.Knowledge;

public interface IPilsGuideAttributionService
{
    Guid DocumentVersionId { get; }
    string RelativePath { get; }
    string GitRevision { get; }
    string ContentSha256 { get; }

    GuideStyleIbuAnswer AnswerStyleIbuQuery(StyleIbuGuideQuery query);

    SavedSourcesRenderResult RenderSavedSources(
        SavedAnswerSourcesRequest request,
        SavedAnswerSourcesSnapshot snapshot
    );
}
