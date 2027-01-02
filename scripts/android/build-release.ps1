<#
.SYNOPSIS
  Builds the signed Android app bundle for Google Play (apps/mobile/build/app/outputs/bundle/release/app-release.aab).
.EXAMPLE
  pwsh ./scripts/android/build-release.ps1 -ApiUrl https://api.example.com -IssuerUrl https://login.example.com/realms/shweeain -BuildNumber 2
#>
param(
    [Parameter(Mandatory)][uri]$ApiUrl,
    [Parameter(Mandatory)][uri]$IssuerUrl,
    [uri]$WebUrl,
    # Google Play accepts each number once; every upload needs a higher one.
    [Parameter(Mandatory)][ValidateRange(1, 2100000000)][int]$BuildNumber,
    [string]$NdkVersion,
    # Another key.properties, for a trial with a throwaway key.
    [string]$KeyProperties,
    # Also builds an APK, to try the same code on a phone or emulator.
    [switch]$Apk
)
$ErrorActionPreference = 'Stop'

$mobile = Resolve-Path (Join-Path $PSScriptRoot '..\..\apps\mobile')
foreach ($url in @($ApiUrl, $IssuerUrl, $WebUrl) | Where-Object { $_ }) {
    if (-not $url.IsAbsoluteUri -or $url.Scheme -ne 'https') { throw "$url must start with https://. A release build accepts nothing else." }
}
$keyFile = if ($KeyProperties) { (Resolve-Path $KeyProperties).Path } else { Join-Path $mobile 'android\key.properties' }
if (-not (Test-Path $keyFile)) { throw 'There is no android/key.properties, so the build would not be signed. Run scripts/android/new-upload-key.ps1 first.' }

$symbols = "build/symbols/$BuildNumber"
$options = @(
    '--release', "--build-number=$BuildNumber", '--obfuscate', "--split-debug-info=$symbols",
    "--dart-define=SHWEEAIN_API_BASE_URL=$($ApiUrl.AbsoluteUri.TrimEnd('/'))",
    "--dart-define=SHWEEAIN_AUTH_ISSUER=$($IssuerUrl.AbsoluteUri.TrimEnd('/'))"
)
if ($WebUrl) {
    $options += "--dart-define=SHWEEAIN_WEB_BASE_URL=$($WebUrl.AbsoluteUri.TrimEnd('/'))"
    $options += "--android-project-arg=shweeainAppLinkHost=$($WebUrl.Host)"   # its room links open in the app
}
if ($NdkVersion) { $options += "--android-project-arg=shweeainNdkVersion=$NdkVersion" }
if ($KeyProperties) { $options += "--android-project-arg=shweeainKeyProperties=$($keyFile.Replace('\', '/'))" }

Push-Location $mobile
try {
    foreach ($target in @('appbundle') + @(if ($Apk) { 'apk' })) {
        flutter build $target @options
        if ($LASTEXITCODE -ne 0) { throw "flutter build $target failed." }
    }
}
finally {
    # A build writes the generated texts without formatting them; CI compares them formatted.
    flutter gen-l10n | Out-Null
    Pop-Location
}
Write-Host "Bundle for Google Play: $mobile\build\app\outputs\bundle\release\app-release.aab"
Write-Host "Keep $mobile\$($symbols.Replace('/', '\')): it is needed to read crash reports of build $BuildNumber."
