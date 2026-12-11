# 24seven for Windows — development preview

The native Windows client targets .NET 10/WPF. It now includes an online agenda and open-task list, shared calendar filters, date ranges, periodic refresh, and creation of basic appointments in writable calendars. It is not a full offline calendar client.

## Build locally on Windows

Install the .NET 10 SDK and classic Outlook with a configured interactive profile, then run:

```powershell
dotnet build .\windows\24seven.Windows\24seven.Windows.csproj -c Release
dotnet run --project .\windows\24seven.Windows\24seven.Windows.csproj
```

Connect to the HTTPS root of your server with your own account, select an owned writable calendar (preferably a separate "Outlook" calendar created on the web), and choose a date interval. Export the default local Outlook calendar or pick a calendar folder. Confirm before the ICS bytes are uploaded. Classic Outlook's COM exporter works from the local profile; it does not require Microsoft Graph for this path. New Outlook is not supported.

The draft client uses the dedicated Outlook snapshot API with preview and apply. It maps Outlook folder identity (a hash of StoreID and EntryID) and exported UID to a stable server event. Repeated exports update the same mapped resource; unchanged resources retain their modification time. Existing legacy imports in the same calendar with matching UIDs are skipped, not adopted. Use a fresh separate Outlook calendar if migrating from the previous prototype. Missing or cancelled source items are not deleted; rolling range exports are not authoritative for absence. No Outlook data is written or deleted. Private details/attachments are excluded; masked busy slots may remain. Subjects are included by default; full non-private details require opt-in. The temporary ICS file is deleted after reading; tokens are kept in process memory by default; optional remembered sessions are encrypted with Windows current-user DPAPI. TLS validation remains enabled and redirects are refused. Sign out before closing if server-side session revocation is required.

## Roadmap

1. Validate build and COM export on Windows 11 with classic Outlook, including PST/local calendars, all-day events, timezone changes, recurring series/exceptions and cancellation. Check export privacy and duplicate UID behaviour against actual Outlook data.
2. Validate the new source-key migrations, preview/apply and recurrence behaviour. Test stable UID exports on actual Outlook profiles; server-side masking applies to explicit PRIVATE/CONFIDENTIAL classifications. Add privacy tests for Outlook's real exported payload, conflict policy for manual edits to mapped events and optional deletion reconciliation.
3. Full native calendar/tasks UI, personal/shared permissions, polling or push, Windows notifications, secure session storage and explicit logout (initial DPAPI implementation now present).
4. Opt-in automatic sync is implemented for the default Outlook folder (5/15/30/60 minutes). It uses the confirmed rolling interval and privacy settings, checks folder identity, stops on failure and keeps a bounded history. Optional encrypted session/preferences/history persistence is now available. Optional minimize-to-tray and per-user Windows startup are implemented; retry/backoff remains pending.
5. Signed installer, CI and versioned updates. For new Outlook, investigate Graph/Office.js separately depending on account type; Graph does not replace local PST access.

