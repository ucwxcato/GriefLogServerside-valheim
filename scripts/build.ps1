# Builds the mod and deploys it to the Gale test profile.
# -Servers also uploads it to the Hetzner test servers.
param([switch]$Servers)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not (Test-Path (Join-Path $root 'lib\assembly_valheim.dll'))) { throw 'lib/ is empty. Run scripts\setup-references.ps1 first.' }
dotnet build (Join-Path $root 'src\GriefLogServerside\GriefLogServerside.csproj') --configuration Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed. Nothing was deployed.' }
& (Join-Path $PSScriptRoot 'deploy.ps1') -DllPath (Join-Path $root 'src\GriefLogServerside\bin\Release\GriefLogServerside.dll') -Servers:$Servers
