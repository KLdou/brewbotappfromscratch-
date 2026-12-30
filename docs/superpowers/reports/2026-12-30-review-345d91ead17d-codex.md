# External review 345d91ead17d — additional dispositions

Both files remain PARTIAL. Earlier dispositions are in the [register](../../development/external-reviews.csv).
Rows below concern only the specified finding and corresponding proposed change, if present.

| ID | Finding | Diff disposition | Verification |
| --- | --- | --- | --- |
| S2-018.01 | Fixed in 7e1d79c | Inspection catch independently implemented; expanded cleanup tests | Two failures before fix. Immediate rollback/disposal, invalidated handle, original exception and secondary failures preserved. [60 focused, 1877 Application, 3824 Infrastructure](2026-12-30-phase3-rollback-inspection-antigravity.md); reviewed temporary erinspect outputs removed. |
| S2-008.01 | Open: retained interval rejection exits inside the account transaction | No hunk supplied | Needs separate same-scope transaction tests including dirty state. The inspection fix does not change validation exits. |
| S2-042.01 | Fixed in e8e7efc | Adapted both comparison sites using the shared hop parser; retained original strings and distinct forms | 7 RED, [45 focused, 1890 Application, 3824 Infrastructure](2026-12-30-phase3-hop-aliases-c1-antigravity.md); inventory.matching GET 4/4. Removed reviewed eralias, eraliasc1 and GET 826f0f89 outputs. |
