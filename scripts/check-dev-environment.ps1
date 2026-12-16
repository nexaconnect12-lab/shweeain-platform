<#
.SYNOPSIS
  ShweEain development environment check (read-only). Installs nothing.
.USAGE
  powershell -ExecutionPolicy Bypass -File .\scripts\check-dev-environment.ps1
  Output is also saved to docs\implementation\ENVIRONMENT_CHECK.txt
#>
$ErrorActionPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$out  = Join-Path $root 'docs\implementation\ENVIRONMENT_CHECK.txt'
$lines = @()
$lines += "ShweEain environment check - $(Get-Date -Format 'yyyy-MM-dd HH:mm zzz')"
$lines += "OS: $((Get-CimInstance Win32_OperatingSystem).Caption) $((Get-CimInstance Win32_OperatingSystem).Version)"
$lines += "CPU cores: $((Get-CimInstance Win32_Processor | Measure-Object NumberOfLogicalProcessors -Sum).Sum)  RAM GB: $([math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory/1GB,1))"
$drive = Get-PSDrive -Name ($root.Substring(0,1))
$lines += "Free space on $($drive.Name): $([math]::Round($drive.Free/1GB,1)) GB"
$lines += ""

$checks = [ordered]@{
  'Git'            = @('git','--version')
  '.NET SDK'       = @('dotnet','--list-sdks')
  'Flutter'        = @('flutter','--version')
  'Dart'           = @('dart','--version')
  'Docker'         = @('docker','--version')
  'Docker Compose' = @('docker','compose','version')
  'Docker running' = @('docker','info','--format','{{.ServerVersion}}')
  'Node.js'        = @('node','--version')
  'npm'            = @('npm','--version')
  'pnpm'           = @('pnpm','--version')
  'Java (Android)' = @('java','-version')
  'GitHub CLI'     = @('gh','--version')
  'psql'           = @('psql','--version')
  'Claude Code'    = @('claude','--version')
  'WSL'            = @('wsl','--status')
}
foreach ($k in $checks.Keys) {
  $cmd = $checks[$k]
  if (Get-Command $cmd[0] -ErrorAction SilentlyContinue) {
    $v = (& $cmd[0] $cmd[1..($cmd.Length-1)] 2>&1 | Select-Object -First 3) -join ' | '
    $lines += ('{0,-16} {1}' -f $k, $v)
  } else {
    $lines += ('{0,-16} NOT FOUND' -f $k)
  }
}
$lines += ""
$lines += "ANDROID_HOME: $env:ANDROID_HOME"
$lines += "Android Studio: $(if (Test-Path "$env:ProgramFiles\Android\Android Studio") {'found'} else {'not found in default path'})"
$lines += ""
$lines += "Required for ShweEain: Git, .NET 10 SDK, Docker Desktop (WSL2), Node.js LTS, Flutter stable + Android SDK."
$lines += "iOS builds require macOS + Xcode (not available on Windows)."
$lines | Tee-Object -FilePath $out
Write-Host "`nSaved to $out"
