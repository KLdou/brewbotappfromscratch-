# CSharpier repository formatting — TOOL-FMT-01

User explicitly requested installing the latest CSharpier, formatting the project and following
its rules for future code. This is a mechanical tooling/style task; no domain behavior redesign.
Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`, branch
`feat/application-inventory`, baseline `2c15c00`. Existing feature remains pending user acceptance.
Executor: selected Luna/native gpt-6-luna medium, isolated context; Codex reviews and commits.

Latest stable verified 2026-10-10: **1.3.0**, both NuGet flat-container live index and
[NuGet](https://www.nuget.org/packages/CSharpier/). Context7 resolve `/belav/csharpier` then
query confirmed local manifest installation and default format/check behavior;
[CLI](https://csharpier.com/docs/CLI) documents built-in formatting validation and generated-file exclusions.

## Exact scope

- Add `csharpier` version `1.3.0` to existing `.config/dotnet-tools.json`; retain dotnet-ef.
- Use standard CSharpier configuration, including four spaces and default line wrapping.
  Do not add formatter overrides or disable validation. Respect default generated-file and gitignore exclusions.
- Run `dotnet tool restore`, `dotnet csharpier --version`, `dotnet csharpier format .`,
  then `dotnet csharpier check .` from worktree root. Apply only formatter-produced C#/XML
  changes, including project/props files it supports. Do not format old project/other worktrees.
- Amend worktree `AGENTS.md` Dependencies and style: CSharpier manifest is formatting authority;
  author compatible code, run restore+format+check after editing/before final build/commit.
  File-scoped namespaces and single responsibilities remain architectural rules.
- Add short `docs/development/csharpier.md` with pinned version, defaults, restore/format/check
  commands, generated-file behavior and editor integration link. No editor settings/global tool install,
  extra packages, MSBuild mutation, hooks or new CI workflow.
- No business changes, schema changes, dependency upgrades or tests mirroring formatter behavior.
  `.config/dotnet-tools.json`, `.editorconfig`, `Directory.Build.props`, `AGENTS.md`, documentation/report,
  `scripts/check-code-style.ps1`, existing verification runners and formatter/semantic-style changes
  to existing source are allowed. Exact user amendments below expand the initial formatter-only scope.
- Full report: `docs/superpowers/reports/2026-10-10-csharpier-luna.md`. Temp evidence only
  ignored `.artifacts/csharpier/`; remove unnecessary temps, retain final verification evidence.

## Verification and handoff

- [x] Install exact stable local tool and format repository with default syntax validation enabled.
- [x] Check whole repository formatting; record formatter version/files and command exits.
- [x] Review diff for formatting and the user-approved braces, field naming and qualification;
  other changes are confined to approved tooling/docs.
- [x] After last format/source edit, one `dotnet build server/BrewBotApp.slnx -c Release -m`.
  Run Application.Tests, Infrastructure.Tests, Postgres.IntegrationTests and RoundTrip.IntegrationTests
  concurrently Release/net10.0 `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
  Full tests justified by formatting throughout solution; no new tests needed. Use existing owned-database
  runner semantics: unique run ID, ownership directory, runner PID/start ticks, valid root `.env` path,
  independent finally cleanup. No credentials in output or reports; no global pool clearing.
- [x] Record actual CPUs/concurrency/elapsed, all exits/test counts, PostgreSQL cleanup and limitations.
- [x] Check root `.agent-exchange/STOP`; stop all writes/commands, report completion, no implementer commit.

Codex independently reviews stopped source and runs formatter check plus appropriate build/test gates;
commits reviewed files only, records commit hash before next handoff. No merge/push without authorization.
Root AGENTS has unrelated user deletions: do not touch them from worktree. Codex propagates only the
new formatter instructions to root working copy separately, without staging those user deletions.

## User amendments during execution — braces, field names and qualification

