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
  Formatting runs at pre-commit, not in task gates. See
  [docs/development/csharpier.md](../development/csharpier.md) for setup and manual verification.
  Rename private fields semantically for IDE1006. IDE0009 still needs the command check in the hook.
