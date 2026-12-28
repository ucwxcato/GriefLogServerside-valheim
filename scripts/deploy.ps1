# Deploys the DLL to the Gale profile, and with -Servers to test1 and test2. Checks each hash.
# Never restarts anything. A new DLL loads when the game or server restarts.
param(
    [Parameter(Mandatory = $true)][string]$DllPath,
    [string]$GaleProfile = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\GriefLogServerside",
    [switch]$Servers
)
$ErrorActionPreference = 'Stop'
$mod = 'GriefLogServerside'
# deploy.local.ps1 is git-ignored and sets the server login: $sshHost = 'user@host'
$localSettings = Join-Path $PSScriptRoot 'deploy.local.ps1'
if (Test-Path -LiteralPath $localSettings) { . $localSettings }
if ($Servers -and -not $sshHost) { throw "-Servers needs $localSettings with `$sshHost = 'user@host'" }
$serverIds = [ordered]@{ test1 = 'rdjrovj2dd3t'; test2 = 'jeiqn9rhh8i5' }
$hash = (Get-FileHash $DllPath -Algorithm SHA256).Hash.ToLower()
$failed = @()

$plugins = Join-Path $GaleProfile 'BepInEx\plugins'
if (-not (Test-Path -LiteralPath $GaleProfile)) {
    Write-Warning "NOT deployed: no Gale profile at $GaleProfile. Create it in Gale, install BepInExPack, then build again."
    $failed += 'Gale'
} elseif (Get-Process -Name 'valheim' -ErrorAction SilentlyContinue) {
    Write-Warning 'NOT deployed: Valheim is running. Close it, then build again.'
    $failed += 'Gale'
} else {
    try {
        $dir = Join-Path $plugins $mod
        New-Item -ItemType Directory -Force $dir | Out-Null
        $dest = Join-Path $dir "$mod.dll"
        Copy-Item -LiteralPath $DllPath -Destination $dest -Force
        if ((Get-FileHash $dest -Algorithm SHA256).Hash.ToLower() -ne $hash) { throw 'Hash mismatch' }
        Write-Host "OK   Gale profile: $dest"
        if (-not (Test-Path -LiteralPath (Join-Path $GaleProfile 'BepInEx\core\BepInEx.dll'))) {
            Write-Warning 'The Gale profile has no BepInEx yet, so the mod will not load. Install BepInExPack in that profile.'
        }
    } catch { Write-Warning "FAIL Gale profile (is Valheim running?): $_"; $failed += 'Gale' }
}

if ($Servers) {
    foreach ($name in $serverIds.Keys) {
        try {
            # Upload to a temporary name and rename, so a running server's DLL is not overwritten in place.
            $dir = "/srv/catopanel/servers/$($serverIds[$name])/game/BepInEx/plugins/$mod"
            ssh -o BatchMode=yes -o ConnectTimeout=15 $sshHost "install -d -o catopanel -g valheim -m 2770 $dir"
            if ($LASTEXITCODE -ne 0) { throw 'Could not create the plugin folder' }
            scp -q -o BatchMode=yes -o ConnectTimeout=15 $DllPath "${sshHost}:$dir/$mod.dll.new"
            if ($LASTEXITCODE -ne 0) { throw 'Upload failed' }
            $remote = ssh -o BatchMode=yes -o ConnectTimeout=15 $sshHost "cd $dir && chown catopanel:valheim $mod.dll.new && chmod 660 $mod.dll.new && mv -f $mod.dll.new $mod.dll && sha256sum $mod.dll"
            if ($LASTEXITCODE -ne 0 -or -not "$remote".StartsWith($hash)) { throw 'Hash mismatch' }
            Write-Host "OK   $name"
        } catch { Write-Warning "FAIL ${name}: $_"; $failed += $name }
    }
}
if ($failed.Count -gt 0) { Write-Warning "Build is fine, but NOT deployed to: $($failed -join ', ')" }
