<#
.SYNOPSIS
  Creates the upload key that signs TohEain for Google Play. The owner runs it once, on their own computer.
.DESCRIPTION
  Makes a key file outside the repository and apps/mobile/android/key.properties (git-ignored) with a random password.
  The password is never shown. Google Play keeps the real app signing key (Play App Signing); a lost upload key can be
  reset there, but keep a private copy of both files anyway. Existing files are never overwritten.
#>
param(
    [string]$KeyFile = (Join-Path $HOME '.shweeain\upload-key.jks'),
    [string]$PropertiesFile = (Join-Path $PSScriptRoot '..\..\apps\mobile\android\key.properties'),
    [string]$Keytool
)
$ErrorActionPreference = 'Stop'

$PropertiesFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PropertiesFile)
$KeyFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($KeyFile)
foreach ($file in $KeyFile, $PropertiesFile) {
    if (Test-Path $file) { throw "$file already exists. Nothing was changed." }
}

if (-not $Keytool) {
    $Keytool = @(
        (Get-Command keytool -ErrorAction SilentlyContinue).Source
        "$env:ProgramFiles\Android\Android Studio\jbr\bin\keytool.exe"
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Keytool) { throw 'keytool was not found. It comes with Android Studio.' }

New-Item -ItemType Directory -Force (Split-Path $KeyFile) | Out-Null
$password = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$env:SHWEEAIN_UPLOAD_KEY_PASSWORD = $password # through the environment, so it is not on a command line
try {
    & $Keytool -genkeypair -keystore $KeyFile -storetype PKCS12 -alias upload -keyalg RSA -keysize 4096 -validity 10950 `
        -dname 'CN=TohEain' -storepass:env SHWEEAIN_UPLOAD_KEY_PASSWORD -keypass:env SHWEEAIN_UPLOAD_KEY_PASSWORD
    if ($LASTEXITCODE -ne 0) { throw 'keytool could not create the key.' }
}
finally {
    Remove-Item Env:SHWEEAIN_UPLOAD_KEY_PASSWORD
}

# Java properties files need forward slashes.
@("storeFile=$($KeyFile.Replace('\', '/'))", "storePassword=$password", 'keyAlias=upload', "keyPassword=$password") |
    Set-Content -Path $PropertiesFile -Encoding utf8NoBOM

Write-Host 'The upload key is ready. Keep a private copy of these two files, for example in a password manager:'
Write-Host "  $KeyFile"
Write-Host "  $PropertiesFile"
Write-Host 'Never commit them, send them to anyone or paste them in a chat.'
