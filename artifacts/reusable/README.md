# Inventory query verification

The [targeted integration policy](../../docs/decisions/2026-10-11-targeted-integration-tests.md)
supersedes the automatic execution guidance below. Until TEST-GET-01 adds the persistent GET
runner, do not invoke this legacy seeded runner for routine GET verification. Its PostgreSQL
fixtures provision and write data. Retain it for a relevant schema change or explicit user
request; the historical invocation below describes its current implementation, not a default gate.

Run `powershell -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env` from any directory. The script resolves the project root from its own location, builds the solution once in Release with bare `-m`, then runs the Application, Infrastructure and focused PostgreSQL test projects concurrently without rebuilding. PostgreSQL configuration must provide valid `BREWBOT_TEST_ADMIN_CONNECTION` through the selected env file; the harness creates owned runtime roles. The script does not print or copy the connection values.

Pass `-Configuration Debug` to change the build/test configuration. Pass `-Baseline` to omit the new Application project and restrict PostgreSQL tests to the existing inventory repository suite. Outside baseline mode, the runner covers Application tests, Infrastructure tests, and PostgreSQL integration tests for inventory repositories, package/reservation queries, balance queries, and canonical ingredient search (`CanonicalIngredientSearchDatabaseTests`). Each run records logs, TRX results, worker evidence and owned database cleanup under ignored `.artifacts/application-inventory/<run-id>`; the cleanup command also runs after a build or test failure and removes verified owned remnants after interrupted test processes. To rerun cleanup after an interrupted runner, use `powershell -File scripts/cleanup-owned-test-databases.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`.
