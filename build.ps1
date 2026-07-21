# Baut das ModMenu und kopiert es ins Mods-Verzeichnis des Spiels.
#
#   .\build.ps1                 bauen + installieren
#   .\build.ps1 -NoDeploy       nur bauen
#   .\build.ps1 -GameDir "..."  anderer Spielpfad
#
[CmdletBinding()]
param(
    [string] $GameDir,
    [switch] $NoDeploy
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root 'OFSModMenu\OFSModMenu.csproj'

# --- Spielverzeichnis finden ------------------------------------------------
if (-not $GameDir) {
    $candidates = @(
        'D:\Steam\steamapps\common\Ore Factory Squad',
        'C:\Program Files (x86)\Steam\steamapps\common\Ore Factory Squad',
        'D:\SteamLibrary\steamapps\common\Ore Factory Squad',
        'E:\SteamLibrary\steamapps\common\Ore Factory Squad'
    )
    $GameDir = $candidates | Where-Object { Test-Path (Join-Path $_ 'Ore Factory Squad.exe') } | Select-Object -First 1
}
if (-not $GameDir -or -not (Test-Path $GameDir)) {
    throw "Spielverzeichnis nicht gefunden. Mit -GameDir '<Pfad>' angeben."
}

$il2 = Join-Path $GameDir 'MelonLoader\Il2CppAssemblies'
if (-not (Test-Path $il2)) {
    throw "MelonLoader\Il2CppAssemblies fehlt in '$GameDir'. Das Spiel muss einmal MIT MelonLoader gestartet worden sein - die Referenz-DLLs werden erst dabei erzeugt."
}

# --- .NET-SDK ---------------------------------------------------------------
# Das SDK liegt hier nicht im PATH, sondern im Benutzerprofil.
$dotnet = 'dotnet'
$local = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
if (Test-Path $local) {
    $dotnet = $local
    $env:DOTNET_ROOT = Split-Path -Parent $local
}
$sdks = & $dotnet --list-sdks
if (-not $sdks) { throw "Kein .NET-SDK gefunden. Benoetigt wird SDK 8.0: https://dotnet.microsoft.com/download" }

# --- Bauen ------------------------------------------------------------------
Write-Host "Spiel : $GameDir"
Write-Host "SDK   : $dotnet"
& $dotnet build $proj -c Release -v m --nologo -p:GameDir="$GameDir"
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen." }

$dll = Join-Path $root 'OFSModMenu\bin\Release\OFSModMenu.dll'
if ($NoDeploy) { Write-Host "`nFertig (nicht installiert): $dll"; return }

# --- Installieren -----------------------------------------------------------
if (Get-Process -Name 'Ore Factory Squad' -ErrorAction SilentlyContinue) {
    throw "Das Spiel laeuft und haelt die DLL gesperrt. Erst beenden, dann nochmal."
}

$mods = Join-Path $GameDir 'Mods'
New-Item -ItemType Directory -Force $mods | Out-Null

# Vorgaengerversion hiess anders - wuerde sonst als zweite Mod parallel laden.
$old = Join-Path $mods 'OFSDigMod.dll'
if (Test-Path $old) { Remove-Item $old -Force; Write-Host "Alte OFSDigMod.dll entfernt." }

Copy-Item $dll (Join-Path $mods 'OFSModMenu.dll') -Force
Write-Host "`nInstalliert -> $mods\OFSModMenu.dll"
