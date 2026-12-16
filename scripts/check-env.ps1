# Checks infrastructure/docker/.env before "docker compose up": every placeholder replaced, no value reused.
# Prints variable names only, never values. Exit 1 on any problem.
[CmdletBinding()]
param([string]$Path = (Join-Path $PSScriptRoot '../infrastructure/docker/.env'))

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Path)) {
    Write-Error "No .env at $Path. Copy .env.example to .env and set every CHANGE_ME."
    exit 1
}

$secrets = @{}
foreach ($line in Get-Content -LiteralPath $Path) {
    if ($line -match '^\s*([A-Z0-9_]+)\s*=\s*(.*?)\s*(#.*)?$' -and $Matches[1] -like '*PASSWORD*') {
        $secrets[$Matches[1]] = $Matches[2]
    }
}

$problems = @()
foreach ($name in $secrets.Keys | Sort-Object) {
    $value = $secrets[$name]
    if ($value -eq '' -or $value -match 'CHANGE_ME') { $problems += "$name is not set (still a placeholder or empty)" }
    elseif ($value.Length -lt 12) { $problems += "$name is shorter than 12 characters" }
}
$secrets.GetEnumerator() | Where-Object { $_.Value -and $_.Value -notmatch 'CHANGE_ME' } |
    Group-Object Value | Where-Object Count -gt 1 |
    ForEach-Object { $problems += "Same password used for: $(($_.Group.Name | Sort-Object) -join ', ')" }

if ($problems) { $problems | ForEach-Object { Write-Host "  - $_" }; Write-Host ".env check failed."; exit 1 }
Write-Host ".env check passed ($($secrets.Count) passwords)."
