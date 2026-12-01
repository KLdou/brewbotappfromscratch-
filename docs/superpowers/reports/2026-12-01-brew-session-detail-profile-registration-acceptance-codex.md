# Brew session detail profile registration acceptance

Codex accepted `PREP-BREW-DETAIL-01D` on 2026-12-01 on `feat/application`, based on `078959ad81f37751f9d05d14e63caf86a4ec0658`. [Plan](../plans/2026-11-30-brew-session-detail-profile-registration.md) · [RED report](2026-11-30-brew-session-detail-profile-registration-red-codex.md) · [Implementer report](2026-12-01-brew-session-detail-profile-registration-antigravity.md)

After the overnight break, the user selected Antigravity again. Codex recorded working session `26ab51cc-6438-43b3-a162-0ad46522f411` and preserved activation of the existing IDE file transport. The shared-profile tests prepared before the break were already proven RED and handed off as critical frozen checks. Antigravity claimed READY at sequence 159 and stopped all commands and writes before RESULT at 160. Codex claimed REVIEWING at 161. All 12 frozen files matched their SHA-256 checksums.

## Independent diff review

The new registry entry is exact `brew-session-detail-v1`. The profile loads a fixed 25-table manifest and validates it against the data and source closure. Its live method checks cancellation and connection, reuses the caller-owned connection, runs the accepted predecessor inventory and four scalar `SELECT`s, and replaces the partial operation digest with the full observed operation digest. It does not change caller connection ownership. Both predecessor data hashes and the schema hash remain as planned. The source-only changes were checked byte-for-byte by reversing each source hash token to its original value. The CLI protected-name list changed only for the new candidate and its predecessor archive. Existing settings publication works for the new ID with synthetic test files.

Codex found a Git normalization issue during acceptance. The worktree manifest and archive bytes had CRLF, but staging under the prior attributes would convert them to LF. `git hash-object --no-filters` differed from the filtered Git object for five byte-sensitive JSON files. That would change exact recovery/archive hashes and make the working-copy regression evidence unreliable in a fresh checkout. Scoped `-text` entries preserve their approved bytes through Git, following the existing exact equipment predecessor asset convention. The older pre-resources archive's stored object is restored to the already tested worktree bytes, with no change to its accepted SHA-256. No runtime code or test expectations were changed in this correction. The final index objects were checked against the worktree bytes.

Candidate data SHA-256 `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`. Source SHA-256 `b9a3e04e55bbb684dd677157ccaf3bbd7d55191211833aaf37e8293d84667f28`. The checked-in candidate manifest SHA-256 `5a003ce9022cc28a4b43a62f651898ae613fc1c264eb90e634597fa4c72b0312` was independently reproduced byte-for-byte with the Release CLI in an owned temporary path. The active resource predecessor archive retains SHA-256 `677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e`.

## Independent verification

.NET SDK 10.0.401, Release / `net10.0`, 16 logical processors. The two test projects ran concurrently with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Gate | Actual result |
| --- | --- |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 519 files checked, 21.11 s wall time |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings/errors, 3.02 s wall time |
| [Selected Infrastructure profile and drift tests](../plans/2026-11-30-brew-session-detail-profile-registration.md#verification) | Exit 0, 97 passed, zero failures/skips, 21.74 s |
| [All 14 catalogued GET scenarios on `.env.get-tests.local`](../plans/2026-11-30-brew-session-detail-profile-registration.md#verification) | Exit 0, all 97 scheduled cases passed, no missing coverage or skips, 21.38 s wall time |
| `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest <owned-path>/brew-session-detail-fixtures.manifest.json --fixture-profile brew-session-detail-v1` | Exit 0, byte-exact fixed manifest, 0.76 s |
| Frozen SHA-256, staged whitespace/scope and Git byte checks | Passed |

Real Npgsql/PostgreSQL GET verification ran against the active `brew-plan-resources-v1` reader with the 14-step SELECT-only preflight. Cold preflights in the TRX took about 7.9 s. The candidate-fixed manifest successfully loaded and was then refused on the existing physical reader as expected. The reader configuration bytes were unchanged from the pre-handoff capture. Positive live candidate execution awaits fixture rollout. No administrator access, database write/maintenance, registry or settings replacement, or mutating/round-trip suites were used. **194 tests passed in total.**

Codex removed all 26 verified temporary evidence files and nine exact owned empty directories. User edits to the agent instructions and other unrelated workspace files were excluded from the commit. Ignored rollout and registration preparation notes are retained for the next agreed task.
