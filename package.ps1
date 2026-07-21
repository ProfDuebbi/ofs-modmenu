# Schnuert das Weitergabe-Paket: DLL + Anleitung als ZIP unter dist\.
#
#   .\package.ps1
#
[CmdletBinding()]
param([string] $GameDir)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# Immer frisch bauen, damit die DLL im ZIP zum Quellcode passt.
& (Join-Path $root 'build.ps1') -NoDeploy @PSBoundParameters
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen." }

$dll = Join-Path $root 'OFSModMenu\bin\Release\OFSModMenu.dll'

# Version aus dem MelonInfo-Attribut lesen, damit sie nur an einer Stelle steht.
$src = Get-Content (Join-Path $root 'OFSModMenu\Mod.cs') -Raw
if ($src -notmatch 'MelonInfo\(.*?"OFS ModMenu",\s*"([0-9.]+)"') { throw "Version in Mod.cs nicht gefunden." }
$version = $Matches[1]

$stage = Join-Path $root "dist\OFSModMenu-v$version"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

Copy-Item $dll $stage
Copy-Item (Join-Path $root 'LIESMICH.txt') $stage

$zip = Join-Path $root "dist\OFSModMenu-v$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path "$stage\*" -DestinationPath $zip

Write-Host "`nPaket fertig: $zip"
Get-ChildItem $stage | Select-Object Name, Length
