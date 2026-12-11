# Fork preview — isolated testing

This is not a production release. The fork workflow builds Windows and Docker previews only for the internal `feature/shared-calendars` pull request in `Dtyhimlad/24seven`. It waits for backend, web and Windows CI; Android is validated separately. The Docker job also starts a fresh SQLite container and smoke-tests login and Outlook upsert. Images are tagged `preview-<12-character build commit>` in `ghcr.io/dtyhimlad/24seven`; no `latest` or upstream Docker Hub release is touched. GitHub package visibility/permissions must be verified by the operator. If GHCR push fails, the tested image archive is uploaded first as a fallback. Artifacts expire after 14 days.

## Windows
Download the Windows preview artifact from the successful Actions run, extract the outer artifact and the contained ZIP, verify its SHA256 with Get-FileHash. Run 24seven.Windows.exe from the extracted directory (self-contained x64). The preview is unsigned. Optional interactive Install-Preview.ps1 installs a stable per-user path and Start menu shortcut; uninstall from the extracted archive after signing out. No installer signing or automatic updater is provided. Updates require closing the app and installing a new verified ZIP. Test with classic Outlook, not new Outlook.

## Unraid (separate container)
Use a different container name, host port, appdata path and reverse-proxy host from production. Never mount the live /data in a preview. Substitute the exact successful workflow image tag, not the placeholder:

```bash
docker pull ghcr.io/dtyhimlad/24seven:preview-REPLACE_WITH_BUILD_SHA
docker run -d --name 24seven-preview \
  -p 127.0.0.1:18082:80 \
  -v /mnt/user/appdata/24seven-preview:/data \
  --restart unless-stopped \
  ghcr.io/dtyhimlad/24seven:preview-REPLACE_WITH_BUILD_SHA
```

If GHCR requires authentication, use a GitHub PAT with read:packages for your own account, or load the checksum-verified TAR.GZ artifact via `docker load -i filename.tar.gz`. The loopback port must be reachable by the HTTPS reverse proxy; if the proxy is another container, configure a private Docker network instead. Do not expose unencrypted credentials over the LAN/internet. Verify /health and register a disposable owner. Add a second account, activate it, test viewer/editor grants and revocation. Test recurrence, invitations, Outlook initial preview, repeated sync, private items, changed appointment, and missing source event. No production SMTP or data in this test initially.

## Rollback and upgrade
Stopping/removing the preview container does not touch production. Retain the separate preview appdata unless explicitly discarding test records. Before any future production upgrade, stop the old container, make a complete consistent backup of its /data directory (database, WAL if present, keys and uploads), verify the backup and record old image digest/config. Restore the entire pre-upgrade backup if rolling back; do not point the old image at an upgraded database. Test a copied backup separately first. No production deployment until explicitly approved.

## Remaining
Real Windows/Outlook runtime testing, Android validation, recurring edit UI, signed Windows installer/updater, validation of automatic restart sync and desktop reminders, server-side conflict handling and end-to-end migration/permission testing.

## Apps included in the Docker image

The fork's preview workflow waits for the same-run Windows artifact; the optional Android APK is included only if Android CI passes and the separate preview signing key exists. Files and a generated version/size/SHA256 manifest are copied into public/downloads before the Docker build, not into /data. The Docker smoke test downloads every packaged app and verifies its SHA256 and size. The account menu and Settings → Download apps show only available packages, directly from the instance; missing packages are explicitly unavailable. Downloads are public static binaries, not account data. The `preview` GHCR tag advances only after the server smoke tests (Android may be absent). The exact `preview-<build SHA>` tags remain for rollback. Never use `preview` for production yet. Updating the container refreshes the available packages without changing appdata; installed desktop/phone clients require a user-initiated installation/update.

Android preview uses a separate application ID (.preview), increasing versionCode, and four repository Actions secrets: PREVIEW_ANDROID_KEYSTORE_BASE64, PREVIEW_ANDROID_KEYSTORE_PASSWORD, PREVIEW_ANDROID_KEY_ALIAS, PREVIEW_ANDROID_KEY_PASSWORD. Keep the same signing key across releases. Do not copy upstream keys or commit the keystore. Until the Android dependency resolution and signing are validated, the download card shows unavailable. No upstream or unsigned APK is substituted.

## Windows visual redesign

Native WPF follows the four existing web/Android theme palettes, exact CSS color roles and custom account accent/highlight. The server profile is read on login and on the regular calendar refresh; the app does not change the user's appearance settings. Portuguese locale and the account's week start and clock preferences are used in the calendar. Month and week show day cells with up to three appointments, matching the original Android MonthView concept; click an event for selection/details or a day to open the day's agenda. The task panel remains available beside the calendar. Categories are loaded through the existing API; inaccessible categories use the accent fallback. The original logo paths are retained as a native DrawingImage. No new backend API or migration is needed. The day view remains an agenda rather than an hourly time-grid. Real Windows visual and classic Outlook integration testing is still needed; CI validates compilation and packaging, not rendering or COM. Portuguese user-facing labels were added, but server and OS errors may still be in English.

## Follow-up localization and desktop contrast

Portuguese labels and help text were extended to settings, account administration, device sessions, email/outbox, calendar subscriptions, repeat descriptions, reminder presets, backup and task groups. Localized date and relative time formatters now explicitly use pt-PT. Recurrence, reminder and task label tests were updated without changing protocol values or stored content. WPF text fields, password fields, date picker text box and calendar popup now use palette foreground/background/selection resources, including the native template parts for calendar navigation and date input. No database changes. Test in all four themes on an actual Windows desktop; CI compilation alone does not establish visual correctness. Technical/server error details and user-entered names can still appear in the original language.

