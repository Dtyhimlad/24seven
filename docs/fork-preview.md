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
