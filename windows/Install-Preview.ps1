# Run interactively from the extracted, checksum-verified preview folder.
# Installs only for the current Windows user; no elevation or execution-policy change.
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$target = Join-Path $env:LOCALAPPDATA 'Programs\24seven-preview'
$exe = Join-Path $target '24seven.Windows.exe'
if (-not (Test-Path (Join-Path $source '24seven.Windows.exe'))) { throw 'Extract the complete preview ZIP first.' }
if (Get-Process -Name '24seven.Windows' -ErrorAction SilentlyContinue) { throw 'Exit 24seven before installing or updating.' }
if ([IO.Path]::GetFullPath($source).TrimEnd('\') -eq [IO.Path]::GetFullPath($target).TrimEnd('\')) { throw 'Run this script from the extracted ZIP, not the install folder.' }
if ((Read-Host "Install unsigned preview to $target? Type YES") -cne 'YES') { return }
$parent = Split-Path $target
New-Item -ItemType Directory -Force $parent | Out-Null
$stage = Join-Path $parent ('24seven-preview-stage-' + [Guid]::NewGuid().ToString('N'))
$backup = Join-Path $parent ('24seven-preview-backup-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
try {
    Copy-Item -Path (Join-Path $source '*') -Destination $stage -Recurse -Force
    if (-not (Test-Path (Join-Path $stage '24seven.Windows.exe'))) { throw 'Staged executable missing.' }
    if (Test-Path $target) { Move-Item -LiteralPath $target -Destination $backup }
    try { Move-Item -LiteralPath $stage -Destination $target }
    catch {
        if ((Test-Path $backup) -and -not (Test-Path $target)) { Move-Item -LiteralPath $backup -Destination $target }
        throw
    }
    $programs = [Environment]::GetFolderPath('Programs')
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $programs '24seven Preview.lnk'))
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $target
    $shortcut.Save()
    if (Test-Path $backup) { Write-Host "Previous application files retained at $backup for manual rollback." }
    Write-Host "Installed $exe. Saved session data is unchanged."
} finally {
    if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
