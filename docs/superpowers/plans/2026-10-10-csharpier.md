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
  Do not add overrides or disable validation. Respect default generated-file and gitignore exclusions.
- Run `dotnet tool restore`, `dotnet csharpier --version`, `dotnet csharpier format .`,
  then `dotnet csharpier check .` from worktree root. Apply only formatter-produced C#/XML
  changes, including project/props files it supports. Do not format old project/other worktrees.
- Amend worktree `AGENTS.md` Dependencies and style: CSharpier manifest is formatting authority;
  author compatible code, run restore+format+check after editing/before final build/commit.
  File-scoped namespaces and single responsibilities remain architectural rules.
- Add short `docs/development/csharpier.md` with pinned version, defaults, restore/format/check
  commands, generated-file behavior and editor integration link. No editor settings/global tool install,
  extra packages, MSBuild mutation, hooks or new CI workflow.
- No hand-written production edits, business changes, schema changes, dependency upgrades or tests
  mirroring formatter behavior. `.config/dotnet-tools.json`, `AGENTS.md`, documentation/report
  and existing formatter-supported files are the only allowed tracked changes.
- Full report: `docs/superpowers/reports/2026-10-10-csharpier-luna.md`. Temp evidence only
  ignored `.artifacts/csharpier/`; remove unnecessary temps, retain final verification evidence.

## Verification and handoff

- [ ] Install exact stable local tool and format repository with default syntax validation enabled.
- [ ] Check whole repository formatting; record formatter version/files and command exits.
- [ ] Review diff for mechanical formatting only; all non-format changes confined to approved tooling/docs.
- [ ] After last format/source edit, one `dotnet build server/BrewBotApp.slnx -c Release -m`.
  Run Application.Tests, Infrastructure.Tests, Postgres.IntegrationTests and RoundTrip.IntegrationTests
  concurrently Release/net10.0 `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
  Full tests justified by formatting throughout solution; no new tests needed. Use existing owned-database
  runner semantics: unique run ID, ownership directory, runner PID/start ticks, valid root `.env` path,
  independent finally cleanup. No credentials in output or reports; no global pool clearing.
- [ ] Record actual CPUs/concurrency/elapsed, all exits/test counts, PostgreSQL cleanup and limitations.
- [ ] Check root `.agent-exchange/STOP`; stop all writes/commands, report completion, no commit.

Codex independently reviews stopped source and runs formatter check plus appropriate build/test gates;
commits reviewed files only, records commit hash before next handoff. No merge/push without authorization.
Root AGENTS has unrelated user deletions: do not touch them from worktree. Codex propagates only the
new formatter instructions to root working copy separately, without staging those user deletions.