The user additionally requires braces around even single-statement control-flow bodies and private
class fields in lower camelCase without underscore prefix, with instance field references via `this`.
The initial CSharpier-only pass and full tests completed before this amendment: build/test exits 0,
34 Application +139 Infrastructure +85 PostgreSQL +10 RoundTrip, cleanup 0, elapsed373.787s, CPU16.
Executor confirmed all writes/commands stopped before Codex amended this plan. This is authorized
user steering of TOOL-FMT-01, not a request to change business behavior.

Context7 `/belav/csharpier` OptionalBraces lookup confirmed CSharpier preserves omitted braces.
Context7 `/dotnet/docs` and official Microsoft documentation establish these EditorConfig settings:

```ini
root = true

[*.cs]
csharp_prefer_braces = true
dotnet_diagnostic.IDE0011.severity = error
dotnet_style_qualification_for_field = true
dotnet_diagnostic.IDE0009.severity = error
dotnet_naming_symbols.private_fields.applicable_kinds = field
dotnet_naming_symbols.private_fields.applicable_accessibilities = private
dotnet_naming_style.private_fields_camel_case.capitalization = camel_case
dotnet_naming_style.private_fields_camel_case.required_prefix =
dotnet_naming_rule.private_fields_camel_case.symbols = private_fields
dotnet_naming_rule.private_fields_camel_case.style = private_fields_camel_case
dotnet_naming_rule.private_fields_camel_case.severity = error
dotnet_diagnostic.IDE1006.severity = error
```

- Set `EnforceCodeStyleInBuild` true in Directory.Build.props. Correct qualification key starts
  `dotnet_style_`, not `csharp_style_`. Do not enable unrelated diagnostics or change CSharpier defaults.
- Naming applies to explicit private fields including private static/const fields. Public properties,
  methods, parameters, local variables, primary-constructor parameters and serialized schemas retain
  their contracts. Static fields cannot use `this`; use their correct type qualification when needed.
- Apply `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`,
  then `dotnet csharpier format .`. Add braces, rename symbols and qualify fields without changing logic.
  Do not use global text/regex replacement for renaming symbols. Use Roslyn semantic rename if
  dotnet format cannot bulk-fix IDE1006; a temporary helper under `.artifacts/csharpier` may use
  Roslyn assemblies bundled with the pinned SDK, without new production NuGet packages. Record
  the actual method/results, handle name collisions with semantic symbols, and remove temporary helper.
- New `scripts/check-code-style.ps1` restores local tools and checks IDE0011/IDE0009/IDE1006 using
  `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore`,
  then `dotnet csharpier check .`, propagating failures. Invoke it before the build inside existing
  `scripts/verify-persistence.ps1` and `artifacts/reusable/verify-inventory-queries.ps1` so future gates
  check these rules. Do not implement unrelated runner refactors. Document explicit restore prerequisite
  for a fresh clone (`dotnet restore server/BrewBotApp.slnx`) before --no-restore style analysis.
- IDE0009 is explicitly IDE-only in Microsoft documentation, even with build style enforcement.
  Never claim ordinary build proves `this.` compliance; required command-based style check proves it.
  Establish actual IDE1006 behavior on SDK10 with a smoke probe rather than assuming enforcement.
- Create disposable probes outside the solution under `.artifacts/csharpier`, inheriting root settings:
  missing single-statement braces must produce IDE0011; bare instance field access IDE0009;
  underscore-prefixed private field IDE1006. Demonstrate a failing real check per rule (not restore errors),
  then corrected code passes. Verify configured checks actually reject violations; if format cannot
  validate a rule, report the limitation and obtain a Codex ruling before claiming completion.
  Remove probes before final source gates; no maintained formatter-mirroring test project needed.
- Update AGENTS.md and docs/development/csharpier.md with all three requirements and command order.
  Replace any conflicting underscore convention in current project instructions/configuration only.
- After all changes: both non-mutating style checks pass, one final solution build bare -m, all four
  test projects concurrently with required flags and owned cleanup. Prior passing suites don't prove
  amended source. Report exact new results, temporary cleanup and semantic changes limited to style.

Sources: [braces](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/ide0011),
[qualification](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/ide0003-ide0009),
[naming](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/style-rules/naming-rules),
[dotnet format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format).
