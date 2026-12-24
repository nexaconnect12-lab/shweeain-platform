#Requires -Version 7
<#
.SYNOPSIS
  Search benchmark (SEARCH_PERFORMANCE_PLAN.md §4): a dedicated PostGIS container, a seeded synthetic dataset,
  Search.Api in Release, and k6 in Docker at the planned query mix.

.DESCRIPTION
  Everything runs locally and is separate from the development stack: its own container (shweeain-bench-postgres,
  127.0.0.1:<PgPort>) with fresh random passwords that live only in this process. Nothing is downloaded: the PostGIS
  and k6 images must already be present (docker pull them first if they are missing).
  Results go to <OutDir>: summary-export.json and summary.json (k6, cached run), summary-export-uncached.json (with
  -UncachedRun), explain.log (auto_explain plans; one fixed query per shape, marked by the "EXPLAIN <shape> <time>"
  lines in explain-markers.log), environment.txt.
  The environment variables it sets (connection and passwords) are restored when it ends, also on failure.

.EXAMPLE
  pwsh ./scripts/bench/run-search-bench.ps1 -UncachedRun          # 100k listings, 50 searches/s, 1 min warm-up + 10 min
  pwsh ./scripts/bench/run-search-bench.ps1 -Listings 10000 -Duration 2m -Warmup 30s   # reduced (CI-sized) run
#>
param(
    [int] $Listings = 100000,
    [int] $Seed = 20261217,
    [int] $Rate = 50,
    [string] $Warmup = '1m',
    [string] $Duration = '10m',
    [int] $PgPort = 55442,
    [int] $ApiPort = 5199,
    [string] $OutDir = (Join-Path ([IO.Path]::GetTempPath()) 'shweeain-bench'),
    # Also run the load test with the count, location and station caches off (database path only).
    [switch] $UncachedRun,
    # Remove an existing shweeain-bench-postgres container (benchmark data only) instead of stopping.
    [switch] $ReplaceContainer,
    [switch] $RemoveContainer
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
$container = 'shweeain-bench-postgres'
$postgisImage = 'postgis/postgis:17-3.5@sha256:01a6a70e41e6c4467c8f55f6063555ed72db2d6662cd0d571040d42eadaeb6f6'
$k6Image = 'grafana/k6@sha256:3d8e5c7f1d53ec59408c2ffbd9943602a0985ffcbd4a2430ec00f3ffca89796e'
New-Item -ItemType Directory -Force $OutDir | Out-Null

# Every environment variable this script sets, with its value before, restored in the finally block at the end.
$touched = 'POSTGRES_PASSWORD', 'SHWEEAIN_MIGRATOR_PASSWORD', 'SHWEEAIN_CORE_PASSWORD', 'SHWEEAIN_SEARCH_PASSWORD', 'SHWEEAIN_SEARCH_API_PASSWORD', 'KEYCLOAK_DB_PASSWORD',
    'Postgres__Host', 'Postgres__Port', 'Postgres__Database', 'Postgres__Username', 'Postgres__Password', 'Postgres__SessionRole',
    'Logging__LogLevel__Default', 'Logging__LogLevel__Microsoft.AspNetCore', 'Search__CountCacheSeconds', 'Search__Location__StationSuggestionCacheSeconds',
    'ASPNETCORE_ENVIRONMENT', 'ASPNETCORE_URLS', 'Redis__Host', 'Redis__Port', 'Redis__Password',
    'Search__SearchRequestsPerMinute', 'Search__CountRequestsPerMinute', 'OTEL_SDK_DISABLED'
$saved = @{}
foreach ($name in $touched) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
$api = $null
try {

foreach ($image in @($postgisImage, $k6Image)) {
    docker image inspect $image *> $null
    if ($LASTEXITCODE -ne 0) { throw "Image $image is not present locally; pull it first (this script downloads nothing)." }
}

function New-Secret { [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)).ToLowerInvariant() }

function Invoke-Psql([string] $sql) {
    docker exec $container psql -v ON_ERROR_STOP=1 -U bench_admin -d shweeain -qAt -c $sql
    if ($LASTEXITCODE -ne 0) { throw "psql failed: $sql" }
}

# Passwords are passed to docker by name only (-e NAME), so they never appear on a command line.
$env:POSTGRES_PASSWORD = New-Secret
$env:SHWEEAIN_MIGRATOR_PASSWORD = New-Secret
$env:SHWEEAIN_CORE_PASSWORD = New-Secret
$env:SHWEEAIN_SEARCH_PASSWORD = New-Secret
$env:SHWEEAIN_SEARCH_API_PASSWORD = New-Secret
$env:KEYCLOAK_DB_PASSWORD = New-Secret

$existing = docker ps -a --filter "name=^/$container$" --format '{{.Names}}'
if ($existing) {
    if (-not $ReplaceContainer) { throw "Container $container exists (a previous run). Pass -ReplaceContainer to remove it (benchmark data only), or remove it yourself." }
    Write-Host "Removing the previous benchmark container $container (benchmark data only)."
    docker rm -f $container | Out-Null
}

Write-Host "Starting $container on 127.0.0.1:$PgPort"
docker run -d --name $container -p "127.0.0.1:${PgPort}:5432" `
    -e POSTGRES_DB=shweeain -e POSTGRES_USER=bench_admin -e POSTGRES_PASSWORD `
    -e SHWEEAIN_MIGRATOR_PASSWORD -e SHWEEAIN_CORE_PASSWORD -e SHWEEAIN_SEARCH_PASSWORD -e SHWEEAIN_SEARCH_API_PASSWORD -e KEYCLOAK_DB_PASSWORD `
    -v "$(Join-Path $root 'infrastructure/database/init'):/docker-entrypoint-initdb.d:ro" `
    --shm-size=1g $postgisImage `
    -c shared_buffers=1GB -c effective_cache_size=3GB -c work_mem=16MB -c maintenance_work_mem=256MB `
    -c random_page_cost=1.1 -c max_connections=200 -c shared_preload_libraries=auto_explain | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'docker run failed' }

