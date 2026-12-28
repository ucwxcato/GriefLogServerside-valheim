# Builds (and deploys, like every build), then creates dist/GriefLogServerside-<version>.zip for Thunderstore.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# 1. Refuse to package leftovers from the template.
$manifest = Get-Content (Join-Path $root 'thunderstore\manifest.json') -Raw | ConvertFrom-Json
foreach ($file in 'README.md', 'CHANGELOG.md', 'thunderstore\manifest.json') {
    if ((Get-Content (Join-Path $root $file) -Raw) -cmatch 'TODO') { throw "$file still has a TODO in it." }
}
if ($manifest.description.Length -gt 250) { throw "The manifest description is $($manifest.description.Length) characters. Thunderstore allows 250." }
$iconPath = Join-Path $root 'thunderstore\icon.png'
if ((Get-FileHash $iconPath -Algorithm SHA256).Hash -eq 'A91E88B1C770512D19B250269ADBD60A1D316CEBAADA82C952A4B2DD7D312085') { throw 'thunderstore\icon.png is still the template placeholder.' }
Add-Type -AssemblyName System.Drawing
$icon = [System.Drawing.Image]::FromFile($iconPath)
$size = "$($icon.Width)x$($icon.Height)"; $icon.Dispose()
if ($size -ne '256x256') { throw "icon.png must be 256x256, not $size" }

# 2. Build, then check that all three version numbers match.
& (Join-Path $PSScriptRoot 'build.ps1')
$dll = Join-Path $root 'src\GriefLogServerside\bin\Release\GriefLogServerside.dll'
$version = $manifest.version_number
$source = Get-Content (Join-Path $root 'src\GriefLogServerside\Plugin.cs') -Raw
$built = (Get-Item $dll).VersionInfo.FileVersion
if ($source -notmatch "PluginVersion = `"$([regex]::Escape($version))`"" -or $built -ne "$version.0") {
    throw "Versions differ: manifest $version, DLL $built. Check Directory.Build.props, Plugin.cs and manifest.json."
}

# 3. Zip and check the contents.
$files = @($dll) + ('README.md', 'CHANGELOG.md', 'thunderstore\manifest.json', 'thunderstore\icon.png' | ForEach-Object { Join-Path $root $_ })
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$zip = Join-Path $dist "GriefLogServerside-$version.zip"
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Write-Host "Packaged $zip"
