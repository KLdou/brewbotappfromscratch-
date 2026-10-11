# Work in ordinary branches in the primary checkout

Date: 2026-10-11. Status: user-approved development workflow.

The user wants the current code visible in the primary project opened by Visual Studio,
without separate linked Git worktrees. New work uses ordinary feature branches in
`D:/Projects/brewbotappfromscratch`. Do not create linked worktrees unless the user explicitly
requests them again; skill defaults about isolation do not override this choice.

## Transition

Create the ordinary `feat/application` branch in the primary checkout and bring in the existing
Application feature history. This does not merge unaccepted features into main or authorize a push.
Preserve existing primary-checkout changes and the pending canonical search design/plan.
Before removing registered secondary worktrees, verify their commits remain reachable and
preserve uncommitted/local files and coordination state. Keep their branches as recovery references.

The existing packages/reservations class split remains: the user withdrew the proposed
consolidation after learning the code was in another checkout. No class consolidation is part of
this transition. Canonical lookup remains the next Application scenario; Cloud work is deferred.

## Collaboration

Codex continues to own design, assignment, independent acceptance and commits. The continuous
session's Gemini/file selection is preserved, without silently starting or switching executors.
Use `.agent-exchange` in the primary checkout. Move only stopped coordination state; future
assignments and waits name the exact primary root. Historical completed reports/assignments
retain their original paths as provenance; those paths are not current startup instructions.

The file protocol's `worktree` field and monitor's `-Worktree` argument mean the agreed checkout
root and can point to the primary checkout. No separate linked worktree is required by these names.
An IDE session previously opened on a removed path must be reopened at the primary project;
copying its mailbox does not wake the model or prove that it is ready to implement.

Keep the existing acceptance, immutable trusted actor, tool synchronization and verification rules.
Final feature acceptance is still required before main integration; remote changes remain separate.
