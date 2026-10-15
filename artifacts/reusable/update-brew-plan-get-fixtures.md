# BrewPlan persistent GET fixture maintenance

This command prepares the existing persistent GET database for the accepted BrewPlan profile in place. It targets generation `3569b40545ab702eed6149f26a7fb217`, database `bbget_3569b40545ab702eed6149f26a7fb217`, and reader `bbgetr_3569b40545ab702eed6149f26a7fb217`. It preserves the database, role, OIDs, server identity, schema, and ownership markers while adding the accepted 43 rows and granting `SELECT` on `brew.brew_plan_step` and `brew.brew_session`.

The command is a maintenance write operation. Run it only after the user explicitly approves the concrete transition and downtime. Normal GET verification remains read-only. This code-preparation task did not run the command or connect to PostgreSQL.

## Prerequisites

- .NET SDK 10.0.401 and repository-pinned packages, including Npgsql 10.0.3.
- A current baseline `.env.get-tests.local` at the repository root, independently published from the validated persistent registry. It contains the reader connection, generation, database OID, role OID, server identity, and ownership nonce.
- An explicit administrator environment file outside Git containing `BREWBOT_TEST_ADMIN_CONNECTION`. The command reads this file directly; process and user environment overrides are ignored.
- A Ready registry entry and matching stage journal for the fixed generation; live schema, server, OIDs, ownership markers, full baseline row state, and reader privileges must agree with the fixed manifests.
- A fresh dedicated evidence directory under `.artifacts/brew-plan-fixtures-01/`, such as `.artifacts/brew-plan-fixtures-01/20261014-brew-plan-maintenance/`.
- No unresolved BrewPlan recovery marker, active competing database connection, or `.agent-exchange/STOP` file.

## Normal update

From the repository root, after building the Release solution, use:

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-brew-plan-get-fixtures --settings-file .env.get-tests.local --env-file .env --evidence-directory .artifacts/brew-plan-fixtures-01/20261014-brew-plan-maintenance
```

The optional `--registry-dir` must resolve to the repository-owned `.artifacts/persistent-get-databases` directory. Unknown or duplicate switches and missing values fail before configuration or database access. CLI failures print only an exception type and a fixed safe description; inspect local protected evidence for diagnosis.

Before role mutation, the command stores six raw recovery images in the evidence directory and creates an immutable marker at `.artifacts/persistent-get-databases/3569b40545ab702eed6149f26a7fb217.brew-plan-recovery.marker`. It temporarily disables reader LOGIN, rechecks for competing connections, verifies the baseline while holding locks on all 18 domain tables, executes the accepted batch within a caller-owned transaction, validates all 48 individual row counts, grants only the two specified SELECT privileges, forces constraints immediate, and verifies the candidate state before commit. It independently restores reader LOGIN, verifies reader access and least privilege, publishes candidate journal, registry, and settings images, and removes the marker only after all three files agree.

Do not delete evidence while a marker exists. The six images may contain credentials and must stay in ignored `.artifacts/`; do not print, copy into reports, or commit them. After independent maintenance acceptance, Codex may clean up this task's evidence.

## Recovery

Use `--recover` only when the matching immutable BrewPlan marker and evidence exist. The recovery path validates image hashes and transition semantics, validates the preimage identity against live server/database/role ownership, classifies the exact full database contents, and never replays inserts. An exact baseline restores the saved before images; an exact candidate publishes the saved after images. Unknown or mixed row data fails closed and leaves the marker and evidence for investigation.

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-brew-plan-get-fixtures --settings-file .env.get-tests.local --env-file .env --evidence-directory .artifacts/brew-plan-fixtures-01/20261014-brew-plan-maintenance --recover
```

Recovery requires the same evidence directory named in the marker. It cannot create new evidence or use a different registry. Do not edit the marker or images; recalculating hashes does not authorize altered identity or metadata.
