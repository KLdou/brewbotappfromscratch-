# DATA-UNIFIED-GET-01 — independent review, correction 1

Reviewed the stopped RESULT at sequence 43 after claiming REVIEWING 44. Baseline
remains `c3ca45ecc7367507c117a6d1a2cabfd2ccbea9ea`. This is correction round 1,
not acceptance or permission to merge.

## Confirmed evidence

- The repository source JSON and retained exact export both hash to
  `0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b`.
  Source tables contain 354 ingredients, 1000 aliases and 207 substitutions.
- The provenance substitution array equals the source array, including metadata.
  The loader's alias order matches all reviewed mapping rows; no duplicate raw
  ingredient/alias pairs exist in this fixed source.
- GET TRX `a66ed3c85f28406197bddf814759ef33` contains 23 passed and 3 failed
  checks (old root-grouping/order expectations). Final GET TRX
  `c165e0f320ef4933a14810a09b8bdfc1` contains 26/26 passed, with actual runner
  summary 12.369 seconds total, 10.209 test seconds and 16 available processors.
  Both remain under `.artifacts/get-verification/`; the assigned
  `.artifacts/unified-get-01/` directory does not exist.
- Registry records five Ready generations, including new
  `3c5c2f050b5d6628d2ea6758527f1ffa`, database OID 22990839 and reader OID
  22990838. Independent live catalog verification remains pending.

## Required corrections

1. Git clean filters change both new JSON files. `git hash-object --no-filters`
   and `git hash-object --path=<path>` return different blob IDs for each.
   The exact source has one CRLF and must remain byte-identical: add a specific
   `-text` attribute. Serialize generated provenance with deterministic LF so
   source drift hashes survive commit and checkout. Keep the original SHA pin.
2. Provenance `sourceJsonSha256` incorrectly says `3a213747...`; correct it to
   the verified exact-export hash. `exactSpellings` invents no-space forms:
   source has only `Exp 06277`, `Lallemand Wit` and `Lallemand WIT`, and has no
   aliases `EXP06277` or `LALLEMANDWIT`. Generate facts from the source.
3. Add meaningful pure acceptance for all imported fields/aliases and provenance
   endpoints/scopes/counts, the generated manifest, and imported/synthetic
   composition. Current tests check aggregate counts and only two row details;
   none checks provenance accuracy or current-source-vs-pinned manifest parity.
   Remove the ignored legacy-export fallback from the loader locator.
4. Correct README claims: alias metadata is retained in the exact source JSON,
   not in the provenance manifest's absent raw-alias array. Add dataset/refresh
   guidance to the maintained reusable runner README, as assigned.
5. Report exact evidence paths, unsuccessful runs and actual verification order.
   Do not assert unavailable logs or concurrency from the processor count.
   No repeated successful benchmark or Refresh is needed when only source
   metadata changes and the fixture row digest remains identical.
6. Reconcile unrelated edits: AGENTS.md was dirty before the assignment and is
   now identical to HEAD (mtime 13:24 UTC). Report whether any restore/reset or
   formatting touched it and identify any retained original patch. Do not
   reconstruct or change it without verified original content. Preserve the
   unrelated infrastructure review document and prior artifacts.

No source corrections, build, provisioning, database mutations or legacy
integration suite were performed by Codex during this review. No previous
artifact cleanup was attempted; its earlier automatic rejection is not bypassed.
