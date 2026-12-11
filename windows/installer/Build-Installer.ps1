param(
    [Parameter(Mandatory=$true)][string]$Version,
    [Parameter(Mandatory=$true)][string]$Commit,
    [string]$PublishDirectory = (Join-Path $PSScriptRoot '..\..\publish-windows'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\dist')
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$' -or $Commit -notmatch '^[a-f0-9]{12}$') { throw 'Invalid installer version or commit.' }
$publish = (Resolve-Path $PublishDirectory).Path
if (-not (Test-Path (Join-Path $publish '24seven.Windows.exe'))) { throw 'Publish Windows first.' }
$output = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $iscc = @(
        (Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) { throw 'Inno Setup compiler (ISCC.exe) not found.' }
# Some runner installations omit optional language files. Use the reviewed upstream
# Portuguese (Portugal) translation pinned to an immutable source revision.
$language = Join-Path (Split-Path $iscc) 'Languages\Portuguese.isl'
$tempLanguage = $null
try {
    if (-not (Test-Path $language)) {
        $tempLanguage = Join-Path ([IO.Path]::GetTempPath()) ('24seven-pt-' + [Guid]::NewGuid().ToString('N') + '.isl')
        $uri = 'https://raw.githubusercontent.com/jrsoftware/issrc/59bfeb8c97550528013601be451f654665ad2fc8/Files/Languages/Portuguese.isl'
        Invoke-WebRequest -Uri $uri -OutFile $tempLanguage -ErrorAction Stop
        $language = $tempLanguage
    }
    if ((Get-Content -LiteralPath $language -Raw) -notmatch '(?m)^LanguageID=\$0816\s*
$filename = "24seven-windows-x64-$Commit.exe"
$installer = Join-Path $output $filename
if (-not (Test-Path $installer)) { throw 'Installer missing.' }
$hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $filename" | Set-Content "$installer.sha256" -Encoding ascii
$Version | Set-Content (Join-Path $output 'version.txt') -Encoding ascii
) { throw 'Expected Portuguese (Portugal) language.' }
    & $iscc "/DBuildVersion=$Version" "/DBuildCommit=$Commit" "/DPublishDir=$publish" "/DDistDir=$output" "/DLanguageFile=$language" (Join-Path $PSScriptRoot '24seven.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
} finally {
    if ($tempLanguage) { Remove-Item -LiteralPath $tempLanguage -Force -ErrorAction SilentlyContinue }
}
$filename = "24seven-windows-x64-$Commit.exe"
$installer = Join-Path $output $filename
if (-not (Test-Path $installer)) { throw 'Installer missing.' }
$hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $filename" | Set-Content "$installer.sha256" -Encoding ascii
$Version | Set-Content (Join-Path $output 'version.txt') -Encoding ascii
