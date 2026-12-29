# P3-TEXT-AUDIT: Review of Phase 3 Text Pilot & Inventory Contracts

- **Branch / Commit:** `feat/telegram-ai` @ `3ef2cb8`
- **Scope:** Docs-only audit of `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md` against `docs/planning/2026-10-07-roadmap.md` (section 3), linked inventory cards (`stock-summaries.md`, `package-history.md`, `receipt.md`), and `server/src/BrewBotApp.Application/Inventory` interfaces/DTOs.
- **Limits:** Review only; no code/draft edits, no DB, builds, external calls, or commits. `tests_final=false`.

## Verification Commands & Results

1. `git rev-parse --abbrev-ref HEAD; git rev-parse --short HEAD` -> `feat/telegram-ai`, `3ef2cb8` (exit 0).
2. JSON parse & call-ID pairing script on `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md` -> **PASS**: valid JSON array, `5` cases (`magnum`, `package`, `receipt`, `missing`, `thanks`), 1:1 `tool_calls[].id` <-> `tool_call_id` pairing (`m1`, `b1`, `p1`, `q1`), expected counts (`1, 1, 1, 0, 0`).
3. Card-to-Application contract check -> **PASS**:
   - `inventory_get_detailed` -> `IInventoryQueries.GetDetailedAsync(InventoryDetailedQuery)` (`Ingredients`, `IncludeArchived`, `IncludeEmpty`, `Offset`, `Limit`).
   - `inventory_list_package_history` -> `IInventoryPackageQueries.ListPackageHistoryAsync(InventoryPackageHistoryQuery)` (`PackageId`, `IncludeArchived`, `Offset`, `Limit`).
   - `inventory_record_receipt` -> `IInventoryReceiptCommands.RecordReceiptAsync(RecordInventoryReceiptCommand)` (`IdempotencyKey`, `OriginalName`, `Amount`, `Unit`, `CanonicalIngredientId`, `IngredientKind`, `PurchasedOn`).

## Audit Findings & Discrepancies

1. **[P1] `receipt` case: `IdempotencyKey` boundary and `IngredientKind` matching**
   - **Paths:** `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md:74-79`, `docs/agent-tools/inventory/receipt.md:23-46`, `server/src/BrewBotApp.Application/Inventory/Models/Commands/RecordInventoryReceiptCommand.cs:3-11`.
   - **Issue:** `receipt` history returns `"Pilsner: P, Malt"`, but `expect.tool_calls` omits `ingredientKind` (which a model may legitimately pass as `"Malt"` or omit for DB fallback) and does not explicitly assert that `IdempotencyKey` is absent from model args and injected by the server adapter.
   - **Recommendation:** Allow `ingredientKind` to be omitted/`null` or `"Malt"` in the matcher, and explicitly assert server-side `IdempotencyKey` injection (and rejection if model-supplied).

2. **[P2] `package` case contradicts non-positional selection rule and omits reply/NotFound assertions**
   - **Paths:** `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md:49-51,64-72,101`, `docs/agent-tools/inventory/package-history.md:70-71`.
   - **Issue:** Line 51 states selection of `B` is not derived from list order, yet `history` uses `"Magnum: A, B"` + `"Выбираю вторую упаковку"`. Also, `package` lacks `expect.reply`, and the foreign-ID ownership test does not specify uniform `QueryFailureKind.NotFound`.
   - **Recommendation:** Bind `B` in `history` via a non-positional attribute (or add a reversed-order case), add `expect.reply`, and assert uniform `NotFound` for foreign/archived `packageId`.

3. **[P2] Roadmap unresolved-ingredient two-step scripted case deferred without tracking**
   - **Paths:** `docs/planning/2026-10-07-roadmap.md:225-228`, `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md:44-45,56-97`.
   - **Issue:** Roadmap section 3 requires the regular scripted suite to include full `canonical_search_ingredients` -> `inventory_get_detailed` for an unresolved ingredient, whereas the plan defers auto-search and only tests pre-resolved `magnum`.
   - **Recommendation:** Keep the 5 seed cases for the initial slice, but explicitly list the unresolved-ingredient two-step scripted case in the post-pilot checklist so it is not dropped.

4. **[P3] Minor alignment items (header commit & `CommitOutcomeUnknownException`)**
   - **Paths:** `docs/superpowers/plans/2026-12-30-phase3-text-pilot.md:3,16-18`, `docs/agent-tools/inventory/receipt.md:79`.
   - **Recommendation:** Clarify `345d91e` as the v0.2.0 baseline vs current `3ef2cb8`, and explicitly reference `CommitOutcomeUnknownException` + `WasReplayed = true` in the post-commit retry test.

## Boundaries Verified (OK)

- **Ownership & access:** Actor/allowlist checked before LLM; `UserId` and `IdempotencyKey` excluded from model args; write permission checked separately.
- **Retries & delivery:** Duplicate Telegram update vs repeated text separated; delivery failure resends saved reply; concurrency/durability deferred to PostgreSQL integration tests.
- **Context & quotas:** Owner/channel-scoped context, no full catalog load, per-turn iteration/budget cap, stage-level token accounting, no raw dialogue/secrets in technical logs.

## Non-Blocking Product Decisions (Deferred to Owner)

- LLM provider/model selection and per-user daily token/turn budgets (`plan:105-106,121-123`).
- STT provider, audio size/duration caps, and unrecognized-audio handling (`plan:121-122`).
- Conversation history retention/deletion policy and summary triggers (`plan:122`).
- Expired `domain_operation` confirmation UX (`plan:122-123`).

## Completion Confirmation

All review commands and file writes have stopped. Only this report was created.
