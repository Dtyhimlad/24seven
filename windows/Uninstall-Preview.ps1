# Run from the extracted ZIP, not from the installed folder.
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\24seven-preview'
if (Get-Process -Name '24seven.Windows' -ErrorAction SilentlyContinue) { throw 'Sign out and exit 24seven first.' }
if ((Read-Host "Remove installed preview and its saved local session? Type YES") -cne 'YES') { return }
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$value = Get-ItemPropertyValue -Path $run -Name '24seven.Windows' -ErrorAction SilentlyContinue
if ($value -eq ('"' + (Join-Path $target '24seven.Windows.exe') + '"')) {
    Remove-ItemProperty -Path $run -Name '24seven.Windows' -ErrorAction Stop
}
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) '24seven Preview.lnk'
if (Test-Path $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
$state = Join-Path $env:LOCALAPPDATA '24seven\desktop-state.dat'
if (Test-Path $state) { Remove-Item -LiteralPath $state -Force }
if (Test-Path $target) { Remove-Item -LiteralPath $target -Recurse -Force }
Write-Host 'Preview removed. Server data and previous application backups are unchanged.'
