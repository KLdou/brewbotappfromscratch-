# Persistence and data transfer

## EF queries

- EF queries: prefer explicit `Select` projections and `Include`/`ThenInclude` for known data
  requirements (ideally one query). Avoid lazy-loading proxies by default and N+1 queries; use
  split/separate loads only with justification. Project only needed properties before
  materialization; full entities only when passed to handlers with unknown field needs.

## Schema and SVG exports

- Schema: maintain `docs/architecture/database-map.md` (overview, module ER, column dictionary,
  proposed/accepted/implemented). Every schema change updates diagrams, exact types, nullability,
  defaults, units, keys, constraints, indexes, FK delete rules, migration version, and comparison
  against real PostgreSQL catalogs in an owned test DB (not only the EF model).
  Record migration version and verification evidence per module.
- For every schema change, regenerate affected browser-viewable SVG exports and run
  `python -B docs/architecture/schema/render.py --check` as described in the
  [database map](../architecture/database-map.md#обновление-карты). Keep the export and
  [catalog comparison](../architecture/schema/README.md) procedures reproducible.

## Legacy data

- Seed source files alone are not proof of actual database contents.
- Data transfer (Unified dictionary only): inventory actual DB rows first (keys, names, aliases,
  relations); preserve read-only export, counts, hashes, deterministic mapping. Do not invent
  hierarchy/tags, silently merge names, import old
  users/recipes/inventory/history/credentials/schema, or modify old app data.
