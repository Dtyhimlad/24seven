# Shared calendars — implementation notes

## Batch 1: access foundation (not a deployable feature)

The owner remains unchanged; a grant records a calendar ID, an existing active account ID and read/write permission. No event copies. Both database providers have additive migrations. Deleting a calendar or recipient removes the associated grant.

The new policy is deliberately not exposed through existing routes yet. Existing web, mobile and CalDAV requests remain owner-scoped. Do not deploy this branch until feature integration and migration tests pass.

## Remaining work

- Owner-only sharing endpoints, exact email lookup, list/update/revoke grants; prevent enumeration and manage concurrent updates.
- Apply explicit read vs write scope to calendar lists, event reads/search, recurring writes, moves, tasks, import/export. Keep deletion and calendar settings owner-only. Decide category ownership, quota accounting, invitation organizer and reminder semantics before opening editor writes.
- UI: access role, shared calendar label, read-only view, owner sharing dialog; preserve personal calendar bootstrap.
- CalDAV: discovery, privileges and all resource paths; deny unauthorized writes. Android: full/incremental sync, permission changes and revocation of cached calendar/event/task data; ensure no offline replay restores revoked access.
- Add integration tests for every route, permissions, cascades, revocation, invitation side effects, and upgrade of existing SQLite/PostgreSQL databases.
- Publish a separate tested container image to GHCR. Never deploy from a work-in-progress branch.

## Deployment and rollback

Before switching images, stop the Unraid container and back up its persistent appdata and configuration (including SQLite database/WAL or PostgreSQL dump, depending on installation). Test on a separate copy. Restore the complete backup and original image if rollback is required. Do not downgrade against an unverified migrated database.

Batch 1 does not enable sharing on any client. Tests must run in CI before integration.
