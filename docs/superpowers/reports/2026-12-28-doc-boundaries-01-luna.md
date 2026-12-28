# Luna audit: documentation boundaries 01

Date: 2026-12-28
Base: `b976ad19cafe050f46d790c4acf3f0d61677e450`
Scope: ExternalReview `brewbot-review-5e6cd7eac907.md` P2 items 0.1 and 0.2.

## Findings

| Item | Verdict | Evidence and action |
|---|---|---|
| P2 0.1 — recipe proposal vs consent | **Valid; clarified the existing future roadmap step.** | The cited historical review describes two distinct current constraints: `AwaitingConfirmation` requires expiry; the separate consent check requires all consent columns null when confirmed_at is null (`DomainOperationConfiguration.cs:53-64`); `CreateRecipeAsync` is the only recipe create command surface (`RecipeCommands.cs`, `IRecipeCommands.cs`), and repository replay checks are for the existing committed operation (`RecipeWriteRepository.cs`, replay-header handling). The roadmap previously grouped recipe saves with inline confirmations but did not require a separate Application prepare/confirm lifecycle. The new lines in `docs/planning/2026-10-07-roadmap.md:138-148` require a read-only preview, pending owner-bound/expiring proposal, replacement invalidation, state/version and consequence revalidation, stale/expired/cancel behavior, and exact repeated-submit replay. Wording is behavioral/design-level and makes no schema or implementation promise. |
| P2 0.2 — correction boundary | **Valid; clarified the existing correction paragraph.** | Prior text allowed diagnosis/fixes without a prewritten correction plan (`docs/agent-collaboration.md:105-109`) and separately gave substantial post-review gaps a bounded correction, but did not explicitly distinguish those phases. The new `docs/agent-collaboration.md:253-265` distinguishes an executor's in-scope self-fix before each handoff from a material acceptance mismatch after handoff; the latter receives a new correction ID and is assigned to the same executor/transport, preserving evidence, file boundary, frozen core RED tests and handoff rules. It retains the existing round 0 / maximum 3 policy. This aligns with `docs/agent-file-protocol.md:49-60,96-104` (transport/result and correction-round state) and `docs/agent-rules/test-first.md:7-14` (frozen critical tests and no weakening). |

## Verification

- `git diff --check` — passed.
- Focused text/contract checks (`rg` over changed roadmap/collaboration text, file protocol, test-first rules, Application recipe API and repository replay/confirmation constraint anchors) — passed; no conflicting contract found.
- No build or tests run: documentation-only change, not requested or needed.
- Changed docs: `docs/planning/2026-10-07-roadmap.md`, `docs/agent-collaboration.md`, and this report only. No source, settings, review register, phase 3 draft, or protocol files changed. No staging or commit. Commands and writes stopped; STOP absent. Pre-existing unrelated untracked files were left untouched.
