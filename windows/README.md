# 24seven for Windows — development preview

This is the first native Windows client scaffold, targeting .NET 10/WPF. It is not a full calendar client or an installer yet.

## Build locally on Windows

Install the .NET 10 SDK and classic Outlook with a configured interactive profile, then run:

```powershell
dotnet build .\windows\24seven.Windows\24seven.Windows.csproj -c Release
dotnet run --project .\windows\24seven.Windows\24seven.Windows.csproj
```

Connect to the HTTPS root of your server with your own account, select an owned writable calendar (preferably a separate "Outlook" calendar created on the web), and choose a date interval. Export the default local Outlook calendar or pick a calendar folder. Confirm before the ICS bytes are uploaded. Classic Outlook's COM exporter works from the local profile; it does not require Microsoft Graph for this path. New Outlook is not supported.

The initial import uses the existing 24seven API. It skips existing UIDs across the user's calendars; it does **not** update edited appointments, reconcile deletions, or continuously sync. No Outlook data is written or deleted. Private details/attachments are excluded; masked busy slots may remain. Subjects are included by default; full non-private details require opt-in. The temporary ICS file is deleted after reading; tokens are kept in process memory, TLS validation remains enabled, and redirects are refused. Sign out before closing if server-side session revocation is required.

## Roadmap

1. Validate build and COM export on Windows 11 with classic Outlook, including PST/local calendars, all-day events, timezone changes, recurring series/exceptions and cancellation. Check export privacy and duplicate UID behaviour against actual Outlook data.
2. Build an Outlook source mapping and dedicated owner-authorized upsert endpoint (stable source key, destination binding, revision/fingerprint, dry run). Reconcile modified events without duplicates; default to no remote deletion, and never write back to Outlook. Prevent invitation dispatch and automatic disclosure of private meeting details. Keep source identifiers and tokens private. Use a single selected destination initially.
3. Full native calendar/tasks UI, personal/shared permissions, polling or push, Windows notifications, secure DPAPI/Credential Manager session storage, and explicit logout.
4. Opt-in scheduled source sync (interactive user session, not a Windows service running Outlook COM); retry/backoff, sync history, privacy options and visible errors.
5. Signed installer, CI and versioned updates. For new Outlook, investigate Graph/Office.js separately depending on account type; Graph does not replace local PST access.

Microsoft references: [calendar exporter](https://learn.microsoft.com/en-us/office/client-developer/outlook/pia/how-to-save-a-calendar-to-disk), [privacy options](https://learn.microsoft.com/en-us/office/vba/api/outlook.calendarsharing), [new Outlook extensibility](https://learn.microsoft.com/en-us/office/dev/add-ins/outlook/one-outlook).

No Windows runtime or Outlook test has been executed by this batch.
