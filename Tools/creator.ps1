# The Character Creator's launcher (2026-12-03; ported from MokkiWeekend Tools/creator.ps1; plan in Docs/CREATOR_PORT.md).
#   Character Creator.cmd                                    open the Creator on the founder's body (body/founder_body)
#   powershell -ExecutionPolicy Bypass -File Tools/creator.ps1 -Profile body/<name>   ... on another profile
#   powershell -ExecutionPolicy Bypass -File Tools/creator.ps1 -Build                 build the player first (the Unity Editor closed)
#   ... -Mute                                                 no sound (agent runs)
#   ... -Check <dir> [-Post]   the agent's scripted check (CreatorCheck.cs) in a muted window that never takes focus;
#                              -Post also saves a dab, rigs with it, removes it and runs Post to game (a few minutes)
# The Creator is a mode of the game's player (-slaCreator). It runs from its own copy, Build/CharacterCreator, refreshed
# from Build/SeaLevelAgreement when that is newer and no Creator is open: "Post to game" can rebuild the game while the
# Creator stays open. The game's saved window size (Unity's "Screenmanager *" values in the registry, shared by every
# player of this game) is put back when the Creator closes. Never uploads, never touches Steam.
param(
  [string]$Profile = 'body/founder_body',
  [switch]$Build,
  [switch]$Mute,
  [int]$Width = 1920,
  [int]$Height = 1080,
  [int]$RestoreAfter = 0,
  [string]$Snapshot = '',
  [string]$Check = '',
  [switch]$Post
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$key = 'HKCU:\Software\NewUnityPatch\Sea Level Agreement'

function Get-WindowPrefs {
  if (!(Test-Path $key)) { return $null }
  $k = Get-Item $key; $o = @{}
  foreach ($n in $k.GetValueNames()) { if ($n -like 'Screenmanager*') { $o[$n] = @($k.GetValue($n, $null, 'DoNotExpandEnvironmentNames'), $k.GetValueKind($n).ToString()) } }
  return $o
}
function Set-WindowPrefs($snap) {
  if (!(Test-Path $key)) { return }
  $k = Get-Item $key
  foreach ($n in $k.GetValueNames()) { if ($n -like 'Screenmanager*' -and ($null -eq $snap -or !$snap.ContainsKey($n))) { Remove-ItemProperty -Path $key -Name $n } }
  if ($snap) { foreach ($n in $snap.Keys) { New-ItemProperty -Path $key -Name $n -Value $snap[$n][0] -PropertyType $snap[$n][1] -Force | Out-Null } }
}

if ($RestoreAfter -gt 0) {
  # the hidden watcher: wait for the Creator to close (Unity writes its window values on exit), then put the game's back
  try { Wait-Process -Id $RestoreAfter -ErrorAction SilentlyContinue } catch {}
  Start-Sleep -Milliseconds 700
  if ($Snapshot -and (Test-Path $Snapshot)) { Set-WindowPrefs (Import-Clixml $Snapshot); Remove-Item $Snapshot -Force }
  exit 0
}

$src = Join-Path $root 'Build\SeaLevelAgreement'
if ($Build) {
  $lock = Join-Path $root 'Temp\UnityLockfile'
  if (Test-Path $lock) {
    # a lock with no Unity Editor running and no process holding it is left over from a build that stopped on an error
    $editor = Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^unity\.exe$' -and $_.CommandLine -notmatch ' serve' }
    $held = $true; try { $s = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None'); $s.Close(); $held = $false } catch {}
    if (!$editor -and !$held) { Remove-Item $lock -Force; Write-Output 'A stale Unity lock (no Editor running) was removed.' }
    else { throw 'Close the Unity Editor first: the project is open in it.' }
  }
  $game = Get-CimInstance Win32_Process -Filter "Name='SeaLevelAgreement.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($src, [StringComparison]::OrdinalIgnoreCase) }
  if ($game) { throw 'Close the game first: a player from Build/SeaLevelAgreement is running.' }
  $bash = 'C:\Program Files\Git\bin\bash.exe'
  & $bash -c "cd '$($root -replace '\\','/')' && bash Tools/sla.sh build"
  if ($LASTEXITCODE -ne 0) { throw 'The player build failed (Logs/build.log): nothing opened.' }
}
if (!(Test-Path (Join-Path $src 'SeaLevelAgreement.exe'))) { throw 'No player yet: run Tools/creator.ps1 -Build (the Unity Editor must be closed).' }

$own = Join-Path $root 'Build\CharacterCreator'; $exe = Join-Path $own 'SeaLevelAgreement.exe'
$running = Get-CimInstance Win32_Process -Filter "Name='SeaLevelAgreement.exe'" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($own, [StringComparison]::OrdinalIgnoreCase) }
$gm = 'SeaLevelAgreement_Data\globalgamemanagers'
$stale = !(Test-Path $exe) -or ((Get-Item (Join-Path $src $gm)).LastWriteTime -gt (Get-Item (Join-Path $own $gm) -ErrorAction SilentlyContinue).LastWriteTime)
if ($stale -and !$running) { robocopy $src $own /MIR /NFL /NDL /NJH /NJS /NP | Out-Null; if ($LASTEXITCODE -ge 8) { throw "Could not copy the player to $own" } }
elseif ($stale) { Write-Output 'WARNING: a Creator is open and keeps the OLDER player copy: close it and run this again for the new build.' }
if ($running) { Write-Output 'A Creator is already open.'; exit 0 }

if ($Check) {
  # through run_visible.py: shown without activation, the game's window values put back after; exits with the check's code
  New-Item -ItemType Directory -Force $Check | Out-Null
  $ca = @('-slaCreator', $Profile, '-slaRoot', $root, '-slaCreatorCheck', $Check, '-slaMute', '-slaTimeout', '1800',
          '-screen-fullscreen', '0', '-screen-width', $Width, '-screen-height', $Height, '-logFile', (Join-Path $Check 'player.log'))
  if ($Post) { $ca += '-slaCreatorCheckPost' }
  & py -3.11 (Join-Path $root 'Tools\run_visible.py') --slot 0 --keep-window-prefs -- $exe @ca
  exit $LASTEXITCODE
}

New-Item -ItemType Directory -Force (Join-Path $root 'Logs') | Out-Null
$snapFile = Join-Path $env:TEMP ('sla-creator-window-' + [guid]::NewGuid().ToString('N') + '.xml')
Get-WindowPrefs | Export-Clixml $snapFile
$a = @('-slaCreator', $Profile, '-slaRoot', "`"$root`"", '-screen-fullscreen', '0', '-screen-width', $Width, '-screen-height', $Height, '-logFile', "`"$(Join-Path $root 'Logs\creator.log')`"")
if ($Mute) { $a += '-slaMute' }
$p = Start-Process $exe -ArgumentList $a -WorkingDirectory $own -PassThru
Start-Process powershell -WindowStyle Hidden -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-RestoreAfter', $p.Id, '-Snapshot', "`"$snapFile`"") | Out-Null
Write-Output "Character Creator open on $Profile (log: Logs/creator.log)"