Microsoft references: [calendar exporter](https://learn.microsoft.com/en-us/office/client-developer/outlook/pia/how-to-save-a-calendar-to-disk), [privacy options](https://learn.microsoft.com/en-us/office/vba/api/outlook.calendarsharing), [new Outlook extensibility](https://learn.microsoft.com/en-us/office/dev/add-ins/outlook/one-outlook).

No Windows runtime or Outlook test has been executed by this batch.

## Desktop calendar preview

Sign in, select a date and a day/week/31-day range, then refresh. The client periodically refreshes while connected and discards displayed rows when permission disappears or refresh fails. Read-only calendars are not creation targets; Outlook imports remain restricted to owned writable calendars. Basic appointment/task editing is available; recurrence-aware editing, source conflict handling and offline support remain pending.

## Remembered desktop state

Opt in with Remember session and preferences on this PC. Current-user DPAPI protects the refresh/access tokens, server/email, preferences and bounded sync history in `%LOCALAPPDATA%\\24seven\\desktop-state.dat`. The password, calendar contents and ICS exports are not saved there. Session rotation rewrites the protected state; signing out clears the stored tokens, and unchecking the option removes the saved file. On restart a saved session may be restored. Automatic Outlook sync resumes only if the user separately authorized the saved profile and the destination is still owned and writable. Only the most recent remembered account is stored. Local DPAPI protection is not a defense against malware operating as the same Windows user. Test restart, token rotation, sign-out, corrupt-state and multiple-account behavior on Windows before release.

## Desktop integration

The optional minimize-to-notification-area setting keeps the window's process and current timers running while hidden. The tray menu can reopen the window, stop Outlook sync, or exit. Closing the window still exits. The separate Start with Windows checkbox writes/removes only the current user's `24seven.Windows` Run entry and does not require elevation. It requires the native executable (not a dotnet host). Both options are off by default for a fresh installation. On a new process, remembered login may resume; automatic Outlook sync requires a separately approved saved profile. Startup settings are independent of session storage; disabling Remember removes saved tokens but does not disable Windows startup. Test tray lifecycle and startup registration on an actual Windows desktop.

## Batch 7: basic editing and task operations

Windows can edit/delete ordinary non-recurring appointments without guests in a writable calendar, and create, edit, complete/reopen and delete tasks. Existing invitation/recurrence/Outlook-mapped appointments stay read-only in this client; edit Outlook-managed data at source, other complex events in the web client. Existing task timed due dates, parent, priority and reminders are preserved. Fresh server reads check authorization and detect changed data before edits; this is not an atomic optimistic-lock guarantee. The server remains the final authorization boundary. Test the new paths on Windows.

## Resume sync and desktop reminders

After a successful manual import, opt into Remember session and separately select Resume approved sync before enabling automatic sync. The confirmation explicitly covers subsequent starts. The protected profile binds destination, source-folder hash, rolling dates and privacy settings. Restart resumes only if the saved session is valid and the destination remains owned; the folder is verified again before each upload. Stop, sign-out, unremember or a sync error clears the saved resume approval. Desktop reminders are separately opt-in, generic (no appointment title in the notification), for owned calendars only, timed WebPush reminders up to 24 hours ahead. Polling while the app is running and deduplication are session-only. OS notification settings may suppress balloons; reminders can duplicate web/mobile notifications and are not guaranteed when the app is closed, asleep, offline or starts after the due time. Test on a real Windows desktop.

See [fork preview packaging](../docs/fork-preview.md) for the unsigned portable package, per-user install script and isolated Unraid test image.


## Inno Setup installation (current preview)

The Windows preview is now packaged as a self-contained `24seven-windows-x64-<commit>.exe` installer (rather than a ZIP). The GitHub Actions Windows job uses the runner's Inno Setup compiler and Portuguese (Portugal) language file; if the runner omits it, the build retrieves the official translation from the pinned upstream revision `59bfeb8c97550528013601be451f654665ad2fc8` and checks language ID 0816. The stable AppId and default installation folder `%LOCALAPPDATA%\Programs\24seven-preview` support in-place installation for the current user without administrator access. The setup creates a Start menu entry and optional desktop shortcut, and registers a Windows uninstaller. Fully close 24seven, including its tray process, before installing/updating. An application mutex prevents replacing running app files. The installer does not change Windows startup preferences; the uninstaller removes only the startup entry pointing at its own executable. Local encrypted preferences/session data and server records are retained, so sign out before uninstalling if revocation is required. Older ZIP copies elsewhere on disk are not removed automatically.

Build from the repository root on Windows with .NET 10 SDK and Inno Setup 6.5+:

```powershell
dotnet publish windows/24seven.Windows/24seven.Windows.csproj -c Release -r win-x64 --self-contained true -o publish-windows
./windows/installer/Build-Installer.ps1 -Version 0.1.0.1 -Commit 000000000001
```

The CI test runs the installer twice and the uninstaller on a disposable Windows runner, checks the executable and assembly and verifies that a local-data sentinel survives. It does not test interactive rendering or Outlook COM. The setup is not Authenticode-signed; Windows may show an unknown-publisher warning. Download from the trusted HTTPS server and verify SHA256. A trusted Windows code-signing certificate is a separate future distribution requirement.
