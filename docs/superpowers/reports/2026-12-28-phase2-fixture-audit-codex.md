# Phase 2 — review queue V, existing fixes at d6cf779

- 1.3: 997868254e11 seeded 7C with FrozenRevisionId before inserting the revision,
  and PropertyBasis=Snapshot. Both were invalid. Current BrewSessionSlice7CDatabaseTests
  lines 339–382 persist null first, insert revision, freeze, then use Explicit.
- 3.16: ed4d309aa452 had the same two defects in 7B. Confirmed independently in
  BrewSessionSlice7BDatabaseTests lines 203–247: same corrected order and Explicit.
- 10.1: the 0257bd5181e3 plan correctly predicted both failures of the full suite.
  f9e07a4 corrected both seeds; the 2026-12-15-brew-actual-results-schema-acceptance-codex.md
  report lines 63–72 confirms both PostgreSQL scenarios in two successful runs.
  This is historical evidence for seeding, not a new run of later command changes.
- 15.1: 5f38bb559f7e lacked a matching encoding for the three owner tables.
  d245913 changed ActualResultFixtureProfileData: recipe and recipe_version now use
  ComputeOuterEncodedManifest. ActualResultReadFixtureProfile independently reads users
  and Compose replaces app_user rather than inheriting the predecessor fingerprint.
- 19.1: 6dc9e7b5c2e5 described the same mismatch before publication. The positive
  reader checks and reciprocal generation rejection are recorded in
  2026-12-18-brew-actual-results-get-provision-acceptance-codex.md lines 57–65.
  Current offline ActualResultFixtureProfileDataTests and ActualResultReadFixtureProfileTests
  passed in down12/final2. No new publication or persistent preflight. The source digest
  change at d6cf779 is separate; old live manifests may require authorized maintenance.
- 5.1: the absent explicit setting was corrected by 1b01f23. DependencyInjection.cs:172–174
  explicitly sets public.__EFMigrationsHistory. UnitOfWorkDependencyInjectionTests
  AddBrewBotPersistence_ConfiguresPublicMigrationsHistoryTable passed in down12/final2.
  No assumption about the provider's historical default is needed.
