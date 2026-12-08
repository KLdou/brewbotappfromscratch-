# Canonical Catalog & Beer Styles Implementation Plan (`DIC-02`–`DIC-05`)

1. Add Application query/result contracts, `ICanonicalIngredientCatalogRepository`, `IBeerStyleReadRepository`, `ICanonicalIngredientCatalogQueries`, `IBeerStyleQueries`, and `NotImplementedException` scaffolds.
2. Register new services in `DependencyInjection.cs`, `PersistentGetFixture.cs`, and all 7 `Postgres.IntegrationTests/Commands/*DatabaseTests.cs` files.
3. Author unit, EF SQL-translation (`ToQueryString()`), and persistent GET tests (`canonical.detail`, `canonical.browse`, `beer_style.search`, `beer_style.detail`) and verify behavioral RED failures.
4. Implement `CanonicalIngredientCatalogQueries`, `BeerStyleQueries`, `CanonicalIngredientCatalogRepository`, and `BeerStyleReadRepository` cleanly with `AsNoTracking()` and pre-projection ordering/paging.
5. Add agent tool cards (`docs/agent-tools/canonical/catalog-and-styles.md` + `docs/agent-tools/README.md`), verify style, Release build (`-m`, `0 Warnings`), concurrent test runs, report, and hand back for dual-Neon review.