$deadline = (Get-Date).AddMinutes(2)
do {
    Start-Sleep -Seconds 2
    docker exec $container pg_isready -h 127.0.0.1 -U bench_admin -d shweeain *> $null
} until ($LASTEXITCODE -eq 0 -or (Get-Date) -gt $deadline)
# The image restarts the server once after the init scripts; wait for the final server.
Start-Sleep -Seconds 3
docker exec $container pg_isready -h 127.0.0.1 -U bench_admin -d shweeain *> $null
if ($LASTEXITCODE -ne 0) { throw 'The benchmark database did not start.' }
Invoke-Psql "ALTER DATABASE shweeain SET shweeain.bench = 'on'"

$common = @{
    'Postgres__Host' = '127.0.0.1'; 'Postgres__Port' = "$PgPort"; 'Postgres__Database' = 'shweeain'
}
function Set-Env([hashtable] $values) { foreach ($k in $values.Keys) { Set-Item "env:$k" $values[$k] } }

Write-Host "Seeding $Listings listings (seed $Seed)"
Set-Env $common
Set-Env @{ 'Logging__LogLevel__Default' = 'Warning'; 'Postgres__Username' = 'shweeain_migrator'; 'Postgres__Password' = $env:SHWEEAIN_MIGRATOR_PASSWORD; 'Postgres__SessionRole' = 'shweeain_owner' }
dotnet run --project (Join-Path $root 'src/Services/Search/ShweEain.Search.Bench') -c Release -- seed --listings $Listings --seed $Seed --out $OutDir
if ($LASTEXITCODE -ne 0) { throw 'Seeding failed.' }
Remove-Item env:Postgres__SessionRole

Write-Host 'Building Search.Api (Release)'
dotnet build (Join-Path $root 'src/Services/Search/ShweEain.Search.Api') -c Release -p:CI=true | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$apiDll = Join-Path $root 'src/Services/Search/ShweEain.Search.Api/bin/Release/net10.0/ShweEain.Search.Api.dll'

