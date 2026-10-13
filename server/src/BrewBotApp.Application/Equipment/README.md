# Application Equipment Read Queries

This namespace contains the public Application contracts, queries, and repository boundaries for owner equipment read access.

## Scenarios

1. **Owner Equipment List (`IEquipmentQueries.ListEquipmentAsync`)**
   - Retrieves a paged list of equipment owned by the current actor.
   - Filters by optional literal case-insensitive substring of `Equipment.Name`, canonical `Kind`, canonical `OperationalStatus`, and optional archive inclusion (`IncludeArchived`).
   - Filters combine with `AND`.
   - Orders by `UpdatedAt` descending then `EquipmentId` ascending.
   - Preserves saved precise capacities (ml) and `null` values without synthetic defaults.
   - Budget: <= 2 SELECTs (count + projected page), no child collection or metadata loading.

2. **Owner Equipment Detail (`IEquipmentQueries.GetEquipmentAsync`)**
   - Retrieves full details for an owner's equipment by `EquipmentId`.
   - Projects root summary, boil-off rate (ml/h), notes, concurrency version, physical power collection ordered by `Watts` ascending then `PowerId` ascending, and optional measurement device.
   - Child power rows and measurement device respect owner isolation (`UserId == ownerId`) and child archive filtering (`IncludeArchived`).
   - Preserves raw offset, calibration temperature (°C), and dimensionless wort correction factor.
   - Budget: <= 1 SELECT for found and not-found states; zero tracking entries.

## Explicit Non-Goals & Boundaries

Basic owner read access follows the [accepted decision](../../../../docs/decisions/2026-10-13-basic-read-access.md).

- **Actor Isolation**: Queries never accept an external `UserId`. The actor is sourced exclusively from trusted `IApplicationActorContext` via `IQueryAccessService` and requires an authenticated non-empty `UserId`. Owner reads require no discrete capability permissions.
- **Domain Mutability**: Read-only queries perform no domain state modifications, calculations, heating rate simulations, occupancy tracking, or session adaptations.
- **Exclusions**: `Equipment.Metadata`, `EquipmentPerformance`, and legacy commercial manufacturer/store profiles are intentionally excluded from these core read projections.

## Specifications & References

- Design Specification: [docs/superpowers/specs/2026-10-13-equipment-queries-design.md](../../../../docs/superpowers/specs/2026-10-13-equipment-queries-design.md)
- Implementation Plan: [docs/superpowers/plans/2026-10-13-equipment-queries.md](../../../../docs/superpowers/plans/2026-10-13-equipment-queries.md)
- Future Agent Tool Cards: [docs/agent-tools/equipment-queries.md](../../../../docs/agent-tools/equipment-queries.md)
