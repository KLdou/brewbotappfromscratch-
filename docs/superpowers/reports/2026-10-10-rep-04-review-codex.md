# REP-04 initial review ? Codex

Date: 2026-10-10; task `20261010-rep-04-e909f2aea3`, REVIEWING20.
Predecessor `a2de1968988090ae6fb0e9f17a9201f4c71ad5c3`.

Production factory, unchanged BCL contract move and constructor-based scoped DI are correct.
Real PostgreSQL evidence was independently validated: run 05c5dee819084a5bb392db003b2c5290,
134 Infrastructure +50 PostgreSQL passed, 16 logical CPUs, 63.20s. Both children joined;
4 exactly owned database/role pairs absent on server7679853752789913772, cleanup successful.

Independent reviewer `/root/rep04_review` confirmed the following bounded corrections:

1. Make the legacy context/time EfUnitOfWork constructor internal as specified.
   Remove the unnecessary ActivatorUtilitiesConstructor attribute once only one public ctor remains.
2. Dispose every newly created test provider/scope and manually owned UoW, using async disposal
   where IAsyncDisposable services require it. Inventory helper currently loses provider/scope
   ownership; PostgreSQL DI identity assertions create two undisposed inline scopes.
3. Remove the exact duplicate inventory null-constructor test.
4. Add meaningful busy-outside-callback proof: while SaveChanges awaits its fake session,
   GetRepository rejects; release/join the save in finally. Preserve production guard logic.
5. Correct original report: new GetRepositoryTests currently has10 facts, not11.

No additional production defect was found. Reviewer commands/reads stopped. Source remains
uncommitted pending REP-04-C1 and fresh affected verification. Do not merge main.
Filesystem deletion previously rejected by automatic approval review remains unattempted;
ignored artifacts are retained, no deletion bypass. No credentials were inspected/printed.
