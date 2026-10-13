# Update the current GET database for equipment fixtures

Date: 2026-10-13. Status: explicitly authorized by the user in this working session.

The user chose to update the current database, rather than create another generation:
«Давай мы обновим текущую базу данных.» The exact authorized target is
`bbget_3569b40545ab702eed6149f26a7fb217`, generation `3569b40545ab702eed6149f26a7fb217`.

This is a narrow exception to immutable Ready fixture content in the targeted integration policy.
Perform separately reviewed maintenance while no readers are connected; then ordinary GET tests
continue to use the same database/role/independent identity and SELECT-only preflight.
Do not run the existing -Refresh path: that creates a new generation.

Add only reviewed synthetic equipment, equipment_power and measurement_device fixtures and SELECT
grants to the existing reader. Preserve the original 13 fixture tables byte-for-byte according to
their deterministic content hashes. No schema changes, migration, create/drop database, reset,
data deletion, other-generation change, role password change or old application access.

Keep generation, database/role OIDs, server identity, nonce and CreatedAt. Archive old manifest and
registry metadata, then record the reviewed new fixture hash for this same identity after successful
read-only verification. Any interrupted metadata update fails closed and requires recovery against
the saved before/after evidence; never discard conflicting registry history automatically.

The maintenance invocation may use administrator credentials from ignored configuration; GET
verification may not. Maintenance temporarily disables login only for the exact owned reader role,
requires zero other connections to the target database, and restores its original LOGIN state on
success/failure. It never terminates other sessions. An interruption leaving NOLOGIN requires explicit
safe recovery for this same identity before tests continue.

No mutating/round-trip test suite is requested by this maintenance decision. Keep all existing
databases. Plan: [PREP-EQUIP-GET-01](../superpowers/plans/2026-10-13-equipment-get-fixtures.md).
