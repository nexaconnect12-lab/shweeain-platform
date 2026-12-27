<#
.SYNOPSIS
Keeps a second copy of the server's encrypted backups on this Windows computer (infrastructure/server/README.md).

.DESCRIPTION
Without -Run it sets everything up, and may be run again:
  1. makes an SSH key for this purpose only (it has no passphrase, because the task runs unattended);
  2. on the server, with your own key: lets that key only list and read finished backups, and makes a backup every
     night at 19:00 UTC (03:00 in Singapore);
  3. copies the backups that are there now;
  4. adds a daily task for this Windows account. A computer that was off or asleep catches up when you sign in again.
With -Run it only copies; the task uses that. When a copy fails, or the newest backup is older than 26 hours, a note
appears on the desktop, and it goes away after the next good copy.

The backups stay encrypted here. The private backup key is not needed and does not belong on this computer.

.EXAMPLE
pwsh ./scripts/backup/windows-second-copy.ps1 -Server ubuntu@203.0.113.10 -AdminKey "$HOME\.ssh\toheain-server" -To D:\toheain-backups
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-z_][a-z0-9_-]*@[A-Za-z0-9.-]+$')][string]$Server,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z]:\\[^''"]+$')][string]$To,
    [string]$AdminKey,
    [ValidatePattern('^\d\d:\d\d$')][string]$At = '09:00',
    [switch]$Run,
    # Prints what would run on the server, and stops.
    [switch]$ShowServerPart
)
$ErrorActionPreference = 'Stop'
$taskName = 'TohEain backup copy'
$key = Join-Path $HOME '.ssh\toheain-backup'
$note = Join-Path ([Environment]::GetFolderPath('Desktop')) 'TohEain backup FAILED.txt'

$bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
if (-not (Test-Path $bash)) { throw 'Git for Windows is needed (its Git Bash).' }

# C:\Users\Some One\x -> '/c/Users/Some One/x', quoted for bash.
function ConvertTo-BashPath([string]$Path) {
    if ($Path.Contains("'")) { throw "The path must not contain an apostrophe: $Path" }
    "'/" + $Path.Substring(0, 1).ToLowerInvariant() + $Path.Substring(2).Replace('\', '/') + "'"
}

function Copy-Backups {
    New-Item -ItemType Directory -Force $To | Out-Null
    $log = Join-Path $To 'copy.log'
    $fetch = ConvertTo-BashPath (Join-Path $PSScriptRoot 'fetch-backups.sh')
    # Without a window there is no standard input, and sha256sum then calls every file damaged.
    $command = "$fetch --from $Server --key $(ConvertTo-BashPath $key) --to $(ConvertTo-BashPath $To) < /dev/null >> $(ConvertTo-BashPath $log) 2>&1"
    & $bash -lc "date >> $(ConvertTo-BashPath $log); $command"
    $ok = $LASTEXITCODE -eq 0
    $last = (Get-Content $log -Tail 4) -join "`r`n"
    if ($ok) {
        if (Test-Path $note) { Remove-Item $note }
    }
    else {
        Set-Content $note "The second copy of the TohEain backups failed on $(Get-Date -Format 'yyyy-MM-dd HH:mm').`r`n`r`n$last`r`n`r`nEverything it said: $log"
    }
    Write-Host $last
    $ok
}

if ($Run) {
    if (Copy-Backups) { exit 0 } else { exit 1 }
}

if (-not (Test-Path $key) -and -not $ShowServerPart) {
    & $bash -lc "mkdir -p ~/.ssh && ssh-keygen -q -t ed25519 -N '' -C toheain-backup -f $(ConvertTo-BashPath $key)"
    if ($LASTEXITCODE -ne 0) { throw 'The SSH key could not be made.' }
}
$public = if (Test-Path "$key.pub") { (Get-Content "$key.pub" -Raw).Trim() } else { 'ssh-ed25519 AAAA toheain-backup' }
if ($public -notmatch '^ssh-ed25519 [A-Za-z0-9+/=]+ toheain-backup$') { throw "Unexpected content in $key.pub" }

$serverPart = @'
set -eu
umask 077
app="$HOME/shweeain-platform"
[ -f "$HOME/backup-public-key.asc" ] || { echo "backup-public-key.asc is not on the server." >&2; exit 1; }
[ -f "$app/scripts/backup/send-backups.sh" ] || { echo "The application is not in $app." >&2; exit 1; }
command -v crontab > /dev/null || { echo "cron is not installed on the server." >&2; exit 1; }
keys="$HOME/.ssh/authorized_keys"
line="restrict,command=\"bash $app/scripts/backup/send-backups.sh $HOME/backups\" PUBLIC"
grep -qxF -- "$line" "$keys" || printf '\n%s\n' "$line" >> "$keys"
job="0 19 * * * cd $app/infrastructure/server && bash backup.sh $HOME/backups $HOME/backup-public-key.asc >> $HOME/backup.log 2>&1"
others="$(crontab -l 2> /dev/null | grep -vF 'infrastructure/server && bash backup.sh ' || true)"
printf '%s\n%s\n' "$others" "$job" | sed '/^$/d' | crontab -
echo "The server makes a backup every night at 19:00 (server time zone: $(date +%Z))."
'@.Replace('PUBLIC', $public).Replace("`r", '')
if ($ShowServerPart) { return $serverPart }

if (-not $AdminKey -or -not (Test-Path $AdminKey)) { throw '-AdminKey must be the key file you sign in to the server with.' }
Write-Host '1/3 Setting up the server. It asks for the passphrase of your own SSH key.'
$encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($serverPart))
& ssh -i $AdminKey $Server "echo $encoded | base64 -d | bash"
if ($LASTEXITCODE -ne 0) { throw 'The server could not be set up.' }

Write-Host '2/3 Copying the backups that are there now.'
if (-not (Copy-Backups)) { throw "The copy failed; see $To\copy.log" }

Write-Host "3/3 Adding the daily task at $At."
$arguments = "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Run -Server $Server -To `"$To`""
Register-ScheduledTask -TaskName $taskName -Force `
    -Action (New-ScheduledTaskAction -Execute 'conhost.exe' -Argument $arguments) `
    -Trigger (New-ScheduledTaskTrigger -Daily -At $At) `
    -Settings (New-ScheduledTaskSettingsSet -StartWhenAvailable -RunOnlyIfNetworkAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 2)) `
    -Description 'Copies the encrypted TohEain backups from the server to this computer.' | Out-Null
Write-Host "Done. The copies are in $To"
