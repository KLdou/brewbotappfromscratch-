# Mailbox monitor — one-hour timeout

Date: 2026-10-09. Executor: Codex, explicit user-authorized small tooling change.
Independent of Antigravity's RUNNING INF-03; its task source/report were not inspected
or edited for this change. Active session and mailbox task remain unchanged.

Changed scripts/wait-agent-mailbox.ps1 default/max TimeoutSeconds from 50 to 3600.
PollIntervalSeconds remains 10. RESULT/READY/STOP/error still return at the next check;
TIMEOUT continues the same task's waiting cycle after one hour. Explicit shorter timeouts
remain available for tests. Updated the shared protocol; both roles use the same script.

Added real-process regressions for Codex/Gemini default one-hour heartbeat deadlines,
explicit 3600-second timeout interrupted by STOP, and actual delayed RESULT after 51
seconds. Existing 23 protocol/identity/error cases retained.

RED: two new default-deadline tests failed against the original script, actual 50 versus
expected 3600 seconds (python -B -m unittest with the two named new methods).
GREEN: python -B scripts/tests/test_wait_agent_mailbox.py; exit 0, 27/27 passed,
16 logical processors / 16 workers, 55.882 seconds (outer process 56.260 seconds).
Evidence: .artifacts/agent-mailbox-tests/2d8367920781491db536a91ea4d141b5/summary.json;
raw runner output .artifacts/agent-mailbox-hour-timeout/tests.log.
No PostgreSQL/.NET suite selected: this change affects only monitor tooling.
The copied main-checkout tooling is synchronized after baseline hash comparison;
no main merge or main commit is performed. No credentials/control task changes.
