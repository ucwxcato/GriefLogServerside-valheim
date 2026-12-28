# Copies reference DLLs into lib/ (never committed). Run once, and again after game updates.
# Game DLLs come from the Valheim client. BepInEx comes from the mod's Gale profile,
# or from the local dedicated server if the profile doesn't exist yet.
param(
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ServerPath = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim dedicated server',
    [string]$GaleProfile = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\GriefLogServerside"
)
$ErrorActionPreference = 'Stop'
$lib = Join-Path (Split-Path $PSScriptRoot -Parent) 'lib'
$managed = Join-Path $GamePath 'valheim_Data\Managed'
$core = Join-Path $GaleProfile 'BepInEx\core'
if (-not (Test-Path -LiteralPath $core)) { $core = Join-Path $ServerPath 'BepInEx\core' }

$files = @("$core\0Harmony.dll", "$core\BepInEx.dll")
$files += 'UnityEngine', 'UnityEngine.CoreModule', 'UnityEngine.IMGUIModule', 'UnityEngine.TextRenderingModule', 'assembly_valheim', 'assembly_utils', 'assembly_guiutils' |
    ForEach-Object { "$managed\$_.dll" }
$jotunn = Join-Path $GaleProfile 'BepInEx\plugins\ValheimModding-Jotunn\Jotunn.dll'
if (Test-Path -LiteralPath $jotunn) { $files += $jotunn }

$missing = @($files | Where-Object { -not (Test-Path -LiteralPath $_) })
if ($missing.Count -gt 0) { throw "Missing reference DLLs:`n$($missing -join "`n")" }
New-Item -ItemType Directory -Force $lib | Out-Null
$files | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $lib -Force }
Write-Host "Copied $($files.Count) reference DLLs to $lib (BepInEx from $core)"
