# Compares the services' user-secrets with infrastructure/docker/.env and reports match / mismatch per key.
# With -Fix, copies the values from .env into user-secrets (no copy and paste, no shell quoting problems).
# Prints key names only, never values.
[CmdletBinding()]
param(
    [string]$EnvPath = (Join-Path $PSScriptRoot '../infrastructure/docker/.env'),
    [switch]$Fix
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'EnvFile.psm1') -Force
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$envValues = Read-EnvFile -Path $EnvPath

$expected = @(
    @{ Project = 'src/Services/Core/ShweEain.Core.Api';     Key = 'Postgres:Password'; EnvName = 'POSTGRES_CORE_PASSWORD' }
    @{ Project = 'src/Services/Core/ShweEain.Core.Api';     Key = 'RabbitMq:Password'; EnvName = 'RABBITMQ_CORE_PASSWORD' }
    @{ Project = 'src/Services/Core/ShweEain.Core.Api';     Key = 'KeycloakAdmin:ClientSecret'; EnvName = 'KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET' }
    # Photo storage (SeaweedFS, profile "storage"; the variable name is from MinIO, K-13).
    @{ Project = 'src/Services/Core/ShweEain.Core.Api';     Key = 'Media:S3:SecretKey'; EnvName = 'MINIO_ROOT_PASSWORD' }
    # Search.Api connects as the read-only shweeain_search_api (K-35); the indexer keeps the read-write shweeain_search.
    @{ Project = 'src/Services/Search/ShweEain.Search.Api'; Key = 'Postgres:Password'; EnvName = 'POSTGRES_SEARCH_API_PASSWORD' }
    @{ Project = 'src/Services/Search/ShweEain.Search.Api'; Key = 'Redis:Password';    EnvName = 'REDIS_PASSWORD' }
    # Search.Indexer has its own user-secrets store, so Search.Api never holds the broker password.
    @{ Project = 'src/Services/Search/ShweEain.Search.Indexer'; Key = 'Postgres:Password'; EnvName = 'POSTGRES_SEARCH_PASSWORD' }
    @{ Project = 'src/Services/Search/ShweEain.Search.Indexer'; Key = 'RabbitMq:Password'; EnvName = 'RABBITMQ_SEARCH_INDEXER_PASSWORD' }
    @{ Project = 'src/Services/Core/ShweEain.Core.Tools';   Key = 'Postgres:Password'; EnvName = 'POSTGRES_MIGRATOR_PASSWORD' }
    # Photo backup and restore (scripts/backup).
    @{ Project = 'src/Services/Core/ShweEain.Core.Tools';   Key = 'Media:S3:SecretKey'; EnvName = 'MINIO_ROOT_PASSWORD' }
)

function Get-Secrets([string]$project) {
    $secrets = @{}
    foreach ($line in & dotnet user-secrets list --project $project) {
        if ($line -match '^(.+?) = (.*)$') { $secrets[$Matches[1]] = $Matches[2] }
    }
    $secrets
}

$failed = $false
foreach ($group in $expected | Group-Object { $_.Project }) {
    $project = Join-Path $root $group.Name
    $service = Split-Path $group.Name -Leaf
    if ($Fix) {
        foreach ($e in $group.Group) {
            $want = $envValues[$e.EnvName]
            if ([string]::IsNullOrEmpty($want)) { Write-Host "$service $($e.Key): $($e.EnvName) is empty in .env, skipped"; continue }
            # Passed as an argument array, so PowerShell does not expand '$' or strip quotes inside the value.
            & dotnet user-secrets set $e.Key $want --project $project | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "dotnet user-secrets set failed for $service $($e.Key)" }
        }
    }
    $secrets = Get-Secrets $project
    foreach ($e in $group.Group) {
        $actual = $secrets[$e.Key]
        $want = $envValues[$e.EnvName]
        $result =
            if ($null -eq $actual) { 'MISSING' }
            elseif ($actual -match '^<.*>$') { 'still the <placeholder> text' }
            elseif ($actual -ceq $want) { 'matches' }
            elseif ($actual.Trim(" `"'") -ceq $want) { 'MISMATCH (extra quotes or spaces)' }
            elseif ($actual.Length -ne $want.Length) { 'MISMATCH (length differs)' }
            else { 'MISMATCH' }
        if ($result -ne 'matches') { $failed = $true }
        Write-Host ("{0,-24} {1,-18} vs {2,-26} {3}" -f $service, $e.Key, $e.EnvName, $result)
    }
}
if ($failed) { Write-Host "`nRun again with -Fix to copy the values from .env into user-secrets."; exit 1 }
Write-Host "`nAll user-secrets match .env."
