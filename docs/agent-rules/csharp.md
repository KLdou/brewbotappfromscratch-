# C# dependencies and style

- Interfaces by default for behavioral dependencies (services, repositories, handlers, adapters);
  not DTOs, EF rows, static utilities, or private helpers. Register typed interfaces at composition
  root; constructor DI; keep `IUnitOfWork`, `DbContext`, and repos scoped to one request/operation
  (no nested provider/context). Limit `IServiceProvider` resolution strictly to Infrastructure's
  `GetRepository<T>()` boundary.
- Keep the SDK pinned in [global.json](../../global.json) and package versions in
  [Directory.Packages.props](../../Directory.Packages.props).
- C# rules: nullable reference types, deterministic decimal
  persistence (no calculation inputs in generic JSON), four-space indent, file-scoped namespaces,
  one main responsibility per file. Always brace control flow; qualify instance fields with `this`;
  use `lowerCamelCase` without underscores for private fields, including static fields.
  Qualify static fields with the declaring type where needed. Do not rename public contracts,
  locals or parameters (including primary constructor parameters) to satisfy field naming.
  Before final build/commit follow [docs/development/csharpier.md](../development/csharpier.md)
  (`dotnet tool restore`,
  `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`,
  `dotnet csharpier format .`, `scripts/check-code-style.ps1`; rename private fields semantically
  for IDE1006). IDE0009 requires the `scripts/check-code-style.ps1` command check even with
  `EnforceCodeStyleInBuild` enabled.
