# TEST-GET-01-C3 — remaining independently verified lifecycle defects

Correction3, final allowed round of this family. C2 stopped, root reviewed actual source and
logs. C2 build/pure37/GET8+18 are real passes, but the following concrete residual defects block
acceptance. No new features or fixture changes. Retain all four Ready stores and all prior
reports/evidence. No Unified, production schema/contracts, dependencies, commits or worktrees.

Allowed: Reads registry/provisioner/cleanup/settings/lock/reader files, focused existing/new
Read*/PersistentGet* pure tests under Infrastructure.Tests/Postgres, own C3 report only.

1. **Registry Ready downgrade and identity conflicts.** `SaveEntry` currently overwrites the
   stage journal before loading/validating previous state; it accepts Ready -> Failed or
   CleanedUp and a changed nonce/server/OID for the same generation. LoadEntries silently picks
   journal over central even if their ownership identities conflict. Read/validate/reconcile
   existing history before ANY write; reject Ready downgrade, conflicting immutable identity,
   invalid stage regressions and OID replacement (allow legitimate 0 -> observed OID). Ready in
   either history must protect the generation. Fail before modifying journal on corrupt central
   history. Add real pure regression tests for SaveEntry Ready->Failed/CleanedUp, changed
   identity, conflicting journal/central and corrupted central preserving original journal.
2. **Absent vs unmarked resource.** GetDatabaseCommentAsync/GetRoleCommentAsync currently
   return null for BOTH no row and an existing row with NULL comment. Cleanup then reports
   absent/Completed and can mark cleanup success while an ambiguous resource remains. Read
   existence + OID + nullable marker distinctly, retain existing unmarked/mismatched resources,
   continue independent resource cleanup. Test absent versus existing-unmarked decisions via a
   meaningful fake boundary/pure decision helper shared by real cleanup. Do not DROP live probes.
   Also `ValidateEntry` currently rejects CleanedUp with zero OIDs, blocking recovery after
   failures before DB/role creation even when absence is verified. Represent verified early
   absence consistently and test recovery/terminal record validity without guessing ownership.
3. **Final registry directory reparse point.** ValidateRegistryDirectory calls a helper that
   checks parents only; `.artifacts/persistent-get-databases` itself may be a junction/symlink
   outside checkout. Check the target directory itself before creating lock or registry files.
   Add a filesystem guard regression; disclose if OS lacks symlink privilege rather than skip
   all verification. Existing strict settings-target behavior is otherwise improved.
4. **Resource disposal.** PrepareAsync reuse constructs ReadTestDatabase without await using;
   dispose its data source. AcquireAsync leaks an opened FileStream when initial lock metadata
   write/flush/cancellation fails. Ensure owned handle disposal on EVERY failed initialization
   path, leaving a stable lock file. Add meaningful cancellation/failure regression if feasible.
5. **PostgreSQL18 MAINTAIN privilege.** Reader all-table guard checks DML/REFERENCES/TRIGGER but
   omits MAINTAIN (CLUSTER/REFRESH/REINDEX/LOCK). Include MAINTAIN in denied effective privileges.
   Context7 was actually resolved/query by root against `/websites/postgresql_18`; supporting
   primary pages: https://www.postgresql.org/docs/18/functions-info.html and
   https://www.postgresql.org/docs/18/predefined-roles.html . No schema or ACL grant changes are
   needed: current reader is SELECT-only. Verify updated SELECT SQL through one existing
   canonical GET scenario on current Ready store; NO Refresh and no inventory rerun needed.

Complete these edits together, then freeze source. Retain red/final evidence at UNIQUE paths;
do not overwrite failure logs. Run prescribed style chain and one final bare -m Release build;
run affected pure guards and canonical.search GET concurrently after build using --no-build
--no-restore/net10.0/pinned parallel flags. No repeat broad selection suite (unchanged), no
mutating integration tests, no provisioning. Verify actual TRX and resource retention.

Report `docs/superpowers/reports/2026-10-11-persistent-get-tests-c3-luna.md`: exact files,
commands/exit codes/logs/TRX/CPU/timings, each requirement and any remaining limitation. Preserve
historical missing-log disclosure; do not claim replaced missing evidence. Confirm all commands
and writes stopped. Root will independently review; a substantive failure after this round
requires the user's decision, so do not claim completion without source/test evidence.
