# Shared calendars — implementation notes

## Batch 1: access foundation (not a deployable feature)

The owner remains unchanged; a grant records a calendar ID, an existing active account ID and read/write permission. No event copies. Both database providers have additive migrations. Deleting a calendar or recipient removes the associated grant.

The new policy is deliberately not exposed through existing routes yet. Existing web, mobile and CalDAV requests remain owner-scoped. Do not deploy this branch until feature integration and migration tests pass.

## Batch 2: owner management and REST reads (not deployable)

- Owner-only list/grant/revoke at `/api/calendars/{id}/shares`. Grant by exact normalized email of an existing enabled account; no public directory.
- REST calendar list, event list/search/detail and task list/detail include granted calendars. Shared calendars advertise `accessRole: reader` regardless of requested editor permission until writes are fully implemented. The recipient retains a personal default.
- Shared writes remain owner-only. Explicit invalid event/import targets now fail rather than falling back to a personal calendar. The original owner-only export and mobile/CalDAV paths remain unchanged.
- Added service tests for ownership isolation, revocation, read scopes and blocked writes. UI integration, generated client schemas, concurrency handling, and CI validation are still required.

## Batch 3: editor writes (draft)

REST editor grants allow ordinary appointments, recurring series/occurrences and tasks to be created, updated and removed within the granted calendar. The original owner-scoped implementation handles recurrence, quotas and persistence; authorization is checked before delegation. No cross-calendar moves or task parent changes to another calendar are permitted. Invitations/guest-bearing series remain owner-only, and delegates cannot add guests or RSVP as another account. Reminders belong to the calendar owner's account, and categories are resolved in that account. The web client must communicate these restrictions.

Added service tests for editor actions, invitations, moves and revocation. A grant change racing a write still needs explicit concurrency review; CalDAV and mobile sync remain separate tasks. No production release.

## Batch 3b: web sharing UI (draft)

Settings > Calendars exposes owner-only sharing by account email, role selection and revocation. Shared rows are labelled reader/editor and omit owner settings. Web event/task editors and checkboxes respect reader grants; editing existing shared resources stays in the same calendar. Invitation-bearing shared events are read-only for editors. The import/export picker remains owner-only while its endpoints are owner-scoped. The OpenAPI TypeScript schema was updated by hand; regenerate it and validate all web flows in CI. Review additional keyboard/quick-form paths and multi-tab permission changes before release.

## Batch 4a: CalDAV shared discovery and reads

Both reader and editor grants are exposed as read-only collections through CalDAV: discovery, PROPFIND, REPORT, sync-collection and resource GET. PUT and DELETE refuse writes to shared collections (403); unshared/revoked collections return 404. This deliberately does not delegate CalDAV writes through the lower-level iCalendar handler, which would bypass the REST invitation restrictions. Existing own-calendar writes remain unchanged. Added handler tests for discovery, privileges, GET, PUT, DELETE and revocation. A real DAVx5/iOS client test remains required; previously downloaded offline copies cannot be remotely erased.

## Windows client and local Outlook (new scope)

See [Windows development preview](../windows/README.md). Initial WPF client connects to the existing HTTPS API, exports selected calendar/date range from classic Outlook through COM and imports it after confirmation. It is an import-only prototype, not continuous synchronization: a dedicated source mapping/upsert API, desktop calendar UI, scheduled sync, installer and Windows tests remain outstanding. No changes are made to Outlook or production data without the user's import confirmation.

## Batch 4b: native mobile read-only sync

The protocol-1 pull now includes readable shared calendars (both roles marked read-only), their events/series and tasks. A hash of readable shared calendar IDs is carried in the opaque cursor; gaining or losing a calendar forces a full listing even if its events predate the normal delta overlap. Legacy cursors remain valid when no calendars are shared. Recipient payloads omit owner reminder schedules and foreign category IDs; owner payloads are unchanged. Shared calendar pushes are not enabled, including create operations. The existing Android client drops missing calendars and orphan server rows when it next pulls. Offline copies cannot be remotely erased before contact; client edit overlays, notifications, push wake-up and real Android regression tests still need review. The added service test covers old events, scope reset, blocked writes and revocation.

## Batch 5: Outlook snapshot upsert and session-only scheduling

Owner-authorized `POST /api/calendars/{calendarId}/outlook?folderKey=...&preview=true` previews a bounded ICS snapshot; `preview=false` applies it atomically. Additive migrations introduce a nullable unique hash key on event masters. It maps owner/original destination/folder/UID, never adopts unmanaged events or rewrites invitations. Private/confidential series are masked, alarms and guests are not imported, missing/cancelled events are not deleted. Existing mapped source fields may be overwritten by Outlook; moved events and invited events are skipped. Actual Outlook UID stability, private export behavior, recurrence exceptions, provider migrations and conflict behavior still require verification. Windows client supports preview, apply and session-only opt-in automatic sync with an in-memory history. No production deployment.

## Batch 6: Windows online agenda and protected state

Native WPF date selector and day/7-day/31-day agenda, open tasks, calendar role filter, appointment details and basic creation in writable calendars. Existing events and tasks remain read-only in this preview; server authorization remains authoritative. Poll every minute while connected and clear the displayed rows on refresh failure or missing permissions. Optional Windows DPAPI state stores the most recent account/session, preferences and bounded sync history. No passwords or calendar payloads stored in that state; no automatic Outlook synchronization resumes after restart. Optional minimize-to-tray and Windows startup now implemented; installer, offline functionality and Windows runtime validation remain outstanding.

## Batch 7: Windows editing, restart consent and isolated preview packaging

Windows implements ordinary event edit/delete and task CRUD/completion, rechecking permissions before writes. Recurrences, invitations and Outlook-managed appointments stay read-only in the Windows client. Optional Outlook restart approval is tied to the DPAPI-stored account and confirmed folder/destination, checked again before each upload; stop/sign-out/error clears approval. Desktop reminders are opt-in generic native balloons for own timed events/tasks (WebPush offset up to 24 h). A fork-only PR workflow packages a self-contained unsigned Windows x64 ZIP and a health/smoke-tested Docker image with commit-specific GHCR tag and TAR.GZ artifact. See [preview deployment](fork-preview.md). No live upgrade or signed updater yet.

## Remaining work

- Owner-only sharing endpoints, exact email lookup, list/update/revoke grants; prevent enumeration and manage concurrent updates.
- Apply explicit read vs write scope to calendar lists, event reads/search, recurring writes, moves, tasks, import/export. Keep deletion and calendar settings owner-only. Decide category ownership, quota accounting, invitation organizer and reminder semantics before opening editor writes.
- UI: access role, shared calendar label, read-only view, owner sharing dialog; preserve personal calendar bootstrap.
- CalDAV: discovery, privileges and all resource paths; deny unauthorized writes. Android: full/incremental sync, permission changes and revocation of cached calendar/event/task data; ensure no offline replay restores revoked access.
- Add integration tests for every route, permissions, cascades, revocation, invitation side effects, and upgrade of existing SQLite/PostgreSQL databases.
- Publish a separate tested container image to GHCR. Never deploy from a work-in-progress branch.

## Deployment and rollback

Before switching images, stop the Unraid container and back up its persistent appdata and configuration (including SQLite database/WAL or PostgreSQL dump, depending on installation). Test on a separate copy. Restore the complete backup and original image if rollback is required. Do not downgrade against an unverified migrated database.

Batch 2 exposes REST management and reads on this draft branch only. Do not deploy or merge before UI, writes, sync and end-to-end validation.
