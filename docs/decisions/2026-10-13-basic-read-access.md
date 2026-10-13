# Basic read access — 2026-10-13

Status: user-approved direction and implementation scope in the current conversation.

## Decision

Core brewing functions are available to every authenticated user. The currently implemented
owner inventory and recipe reads require a trusted authenticated actor and enforce ownership;
canonical dictionary search requires authentication and reads the global dictionary.
Do not require separately granted InventoryRead, RecipesRead or CanonicalRead capabilities.
Remove ApplicationPermission and IApplicationActorContext.HasPermission from the current model.
Current read scenarios no longer produce PermissionDenied. Unauthenticated access still returns
AuthenticationRequired and cannot invoke persistence. UserId comes only from trusted context;
an API/AI caller never supplies, assigns or switches the actor.

Future feature flags can control rollout of additional features when concrete requirements exist.
Do not implement a feature-flag system, subscription tiers or administrative write permissions in
this task. Owner isolation, administrator-controlled dictionary writes and server enforcement of
viewer business-write restrictions remain required. The earlier UI decision's domain-read permission
wording does not mandate separate per-domain read capability grants.

## Shared implementation

Use constructor-injected IQueryAccessService and IQueryRequestValidator in the five existing
Query classes (eight methods). The user considered a base Query handler and selected the service
composition option. Request DTOs stay parameter-only; no base class, generic execution pipeline
or hidden actor/service dependency in DTOs.

Access checks cancellation first and then trusted UserId once per call. Shared request validation
covers pagination and detached ingredient selection snapshots. Scenario-specific validation and
the relative order of its errors stay local. Canonical required text and recipe optional text
remain distinct. The previously canceled CountMatches/ListMatches optimization stays canceled.

This supersedes read-permission requirements in earlier query design documents and the initial
query reuse audit. Update every affected future tool card's permissions/errors in the same task
and commit. Retain historical reports as history; do not rewrite old successful/failing evidence.

Plan: [APP-QUERY-COMMON-01](../superpowers/plans/2026-10-13-query-common-services.md).
