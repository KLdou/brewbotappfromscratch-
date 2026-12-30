# P3-ATTRIBUTION-C1 — Correction 1 Report (Antigravity)

- **Task:** `P3-ATTRIBUTION-C1` (correction round 1 on `feat/telegram-ai`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-attribution.md` (Correction 1)
- **Outcome:** `completed`
- **tests_final:** `true`
- **Commands/writes stopped:** `true` (no background processes or subsequent code/test edits after final gate)

## Scope & Changes

Edited only allowed files under `Communication/Knowledge`:
- `server/src/BrewBotApp.Application/Communication/Knowledge/PilsGuideAttributionService.cs`
  - **Exact decimal formatting:** updated `FormatNumber` from `"0.######"` to `"0.#############################"` (`CultureInfo.InvariantCulture`) so high-precision decimals such as `40.0000001` and `29.9999999` format without spurious rounding in single and comparison prose.
  - **Trusted saved-source rendering:** `RenderSavedSources` emits only display index, trusted `DisplayLabel`, and verified `OfficialUrl` (when non-null) into `Text`, keeping `ClaimLabel` separately on `RenderedAnswerSourceItem` as data rather than executable/forged markup.
  - **Exact section locator matching:** `ResolveSavedSourceItem` looks up `item.Locator!` without trimming so padded known locators (e.g. `" pils-3b "`, `"pils-5d\t"`) resolve as `UnknownSectionLocator` with `OfficialUrl = null`.
  - **Display index overflow fix:** computed `(long)rendered.Position + 1L` formatted with `CultureInfo.InvariantCulture` so `Position = int.MaxValue` renders `2147483648.` instead of overflowing.
  - **Single private byte snapshot:** `Create` copies `markdownBytes` once via `markdownBytes.ToArray()` and uses that single private snapshot for both SHA-256 verification and UTF-8 decoding while preserving all existing validations.
- `server/tests/BrewBotApp.Application.Tests/Communication/Knowledge/PilsGuideAttributionTests.cs`
  - Added 5 behavioral tests covering exact high-precision decimal formatting/verdicts, injected URL/newline claim labels for Markdown and ModelGeneral, ModelGeneral-only reply with no URLs, padded known section locators, and `Position = int.MaxValue`.

## Behavioral RED Evidence

Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3attrc1/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication.Knowledge' -SkipFull`
- `build`: passed, 0 warnings, 0 errors, elapsed `12.33s`, exit `0`
- `focused` (`Communication.Knowledge`): failed, `33` passed / `5` failed / `0` skipped (`38` executed), elapsed `3.07s`, exit `1`
  - Failed assertions (all 5 new tests on unchanged baseline):
    1. `AnswerStyleIbuQuery_HighPrecisionDecimalBoundaries_FormatsExactlyWithoutSpuriousRoundingAndKeepsExactVerdicts`: `Assert.Contains` failed (`"40.0000001 IBU"` not found; baseline rendered `"40 IBU не попадает..."`).
    2. `RenderSavedSources_InjectedUrlAndNewlineInClaimLabels_NeverEmitsUntrustedTextAndRetainsMetadata`: `Assert.DoesNotContain` failed (`"evil.example"` found in `Text`).
    3. `RenderSavedSources_ModelGeneralOnlyWithInjectedUrlInClaimLabel_EmitsNoUrls`: `Assert.DoesNotContain` failed (`"http"` found in `Text`).
    4. `RenderSavedSources_PaddedKnownSectionLocator_DoesNotSilentlyTrimToVerified`: `Assert.Equal` failed (`Expected: UnknownSectionLocator`, `Actual: VerifiedGuideSection`).
    5. `RenderSavedSources_MaxIntPosition_DoesNotOverflowDisplayIndex`: `Assert.DoesNotContain` failed (`"-2147483648"` found in `Text`).
- Retained evidence: `.artifacts/p3attrc1/red/summary.json`, `.artifacts/p3attrc1/red/focused.log`, `.artifacts/p3attrc1/red/trx-focused/focused.trx`.

## Final Verification Evidence (`tests_final=true`)

Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3attrc1/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication.Knowledge'`
- Environment: `16` logical CPUs, `Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, concurrent wall `60.81s`.
- `diff-check` / `diff-check-staged` / `git-status`: passed, `0.25s` / `0.21s` / `0.22s`, exit `0`.
- `build`: passed, 0 warnings, 0 errors, elapsed `10.51s`, exit `0`.
- `focused` (`Communication.Knowledge`): passed, `38` passed / `0` failed / `0` skipped (`38` executed), elapsed `3.29s`, exit `0`.
- `app` (`BrewBotApp.Application.Tests`): passed, `1801` passed / `0` failed / `0` skipped (`1801` executed), elapsed `4.71s`, exit `0`.
- `infra` (`BrewBotApp.Infrastructure.Tests`): passed, `3784` passed / `0` failed / `0` skipped (`3784` executed), elapsed `60.82s`, exit `0`.
- Retained evidence: `.artifacts/p3attrc1/final/summary.json`, `build.log`, `focused.log`, `app.log`, `infra.log`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`.

## Cleanup, Limitations & Unselected Checks

- Cleanup: no temporary files outside `.artifacts/p3attrc1/`, no DB/external resources created, no commits made.
- Unselected checks: no integration/DB tests or external network/LLM calls (offline Application slice; no DB read/write paths changed). Pre-commit CSharpier/style formatting is deferred to Codex commit per `verification.md`.
- Confirmation: all task writes and commands have stopped prior to publishing `RESULT`.
