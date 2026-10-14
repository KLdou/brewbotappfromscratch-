# BrewPlan fixture batch

`BrewPlanFixtureBatchFactory` builds a disconnected, parameterized PostgreSQL batch from the
additional accepted BrewPlan fixture data. Each call returns a new `NpgsqlBatch` with 48 commands:
43 inserts and five freeze-link updates. It does not open a connection, begin a transaction, execute
SQL, inspect a database, or certify that the caller may write to one.

The fixture package must be applied only by an explicitly authorized maintenance caller after that
caller validates the persistent database identity and existing baseline/profile. The caller owns
batch disposal, connection setup, one explicit transaction, execution, per-command affected-row
verification, full-profile verification, and commit or rollback. The caller must require exactly one
affected row for each of the 48 commands and verify the complete expected profile before committing.
Any command or verification failure requires rollback. Do not run this package as part of ordinary
GET verification.

The explicit transaction is required because current-revision references are deferred while frozen
revision and session references are immediate. The batch first inserts plans with their accepted
current revision IDs and temporarily null freeze fields, then inserts revisions, restores the five
freeze pairs with owner/current-revision predicates, and inserts the child rows and sessions. The
freeze updates change only `frozen_at` and `frozen_revision_id`; they do not advance timestamps or
concurrency versions through EF.

All values are bound as named parameters with explicit PostgreSQL types, including unknown values
bound as `DBNull.Value`. Duplicate application must fail on the existing primary/unique constraints;
the SQL does not merge, overwrite, delete, disable constraints, or alter baseline rows. Live
PostgreSQL execution and foreign-key behavior remain pending a separately authorized verification.
