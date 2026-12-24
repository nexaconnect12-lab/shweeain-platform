# Checks infrastructure/docker/.env before "docker compose up": every placeholder replaced, no value reused.
# Prints variable names only, never values. Exit 1 on any problem.
[CmdletBinding()]
param([string]$Path = (Join-Path $PSScriptRoot '../infrastructure/docker/.env'))

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'EnvFile.psm1') -Force
if (-not (Test-Path -LiteralPath $Path)) {
    Write-Error "No .env at $Path. Copy .env.example to .env and set every CHANGE_ME."
    exit 1
}

$secrets = @{}
$all = Read-EnvFile -Path $Path
foreach ($name in $all.Keys | Where-Object { $_ -like '*PASSWORD*' -or $_ -like '*SECRET*' }) { $secrets[$name] = $all[$name] }

$problems = @()
# Every variable of .env.example must exist in .env (a new one, such as a client secret, is easy to miss).
$example = Join-Path (Split-Path -Parent $Path) '.env.example'
if (Test-Path -LiteralPath $example) {
    foreach ($name in (Read-EnvFile -Path $example).Keys | Where-Object { -not $all.Contains($_) } | Sort-Object) { $problems += "$name is missing (it is in .env.example)" }
}
foreach ($name in $secrets.Keys | Sort-Object) {
    $value = $secrets[$name]
    if ($value -eq '' -or $value -match 'CHANGE_ME') { $problems += "$name is not set (still a placeholder or empty)" }
    elseif ($value.Length -lt 12) { $problems += "$name is shorter than 12 characters" }
}
$secrets.GetEnumerator() | Where-Object { $_.Value -and $_.Value -notmatch 'CHANGE_ME' } |
    Group-Object Value | Where-Object Count -gt 1 |
    ForEach-Object { $problems += "Same password used for: $(($_.Group.Name | Sort-Object) -join ', ')" }

if ($problems) { $problems | ForEach-Object { Write-Host "  - $_" }; Write-Host ".env check failed."; exit 1 }
Write-Host ".env check passed ($($secrets.Count) passwords and secrets)."
