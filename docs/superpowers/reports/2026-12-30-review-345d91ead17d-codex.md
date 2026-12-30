# External review 345d91ead17d — additional dispositions

Both files remain PARTIAL. Earlier dispositions are in the [register](../../development/external-reviews.csv).
Rows below concern only the specified finding and corresponding proposed change, if present.

| ID | Finding | Diff disposition | Verification |
| --- | --- | --- | --- |
| S2-018.01 | Fixed in 7e1d79c | Inspection catch independently implemented; expanded cleanup tests | Two failures before fix. Immediate rollback/disposal, invalidated handle, original exception and secondary failures preserved. [60 focused, 1877 Application, 3824 Infrastructure](2026-12-30-phase3-rollback-inspection-antigravity.md); reviewed temporary erinspect outputs removed. |
| S2-008.01 | Fixed in aec9ca6 | No diff supplied; guarded clean rollback only on effective interval refusal | Same-unit repair, dirty, faulted and rollback failure: [79 focused, 1961 Application, 4374 Infrastructure](2026-12-30-phase3-account-interval-antigravity.md); reviewed erinterval outputs removed. |
| S2-042.01 | Fixed in e8e7efc | Adapted both comparison sites using the shared hop parser; retained original strings and distinct forms | 7 RED, [45 focused, 1890 Application, 3824 Infrastructure](2026-12-30-phase3-hop-aliases-c1-antigravity.md); inventory.matching GET 4/4. Removed reviewed eralias, eraliasc1 and GET 826f0f89 outputs. |
| S2-079.02 | Fixed in 04d8949 | Both enabled schedules enforce account bounds; no data edits | [Plan/session boundaries, disabled precedence](2026-12-30-phase3-reminder-edges-antigravity.md) |
| S2-080.01 | Fixed in 04d8949 | Guarded the estimate fallback only | Before, equal, after and microsecond tests, independent candidates and duration control |
| S2-107.02 | Fixed in 04d8949 | Updated private action label at boil start | Exact Russian labels; combined three findings: 5 RED, 20 focused, 1945 Application, 3892 Infrastructure passed. Reviewed erremedges outputs removed. |
| S2-104.02 | Fixed in 0c8ed2d | Adopted conditional DetectChanges; adapted populated scalar-edit test and confirmed zero snapshot begins, no saves, caller configuration unchanged | [Behavioral RED then 9 focused, 1945 Application, 3952 Infrastructure passed](2026-12-30-phase3-reminder-tracker-antigravity.md). Pre-I/O guard only, no affected SQL scenario. Removed reviewed ertracker outputs. |
| S2-034.01 | Fixed in f29a436 | Strict registry option adopted, contradictory earlier stage tested independently. Ordinary loading unchanged; maintenance refuses before provisioning and preserves files. | [1 RED then 26 focused, 1945 Application, 4011 Infrastructure passed](2026-12-30-phase3-get-files-antigravity.md). Temporary files only; reviewed ergetfiles outputs removed. |
| S2-033.03 | Covered in f29a436 | Appended a single ASCII space to valid marker bytes in the interrupted rollback test; unchanged logic rejects drift and retains exact bytes | Passed before and after the registry fix in the same run. |
| S2-032.02 | Fixed in 703a11d | Adapted narrow pre-Ready catch; typed aggregate retains both causes in order without echoing inner messages. No Failed rewrite. | [Sync and async failures RED, then 13 focused, 1961 Application, 4034 Infrastructure passed](2026-12-30-phase3-get-cleanup-antigravity.md). Temporary fixtures only; removed reviewed ergetcleanup outputs. |
| S2-076.03 | Fixed in 6cacf57 | Set document inconsistent on unknown row outcome, retaining sibling names on coherent failed runs | [Synthetic TRX 31/32 RED then 32/32 passed](2026-12-30-phase3-trx-unknown-antigravity.md); reviewed ertrx outputs removed. |
| S2-040.03 | Covered in 122a0b7 | Pin FG at 2.561 Brix alongside OG and ABV | [39 focused passed across these five test classes](2026-12-30-phase3-app-assert-antigravity.md); reviewed erappassert outputs removed. |
| S2-042.03 | Covered in 122a0b7 | Check actual usage-specific warning on both hop form paths | Same focused run. |
| S2-050.02 | Covered in 122a0b7 | Require success and one fresh completion call before comparing hashes | Same focused run. |
| S2-080.03 | Covered in 122a0b7 | Different sessions under same user and plan, assert notification and plan | Same focused run. |
| S2-082.05 | Covered in 122a0b7 | Pass real candidate identities and verify distinct simultaneous plan groups | Same focused run. |
| S2-035.01 | Covered in 1cb2ac7 | Pin canonical extreme exponents including negative normalization | [126 focused passed across session fixtures](2026-12-30-phase3-infra-assert-antigravity.md); reviewed erinfraassert outputs removed. |
| S2-039.04 | Fixed in 1cb2ac7 | Void revision fixture uses zero amount | Same focused run. |
| S2-137.01 | Fixed in 1cb2ac7 | Clone all three session role pointers and verify after step-only edit | Same focused run. |
| S2-137.05 | Covered in 1cb2ac7 | Isolate stale step from stale session and verify unchanged backing values | Same focused run. |
| S2-140.02 | Fixed in 1cb2ac7 | Exact D-format lineage assertions and after-only N/B negative controls | Same focused run. |
| S2-140.04 | Covered in 1cb2ac7 | Verify all baseline revision records before rollback | Same focused run. |
| S2-104.01 | Covered in a61b888 | Canonical pending WaterSalts fixture isolates max vs max-1 arithmetic | [30 focused passed](2026-12-30-phase3-reminder-boundaries-antigravity.md); reviewed errembounds outputs removed. |
| S2-106.02 | Covered in a61b888 | Competing worker denied one microsecond before persisted expiry, succeeds at expiry | Same focused run. |
| S2-005.01 | Covered in 33cc33b | Assert both 20s timer registrations and bound fallback completion | [27 focused passed](2026-12-30-phase3-deadline-audit-antigravity.md); reviewed erdeadaudit outputs removed. |
| S2-008.03 | Covered in 33cc33b | Both replay fixtures preserve emitted audit owner, operation and creation timestamp | Same focused run. |
| S2-003.02 | Fixed in bd2aab8 | Adapted small diff: platform/input determine expected entries, include hidden files and directories recursively | [97 focused passed on Windows](2026-12-30-phase3-drift-entries-antigravity.md); non-Windows success not executed. Reviewed erdrift outputs removed. |
| S2-070.01 | Fixed in 682ce4b | Tightened suggested assertion to exact method-specific diagnostic | Rager RED, [192 calculations, 40 forecast, 1961 Application, 4384 Infrastructure](2026-12-30-phase3-ibu-review-luna.md). Interrupted Antigravity build excluded; reviewed eribu and eribunative outputs removed. |
| S2-071.03 | Fixed in 682ce4b | Cited noTargetSource was already null/null; adapted diff for remaining lone invalidWp case | Both missing-target and summary diagnostics retained; same verified forecast suite. |
| S2-118.01 | Fixed in 701b18d | Added both counts to live zero-target result | [sessions.forecast.analysis 2/2, profile B read only](2026-12-30-phase3-forecast-get-luna.md). Reviewed erforecast and e4bd9bd7 outputs removed. |
| S2-118.03 | Fixed in 701b18d | Exact ordinal trimmed field in both assumption notes, null fails assertion | Same GET run, no fixture changes. |
| S2-044.03 | Fixed in 4774b5a | Narrow warning text change, kept code, predicate and replay logic | Fresh completion, replay and legacy audit wording: [54 focused, 1961 Application, 4384 Infrastructure](2026-12-30-phase3-packaged-warning-luna.md). Removed reviewed erpackwarn and prior Telegram p3corr outputs. |
| S2-138.03 | Fixed in 21fa35c | Linked both tracked registers with missing/hash mismatch disposition | Verified filename and SHA-256 of both local originals; recovered 83.1–3 and 103.1–2 from Git objects alone. No inbox files tracked. |
| S2-139.01 | Fixed in 21fa35c | Limited claim to actual EventSnap fields rather than expanding test infrastructure | Compared against the seven scalar fields in BrewSessionUsageAutoRecalculationTests; diff check clean. |
| S2-138.01 | Fixed in 71809ee | Implemented the plan-only proposal in the shared PackageSwap test assertion, not by retroactively changing the plan | Independent after.inventoryItemId and after.planIngredientId substitutions both escaped before fix. [91 focused passed](2026-12-30-phase3-swap-links-sol.md), including detached links. Reviewed erswap outputs removed. |
