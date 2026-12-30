# P3-ATTRIBUTION — versioned guide answers (offline)

Roadmap §3; KNW-02/05; 2026-12-30-phase3-guide.md; schema module 09.
Implement only server/src/BrewBotApp.Application/Communication/Knowledge/*.cs,
server/tests/BrewBotApp.Application.Tests/Communication/Knowledge/*.cs.
Report docs/superpowers/reports/2026-12-30-phase3-attribution-antigravity.md.
Apply test-first, architecture, csharp, verification, review-and-cleanup.
No persistence/DI, file IO in production, dependencies, LLM, Telegram, network
or DB. No invented production IDs. Distinguish an offline core from live support.

- Pure typed guide service: create from trusted registered document version ID,
  relative path docs/knowledge/pils.md, full git revision
  f2fc1d85e996db660941b24210a46a11f6cd9661 and exact Markdown bytes.
  Pin SHA-256 ca0ba99b7a89b6c011923cb06fd3d9f8276d4eddbaf9145572a5e9a83d23aae6;
  reject empty ID, wrong metadata, altered content before extracting sections.
  Do not retain mutable caller bytes. Tests read the actual file, not a copy.
- Answer a typed general style IBU query (3B, 5D or compare; optional
  nonnegative decimal IBU) with concise Russian prose using that section,
  inclusive range check and only its official link from the guide. Comparison
  cites both in deterministic order, labels inference and avoids choosing a
  style by IBU alone. Unknown style/intent including personal facts, calculations
  or water: explicitly unsupported, no sources. No free text parsing, no
  model-supplied URLs, no citations for unused passages.
- Return immutable ordered source records fit for answer_source (zero-based
  position, kind Markdown, document version, locator pils-3b or pils-5d,
  nonempty claim label; no chunks). Separate ModelGeneral attribution helper
  for unsourced general explanations: Russian label, nonblank locator and claim
  label, no link/document/chunk. Do not generate arbitrary model prose.
- Render sources from an already owner/message-scoped saved snapshot, verifying
  nonempty owner and message IDs match the request before disclosure. No
  re-search. Sort by position, reject malformed/duplicate positions, unsupported
  kinds or inconsistent fields. Resolve only exact version + locator against
  verified guide, never trust saved URLs; unavailable version must not get
  replacement links. No cross-owner metadata leakage. Keep the API minimal.
- RED with compile-only scaffolds, then GREEN: actual bytes, tampering, negative
  cases above, inclusive 22/40 vs 30/45 and just outside, 25 and 35, single vs
  both links, saved order, ownership, unknown section/version and model-only.
  Use scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3attr/red
  -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication.Knowledge'
  -SkipFull then -Phase final -OutDir .artifacts/p3attr/final without -SkipFull.
  Preserve logs/TRX for review and report tests_final evidence.

## Correction 1

Use existing implementation as baseline. Initial scaffold exceptions alone
are not behavioral evidence. Add real failing assertions before correcting:

- 40.0000001 IBU is not 40; 29.9999999 is not 30. Format decimals exactly
  without spurious rounding in single and comparison prose, test verdicts.
- Saved claim labels are copied verbatim into user-visible text. Never emit
  untrusted links or forged lines: render only trusted labels and URLs in
  Text, retaining claim metadata separately as data, not executable markup.
  Test injected URL/newline labels for Markdown and ModelGeneral, and a
  ModelGeneral-only reply with no URLs. Reject padded known section locators
  or return unresolved (exact match, no silently trimming to verified).
- Position int.MaxValue is schema-valid: avoid overflow of display index.
  Hash and decode one private snapshot of the supplied bytes, not two reads
  of a caller-owned span. Keep existing validations.
- Same gates with .artifacts/p3attrc1/red and .artifacts/p3attrc1/final.
  Report docs/superpowers/reports/2026-12-30-phase3-attribution-c1-antigravity.md.
  Include assertion failures, final evidence and confirmed command stop.
