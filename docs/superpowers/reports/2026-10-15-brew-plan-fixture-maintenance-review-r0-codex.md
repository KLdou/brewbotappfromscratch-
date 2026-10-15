# PREP-PLAN-GET-01E — acceptance blocked, round0

Stopped Luna result and actual source were reviewed against the original task. Reported537
green pure tests do not establish correct executable maintenance. No SQL, role or DB operation
was executed during review. Two isolated `gpt-6.1-sol` High reviewers independently inspected
DB lifecycle and file recovery; both stopped with no writes/builds/DB access.

Required correction:

1. Recovery refuses an existing NOLOGIN reader, preventing recovery after a killed process.
2. Normal mode marks disable completed only after ALTER await; ambiguous network/cancel failure
   may apply NOLOGIN without entering cleanup. Cleanup has no fresh nonpooled fallback.
3. Custom reader checks bypass existing full ReadTestDatabase.ValidateAsync, omitting independent
   reader-side server/OIDs/markers/schema/migrations and several permission/ownership checks.
4. Recovery performs its multiquery classification without NOLOGIN, competing-session exclusion,
   transaction or table locks. Use stable locked full18 proof for both modes.
5. Other equipment recovery markers are ignored. Reject other unfinished maintenance first.
6. Accepted batch is unpacked into48 sequential roundtrips. Bind and execute the batch once,
   validate individual RecordsAffected. This is a contract/performance correction, not a SELECT
   budget assertion.
7. Recovery overwrites/deletes fixed `settings.before.json.tmp`. Read validated preimage directly.
8. Settings validation incorrectly requires `.artifacts/`, rejecting the actual dedicated
   root `.env.get-tests.local`; runbook consequently uses the wrong settings location and Debug
   dotnet run default. Use existing publisher path contract and explicit Release DLL.
9. Ownership SQL has `pg_control_system().system_identifier`, invalid composite-field syntax.
   Context7 resolved PostgreSQL then queried `/websites/postgresql_17`: use a subquery selecting
   system_identifier FROM pg_control_system(), or a parenthesized function result. This is
   primary documentation/source evidence; not an executed PostgreSQL reproduction.
10. Store validates settings before/after against each other but not the baseline identity.
    Correct both preparation and validated recovery, including consistently rehashed images.
11. File.Replace uses null backup despite required unique same-directory backup. Saved images
    mitigate ordinary interrupted publication; no separate data-loss failure was established.

Original guard full-state/identity/48-row checks, normal transaction locks/two grants/constraints,
and most mixed-file recovery protections were present. Their existence does not waive the gaps.

Codex adds behavioral login-gate tests with an owned I/O seam, settings/marker guard tests,
store baseline-identity regressions and real Windows junction coverage before correction.
The helper must be integrated in BOTH real modes; isolated green helper tests alone do not pass.
Old test expectations remain. No mutating or GET integration selected under targeted policy.

The two Luna TRX removals were rejected by automatic command approval; those files remain ignored
and must not be deleted through an alternative mechanism. Earlier rejected cleanup is untouched.
Luna's symlink test returned when setup was denied; it is not counted as actual link verification.
User's AGENTS edit, architecture review, external material and GET settings are preserved.
