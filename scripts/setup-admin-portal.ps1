# Creates apps/admin/.env.local for local runs from its .env.example, with the client secret copied from
# infrastructure/docker/.env (KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET). Prints names only, never values.
# An existing file is kept unless -Force is given. The file is ignored by Git.
[CmdletBinding()]
param(
    [string]$EnvPath = (Join-Path $PSScriptRoot '../infrastructure/docker/.env'),
    [string]$PortalPath = (Join-Path $PSScriptRoot '../apps/admin'),
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'EnvFile.psm1') -Force
$target = Join-Path $PortalPath '.env.local'
if ((Test-Path -LiteralPath $target) -and -not $Force) {
    Write-Host 'apps/admin/.env.local exists already and was kept. Run again with -Force to replace it.'
    exit 0
}

$secret = (Read-EnvFile -Path $EnvPath)['KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET']
if ([string]::IsNullOrEmpty($secret) -or $secret -match 'CHANGE_ME') {
    Write-Host 'KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET is not set in infrastructure/docker/.env.'
    exit 1
}
# Next.js expands $NAME, and quotes or '#' have a meaning in its .env files: refuse what would arrive changed.
if ($secret -match '[\s$"''`#\\]') {
    Write-Host 'KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET contains a space, quote, $, # or \. Set ADMIN_OIDC_CLIENT_SECRET in apps/admin/.env.local by hand.'
    exit 1
}

$found = $false
$lines = foreach ($line in Get-Content -LiteralPath (Join-Path $PortalPath '.env.example')) {
    if ($line -like 'ADMIN_OIDC_CLIENT_SECRET=*') { $found = $true; "ADMIN_OIDC_CLIENT_SECRET=$secret" } else { $line }
}
if (-not $found) { throw 'ADMIN_OIDC_CLIENT_SECRET is not in apps/admin/.env.example.' }
Set-Content -LiteralPath $target -Value $lines -Encoding utf8NoBOM
Write-Host 'apps/admin/.env.local written: ADMIN_OIDC_CLIENT_SECRET = KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET.'