function Start-Api([bool] $cached = $true, [string] $label = 'cached') {
    Set-Env $common
    $env:Search__CountCacheSeconds = if ($cached) { '30' } else { '0' } # counts and location resolution
    $env:Search__Location__StationSuggestionCacheSeconds = if ($cached) { '300' } else { '0' }
    Set-Env @{
        'Postgres__Username' = 'shweeain_search_api'; 'Postgres__Password' = $env:SHWEEAIN_SEARCH_API_PASSWORD
        'ASPNETCORE_ENVIRONMENT' = 'Development'; 'ASPNETCORE_URLS' = "http://127.0.0.1:$ApiPort"
        'Redis__Host' = '127.0.0.1'; 'Redis__Port' = '1'; 'Redis__Password' = 'unused'
        'Search__SearchRequestsPerMinute' = '100000'; 'Search__CountRequestsPerMinute' = '100000'
        'Logging__LogLevel__Default' = 'Warning'; 'Logging__LogLevel__Microsoft.AspNetCore' = 'Warning'
        'OTEL_SDK_DISABLED' = 'true'
    }
    $script:api = $null
    $process = Start-Process dotnet -ArgumentList "`"$apiDll`"" -WorkingDirectory (Split-Path $apiDll) -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $OutDir "api-$label.log") -RedirectStandardError (Join-Path $OutDir "api-$label.err.log")
    $deadline = (Get-Date).AddSeconds(60)
    do {
        Start-Sleep -Milliseconds 500
        try { $ok = (Invoke-WebRequest "http://127.0.0.1:$ApiPort/health/live" -TimeoutSec 2).StatusCode -eq 200 } catch { $ok = $false }
    } until ($ok -or (Get-Date) -gt $deadline)
    if (-not $ok) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; throw 'Search.Api did not start; see api.err.log.' }
    $script:api = $process
    return $process
}

function Stop-Api { if ($script:api) { Stop-Process -Id $script:api.Id -Force -ErrorAction SilentlyContinue; $script:api = $null } }

function Invoke-K6([string] $rate, [string] $warmup, [string] $duration, [string] $summary, [string] $mode = 'load') {
    docker run --rm -v "$(Join-Path $root 'tests/performance/search'):/scripts:ro" -v "${OutDir}:/out" `
        -e "BASE_URL=http://host.docker.internal:$ApiPort" -e "RATE=$rate" -e "WARMUP=$warmup" -e "DURATION=$duration" -e "SEED=$Seed" -e "MODE=$mode" `
        $k6Image run --quiet --summary-export "/out/$summary" /scripts/search-load.js | Out-Host
    return $LASTEXITCODE
}

# Environment record (no secrets).
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
$ram = [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)
$docker = docker info --format '{{.NCPU}} CPUs, {{.MemTotal}} bytes, {{.ServerVersion}}'
$k6Version = docker run --rm $k6Image version
$pgSettings = Invoke-Psql "SELECT string_agg(name || '=' || setting || COALESCE(unit, ''), E'\n' ORDER BY name) FROM pg_settings WHERE name IN ('shared_buffers','effective_cache_size','work_mem','random_page_cost','max_connections','server_version','jit','max_parallel_workers_per_gather')"
$sizes = Invoke-Psql "SELECT string_agg(relname || ' ' || pg_size_pretty(pg_total_relation_size(c.oid)), E'\n' ORDER BY pg_total_relation_size(c.oid) DESC) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'search' AND c.relkind = 'r'"
$others = (docker ps --format '{{.Names}}' | Where-Object { $_ -ne $container }) -join ', '
@"
date: $(Get-Date -Format o)
host cpu: $cpu
host ram: $ram GiB
docker: $docker
k6: $k6Version
listings: $Listings, seed: $Seed, rate: $Rate searches/s (+ $Rate counts/s, $($Rate * 3) autocomplete/s), warm-up: $Warmup, run: $Duration
other containers running during the test: $others
postgres settings:
$pgSettings
search table sizes:
$sizes
"@ | Set-Content (Join-Path $OutDir 'environment.txt')

Start-Api | Out-Null
try {
    Write-Host "Load test: $Rate searches/s, warm-up $Warmup, run $Duration"
    $k6Exit = Invoke-K6 $Rate $Warmup $Duration 'summary-export.json'
    Copy-Item (Join-Path $OutDir 'summary.json') (Join-Path $OutDir 'summary-cached.json') -ErrorAction SilentlyContinue
} finally { Stop-Api }

if ($UncachedRun) {
    Write-Host 'Load test with caches off'
    Start-Api $false 'uncached' | Out-Null
    try {
        $uncachedExit = Invoke-K6 $Rate $Warmup $Duration 'summary-export-uncached.json'
        Copy-Item (Join-Path $OutDir 'summary.json') (Join-Path $OutDir 'summary-uncached.json') -ErrorAction SilentlyContinue
    } finally { Stop-Api }
    Write-Host "Uncached run: k6 exit code ${uncachedExit}"
}

# Plans: auto_explain logs each statement of one fixed query per shape (caches off) with ANALYZE and BUFFERS.
Write-Host 'Capturing plans (auto_explain)'
Invoke-Psql "ALTER DATABASE shweeain SET auto_explain.log_min_duration = 0"
Invoke-Psql "ALTER DATABASE shweeain SET auto_explain.log_analyze = on"
Invoke-Psql "ALTER DATABASE shweeain SET auto_explain.log_buffers = on"
$logStart = (Get-Date).ToUniversalTime().ToString('o')
Start-Api $false 'explain' | Out-Null
try { Invoke-K6 '1' '1s' '1s' 'summary-explain.json' 'explain' *>&1 | Set-Content (Join-Path $OutDir 'explain-markers.log') } finally { Stop-Api }
docker logs --since $logStart $container 2>&1 | Set-Content (Join-Path $OutDir 'explain.log')
Invoke-Psql "ALTER DATABASE shweeain RESET auto_explain.log_min_duration"

if ($RemoveContainer) { docker rm -f $container | Out-Null } else { Write-Host "Benchmark container kept: docker rm -f $container" }
Write-Host "Results in $OutDir (k6 exit code ${k6Exit}: 0 = all thresholds met, 99 = a threshold failed)."
} finally {
    Stop-Api
    foreach ($name in $touched) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
}
exit $k6Exit
