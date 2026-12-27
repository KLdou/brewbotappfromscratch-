# Diff review and cleanup

## Diff review

- Reviews: start with `git status --short` and `git diff --stat`; scope patches to named files;
  omit `artifacts/`, `.artifacts/`, `bin/`, `obj/` from routine patches; review intentional tooling
  changes separately; cover every changed hunk in slices.
- Run code review **while tests execute**, not after waiting for them to finish. In pair mode,
  start only after the implementer confirms all commands and writes stopped and Codex takes
  review ownership (`REVIEWING` in file mode). Scope the change, run the required build, then
  launch independent test batches and use their runtime to review the diff, new files, tests
  and contracts. Keep the tested source unchanged; do not start a competing build.
- Finish both review and verification before acceptance. Check each runner's exit code and
  current evidence per [verification](verification.md). If a change is needed, wait for runners
  to stop before editing or handing back, then review and reverify the affected changes.

## Artifacts and cleanup

- Artifacts & cleanup: keep temp evidence in ignored `.artifacts/` or `.superpowers/` (never root
  `worker/`). Before handoff remove only unneeded files; keep logs, TRX and exit codes even for
  successful runs until Codex verifies them. Codex records results before cleaning temporary
  evidence ahead of the next handoff. Honor retention requests. Preserve deliverables, durable reports, and
  unresolved-failure evidence; delete only verified step-owned resources; record cleanup/retained
  items/failures in reports. Keep new reusable tools and usage docs in Git under
  `artifacts/reusable/` (generated logs stay temporary).
