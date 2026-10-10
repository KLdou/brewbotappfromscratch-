# Unit of Work local integration

Date: 2026-10-10. Owner: Codex. Executor: Antigravity/Gemini in the explicitly
selected file-mode session `e3d4d621-e754-4edb-8b48-ec5c603c0144`.

## Result and scope

The user accepted closing the existing Unit of Work and integrating its reviewed
changes locally into `main`. Current committed `main` documentation was first
merged into `feat/full-persistence` at `6e4951f1214b7eef38718ce529140073aae40dc9`.
Final verification was performed at `f0eef180ec85e3c89620def542ab2fbdaf84a0f3`.
Its reviewed report was committed at
`bee4564308e434f9a4562a4886cce9c327731a09`; `main` then fast-forwarded from
`f9f0cf2ea419d13942547db3b84f4bc9961a89ad` to that commit.
This closure document is the only subsequent change before the final
documentation-only fast-forward. The final commit identity is recorded in the
file-mode mailbox/history and Git history.

No production code, schema, dependency, test or maintained script changed during
this finalization. No remote operation was performed. The next development topic
is the repository layer; no repository implementation was assigned here.

## Verified behavior and evidence

- One scoped UoW shares an EF context within the scope. `GetTable<T>()` exposes a
  deferred query; separate collaborating methods can accumulate tracked changes
  and finish with `SaveChangesAsync()`. An explicit transaction obtained through
  `BeginTransactionAsync()` finishes with its `CommitAsync()`; the existing
  callback adapter remains available.
- Antigravity's final Release solution build used bare `-m`, exited zero, and
  reported zero warnings/errors. All three test projects ran concurrently with
  `--no-build --no-restore --framework net10.0` and
  `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, preserving collection
  locks on 16 available logical processors. Final gate elapsed time: 349.78 s.
- Codex independently verified namespace-aware TRX results and exact discovery
  name multisets, including theory multiplicity: Infrastructure **66**, PostgreSQL
  **74**, RoundTrip **10**, total **150 passed**, with no failed/aborted/skipped
  results. Actual child exits were known zero and joined before cleanup.
- The final run used real Npgsql/PostgreSQL, not an in-memory fallback. Codex
  additionally ran read-only catalog checks for both final and preliminary runs:
  all **46 captured database/role pairs** were absent on the expected server
  `7679853752789913772`. Exact run IDs, names, PID/start-tick identity chains and
  the delegated killed-worker test were checked. No foreign resources or global
  pools were touched.
- The preliminary runner failed an ownership-check assumption and was rerun.
  The worker's extra ignored-runner edit and repeated build are documented as a
  scope deviation; they do not authorize or introduce a maintained code change.
- After integration, `git diff f0eef18 HEAD -- server scripts global.json
  Directory.Build.props Directory.Packages.props NuGet.Config` was empty. No
  repeated solution build or integration test run was needed for the two report
  commits. The initial migration's SHA-256 remained unchanged.

Full commands, counts, resource identities, fingerprints, scope deviation and
independent acceptance are in
[the reviewed executor report](2026-10-10-unit-of-work-final-verification-antigravity.md).

## Preservation and cleanup

Before touching `main`, all seven user-modified/untracked files were copied to
an ignored, step-owned backup with SHA-256 hashes. The original index was empty.
Only those seven paths were temporarily stashed. After the fast-forward, exact
original bytes were restored from the verified backup. Every hash matched; the
index was empty and no unmerged entries existed. Several paths now match tracked
files introduced by the accepted branch; the remaining user changes are
`AGENTS.md` and the untracked infrastructure review document. Neither was staged
or committed by Codex.

The task-created stash `6b98eb355e3e614018242a2b2772833109e02201` was dropped only
after verifying its exact identity and successful restoration. The ignored byte
backup and manifest remain at
`D:/Projects/brewbotappfromscratch/.artifacts/uow-finalization/20261010-user-backup/`.

Database/role cleanup succeeded, including an independent fresh absence check.
Automatic approval review rejected the bounded removal of this step's two raw
run directories and ignored runner with `blocked by policy` before execution.
The raw artifacts and Codex control/review evidence therefore remain ignored
under `.artifacts/uow-finalization/`; no alternate deletion mechanism was used.
No file cleanup success is claimed. There were no database cleanup failures.

The feature worktree/branch and older INF-06 prototype/evidence are retained:
the worktree holds the file-mode transport and evidence for the unresolved
exceptional cleanup path. No running implementation commands remain; the final
mailbox closes the task with `DONE`, without selecting a new implementation task.

## Remaining limitation

A five-second caller timeout does not prove that a cleanup operation ignoring
cancellation has stopped. Possible overlap with later context disposal remains
unresolved and is not fixed/proven by the ordinary passing tests. INF-06 is
incomplete; no ownership redesign was accepted. Existing working safeguards were
preserved, and no additional UoW complexity was introduced.
