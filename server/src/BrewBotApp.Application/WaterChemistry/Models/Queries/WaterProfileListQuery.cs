namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterProfileListQuery(
    string? Text = null,
    bool IncludeArchived = false,
    int Offset = 0,
    int Limit = 50
);
