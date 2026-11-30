# Brew session detail profile data acceptance

Codex accepted `PREP-BREW-DETAIL-01C` on 2026-11-30 on `feat/application`, based on `6a2f241e0f41eae294ec7e45a3fd462ced9d9a9a`. [Plan](../plans/2026-11-30-brew-session-detail-profile-data.md) · [RED evidence](2026-11-30-brew-session-detail-profile-data-red-codex.md) · [Implementer report](2026-11-30-brew-session-detail-profile-data-antigravity.md)

Antigravity stopped writes and commands before RESULT at sequence 155. Codex claimed REVIEWING at sequence 156 and verified all six frozen file hashes. A separate read-only review found no blocker and compared 84 encoder and projection fields directly with the accepted migration. The four encoders frame fields in physical column order and preserve a binary digest as lowercase hexadecimal, keeping null and empty distinct.

The table composer preserves 21 predecessor tables verbatim and computes four digests from the supplied operation, step, usage and revision rows. The expected manifest has 25 sorted tables and changed table counts of 8, 3, 5 and 6 respectively. The drift tests prove that missing observed rows, changed digest bytes and a changed current pointer affect the result. Real Npgsql translated all four complete scalar `SELECT`s on a detached context. The projections contain no joins or filters and are untracked.

## Independent verification

.NET SDK 10.0.401, Release / `net10.0`, 16 logical processors. Test execution used `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. All 40 tests passed: 13 new profile data cases, 6 fixture-data cases, 7 batch cases and 14 earlier resource-profile cases.

| Gate | Result |
| --- | --- |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 517 files checked, 25.26 s wall time |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings or errors, 2.57 s wall time |
| Infrastructure pure tests with the four [selected classes](../plans/2026-11-30-brew-session-detail-profile-data.md#verification) | Exit 0, 40 passed, zero failures or skips, 7.97 s wall time |
| Staged whitespace check and exact frozen hashes | Passed |

This slice adds disconnected components. The targeted policy selected zero live integration tests. Registration, manifests, CLI, credentials, settings and the persistent store were outside the working diff. The later registration must prove current-profile SELECT-only compatibility before fixture rollout. Codex removed 12 exact owned logs and TRX files and their three empty directories. The five verified empty directories retained from the previous data and batch steps were also removed. Preparation notes for registration remain under ignored `.artifacts/`.