## Android preview and shared calendar follow-up

The existing native Kotlin Android application is retained. The principal screens (calendar, navigation, login, account, profile, task and event editors) use Portuguese labels; additional technical error messages and secondary screens are not fully localized. The signed preview APK requires a persistent, project-owned signing key in the four existing GitHub Actions secrets. Never commit the keystore or passwords. Keep a separate offline backup of the key. An Android update requires the same application ID and signing key. Shared-calendar editor actions now recheck the grant and resource inside a serializable transaction before delegating the existing owner write, including event series and task changes. Existing shared Android and CalDAV access remains read-only. The Web sidebar distinguishes owned and shared calendars. Real device, two-account and revocation tests remain necessary before production.

New accounts now use Portuguese starter calendar/category names. Existing accounts can choose the translation buttons in Settings > Calendars/Categories; no automatic renaming is performed. The Docker smoke test now exercises an activated second account through actual HTTP requests, reader and editor grants, private calendar isolation, denial of cross-calendar movement and revocation before publishing. The smoke test is disposable and never touches an installed server.

The default name is centralized in `DefaultCalendar.Name` and used by calendar listing as well as invitation/sync creation paths. CI covers fresh account creation; existing calendar names remain unchanged unless the account owner chooses to rename them.


## Installers and Android distribution

The Web Aplicações page serves the Inno Setup EXE as the Windows download (the manifest parser still accepts older ZIP bundles). The EXE includes the self-contained runtime, is versioned per Actions run, and has an SHA256 checksum. The build validates install/reinstall/uninstall on a disposable Windows runner; the Docker smoke test checks the actual EXE/APK file headers, size and digest. No database changes. Windows Authenticode signing is not configured.

For Android, run `bash deploy/create-android-signing-key.sh` interactively on the owner-controlled Unraid host (or follow the equivalent keytool command). The script retains an existing PKCS12 key and does not upload it. In GitHub Settings → Secrets and variables → Actions, configure the four documented repository secrets. The Base64 is secret, not encryption; paste it only into the GitHub secret field. The same password is used for the PKCS12 keystore and key, and the alias is 24seven-preview. Back up the key/password securely offline. Re-run all jobs of the latest preview workflow after configuring the secrets. The CI job verifies the APK's actual certificate SHA256 against the keystore certificate, package ID and increasing versionCode before publishing. Without all four secrets, no distributable APK is emitted: if none are configured, an ephemeral CI-only signing test is executed; partially configured secrets fail the job. The temporary APK is never uploaded. Android is the existing native app (Android 14+), and shared calendars remain read-only on Android until editor sync is implemented and validated. Same-key updates can be installed from the server without uninstalling.

CI accepts both old and current apksigner certificate-report formats and checks every reported SHA-256 certificate digest against the keystore. A format mismatch or unexpected certificate still fails publication. Installer PowerShell syntax is checked before packaging.

## Assisted client updates

Windows header and Android Settings now offer a manual version check. They read the configured HTTPS server's public downloads manifest without authentication, reject redirects, cap the response at 64 KiB, and compare the installed build version with the manifest. Android supports choosing a server when multiple native accounts are configured. Only newer releases offer a user-confirmed browser handoff to the server's Applications page. No unattended execution or installation; the operating system still handles the installer. No server migration. Android uses normal trusted HTTPS certificates for updates, even if a pinned self-signed certificate is allowed for synchronization. Shared Android calendars remain read-only pending the offline conflict/permission and hidden reminder/category preservation audit.

Windows day view now has an hourly scrollable timeline (00:00–24:00), separate all-day events, local-time event positioning, overlapping event lanes, category stripes, current-time line and event selection linked to the existing agenda. The week/month grids and write permissions are unchanged. DST days are represented as a wall-clock grid; no time-zone conversion is performed for all-day events. Test on a real Windows desktop, particularly overlaps and short appointments.

## Device compatibility, icon and notifications

Android preview now targets a minimum Android 12 (API 31), retaining the same package identity and signing key. Android 14-only full-screen checks and Android 13 notification permissions are guarded. Android 12 exact alarms use SCHEDULE_EXACT_ALARM (through API 32); inexact fallback remains available. CI checks the actual APK minimum SDK and runs lint. The settings page has a native notification test, notification-channel troubleshooting and alarm/battery status. MIUI/HyperOS may need user-configured background restrictions; no settings are silently changed. Test on a real POCO; Android 11 and older are not supported. The exact model, OS and package installation error are needed if it still fails.

Windows now includes the original logo as an ICO (16–256 px) embedded in the EXE, window, installer and tray. The tray icon is always present while running (Windows can hide it in the overflow area). Reminder polling uses the server's existing per-user due-reminder endpoint, including event recurrence, all-day dates, tasks and snoozes, with overlapping successful polling windows and in-memory deduplication. Windows native tray notifications can be tested from the connection/preferences panel. To receive reminders keep the app running, enable notifications, optionally minimize to tray and start with Windows. Native balloon notifications depend on the OS notification settings, and do not guarantee Action Center retention. Android reminders use existing device alarms and notification channels and work offline for synchronized reminders. Neither client adds implicit reminders to shared calendars; only configured notification-channel reminders are delivered. No database or signing-key change.
