# Diff review and cleanup

## Diff review

- Reviews: start with `git status --short` and `git diff --stat`; scope patches to named files;
  omit `artifacts/`, `.artifacts/`, `bin/`, `obj/` from routine patches; review intentional tooling
  changes separately; cover every changed hunk in slices.

## Artifacts and cleanup

- Artifacts & cleanup: keep temp evidence in ignored `.artifacts/` or `.superpowers/` (never root
  `worker/`). Implementer cleans temp files before handoff; Codex cleans remaining temp evidence
  before next handoff. Honor retention requests. Preserve deliverables, durable reports, and
  unresolved-failure evidence; delete only verified step-owned resources; record cleanup/retained
  items/failures in reports. Keep new reusable tools and usage docs in Git under
  `artifacts/reusable/` (generated logs stay temporary).
