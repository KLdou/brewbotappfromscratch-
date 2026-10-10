namespace BrewBotApp.Application.Canonical;

public sealed record CanonicalHierarchyNode(Guid Id, Guid? ParentId, string Kind, string Name);
