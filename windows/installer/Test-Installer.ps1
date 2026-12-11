param([Parameter(Mandatory=$true)][string]$Installer)
$ErrorActionPreference = 'Stop'
$installerPath = (Resolve-Path $Installer).Path
$target = Join-Path $env:RUNNER_TEMP ('24seven-installer-test-' + [Guid]::NewGuid().ToString('N'))
$log = Join-Path $env:RUNNER_TEMP '24seven-install.log'
$state = Join-Path $env:LOCALAPPDATA '24seven'
$sentinel = Join-Path $state ('ci-preserve-' + [Guid]::NewGuid().ToString('N') + '.txt')
New-Item -ItemType Directory -Force $state | Out-Null
Set-Content -LiteralPath $sentinel 'installer must preserve user data'
function Install-Test {
    $result = Start-Process -FilePath $installerPath -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-', ('/DIR="' + $target + '"'), ('/LOG="' + $log + '"'), '/TASKS=""') -Wait -PassThru
    if ($result.ExitCode -ne 0) { if (Test-Path $log) { Get-Content $log -Tail 80 }; throw "Installer exit code $($result.ExitCode)" }
    if (-not (Test-Path (Join-Path $target '24seven.Windows.exe'))) { throw 'Installed executable missing.' }
    if (-not (Test-Path (Join-Path $target '24seven.Windows.dll'))) { throw 'Published assembly missing.' }
    if (-not (Test-Path $sentinel)) { throw 'Installer removed user data.' }
}
try {
    Install-Test
    Install-Test
    $uninstaller = Get-ChildItem -LiteralPath $target -Filter 'unins*.exe' | Select-Object -First 1
    if (-not $uninstaller) { throw 'Uninstaller missing.' }
    $result = Start-Process -FilePath $uninstaller.FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Uninstaller exit code $($result.ExitCode)" }
    if (Test-Path (Join-Path $target '24seven.Windows.exe')) { throw 'Uninstaller left the executable.' }
    if (-not (Test-Path $sentinel)) { throw 'Uninstaller removed user data.' }
    Write-Host 'Inno Setup install, in-place reinstall, uninstall and user-data preservation passed.'
} finally {
    Remove-Item -LiteralPath $sentinel -Force -ErrorAction SilentlyContinue
    if (Test-Path $target) { Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue }
}
