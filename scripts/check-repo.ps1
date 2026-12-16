<#
.SYNOPSIS
  ShweEain repository checks (read-only). Runs locally and in CI.
.USAGE
  pwsh ./scripts/check-repo.ps1            # check this repository
  pwsh ./scripts/check-repo.ps1 -Root DIR  # check another copy (used by the self-test)
  Exit code 0 = all checks passed, 1 = at least one failure.
.CHECKS
  1. Required governance files exist.
  2. Claude Code agents: valid frontmatter, name = file name, description present,
     tools from the allowed set, read-only agents have no Edit/Write, guardrails present.
  3. .claude/settings.json is valid JSON.
  4. No environment files are tracked except .env.example.
  5. Relative Markdown links resolve to existing files.
  6. No obvious secrets (private keys, cloud access keys). Gitleaks in CI is the full scanner.
#>
[CmdletBinding()]
param([string]$Root = (Split-Path -Parent $PSScriptRoot))

$ErrorActionPreference = 'Stop'
$failures = New-Object System.Collections.Generic.List[string]
function Add-Failure([string]$check, [string]$message) { $failures.Add("[$check] $message") }

Push-Location $Root
try {
  # Files in the working tree that Git tracks or would track (respects .gitignore).
  $files = @(git -c core.quotepath=off ls-files --cached --others --exclude-standard) |
    Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }
  if ($LASTEXITCODE -ne 0) { throw "git ls-files failed in $Root" }

  # 1. Required files
  $required = @(
    'CLAUDE.md', 'AGENTS.md', 'README.md', 'CONTRIBUTING.md',
    '.gitignore', '.gitattributes', '.editorconfig', '.claude/settings.json',
    'docs/agreement/PROJECT_AGREEMENT.md',
    'docs/implementation/IMPLEMENTATION_STATUS.md',
    'docs/implementation/SESSION_HANDOVER.md',
    'docs/implementation/KNOWN_ISSUES.md',
    'docs/decisions/ADR_INDEX.md',
    'docs/release-notes/CHANGELOG.md',
    'docs/business-requirements/REQUIREMENTS_TRACEABILITY_MATRIX.md'
  )
  foreach ($r in $required) {
    if (-not (Test-Path -LiteralPath $r -PathType Leaf)) { Add-Failure 'required-files' "missing $r" }
  }

  # 2. Agents
  $allowedTools = @('Read', 'Grep', 'Glob', 'Edit', 'Write', 'Bash')
  $readOnlyAgents = @('security-reviewer', 'code-reviewer')
  $agentFiles = @($files | Where-Object { $_ -like '.claude/agents/*.md' })
  if ($agentFiles.Count -eq 0) { Add-Failure 'agents' 'no agents in .claude/agents' }
  foreach ($af in $agentFiles) {
    $text = Get-Content -LiteralPath $af -Raw -Encoding utf8
    $m = [regex]::Match($text, '\A---\r?\n(?<fm>.*?)\r?\n---\r?\n(?<body>.*)\z', 'Singleline')
    if (-not $m.Success) { Add-Failure 'agents' "${af}: missing YAML frontmatter"; continue }
    $fm = @{}
    foreach ($line in ($m.Groups['fm'].Value -split '\r?\n')) {
      $kv = [regex]::Match($line, '^(?<k>[a-z_]+):\s*(?<v>.*)$')
      if ($kv.Success) { $fm[$kv.Groups['k'].Value] = $kv.Groups['v'].Value.Trim() }
    }
    $base = [IO.Path]::GetFileNameWithoutExtension($af)
    if ($fm['name'] -ne $base) { Add-Failure 'agents' "${af}: name '$($fm['name'])' does not match file name '$base'" }
    if ($fm['name'] -and $fm['name'] -notmatch '^[a-z][a-z0-9-]*$') { Add-Failure 'agents' "${af}: name must be lowercase-kebab" }
    if ([string]::IsNullOrWhiteSpace($fm['description']) -or $fm['description'].Length -lt 40) {
      Add-Failure 'agents' "${af}: description missing or too short to guide delegation"
    }
    if (-not $fm.ContainsKey('tools')) { Add-Failure 'agents' "${af}: tools not listed (least privilege requires an explicit list)" }
    else {
      $tools = @($fm['tools'] -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
      foreach ($t in $tools) { if ($allowedTools -notcontains $t) { Add-Failure 'agents' "${af}: tool '$t' not in allowed set" } }
      if ($readOnlyAgents -contains $base) {
        foreach ($t in @('Edit', 'Write')) { if ($tools -contains $t) { Add-Failure 'agents' "${af}: read-only agent must not have $t" } }
      }
    }
    if ($m.Groups['body'].Value -notmatch 'Never push, merge') { Add-Failure 'agents' "${af}: guardrails section missing" }
  }

  # 3. settings.json
  if (Test-Path -LiteralPath '.claude/settings.json') {
    try { $null = Get-Content -LiteralPath '.claude/settings.json' -Raw | ConvertFrom-Json }
    catch { Add-Failure 'settings' ".claude/settings.json is not valid JSON: $($_.Exception.Message)" }
  }

  # 4. Environment files
  foreach ($f in $files) {
    $leaf = Split-Path -Leaf $f
    if (($leaf -eq '.env' -or $leaf -like '.env.*') -and $leaf -ne '.env.example') {
      Add-Failure 'env-files' "$f must not be committed (use .env.example with placeholders)"
    }
  }

  # 5. Relative Markdown links
  foreach ($md in @($files | Where-Object { $_ -like '*.md' })) {
    $content = Get-Content -LiteralPath $md -Raw -Encoding utf8
    if (-not $content) { continue }
    $content = [regex]::Replace($content, '(?ms)^```.*?^```', '')   # ignore fenced code
    $content = [regex]::Replace($content, '`[^`\r\n]*`', '')         # ignore inline code
    foreach ($lm in [regex]::Matches($content, '\[[^\]]*\]\((?<t>[^)\s]+)\)')) {
      $target = $lm.Groups['t'].Value
      if ($target -match '^(https?:|mailto:|#)') { continue }
      $path = ($target -split '#')[0] -replace ':\d+(-\d+)?$', ''
      if (-not $path) { continue }
      $dir = Split-Path -Parent $md
      if (-not $dir) { $dir = '.' }   # files at the repository root
      $resolved = Join-Path $dir ([Uri]::UnescapeDataString($path))
      if (-not (Test-Path -LiteralPath $resolved)) { Add-Failure 'md-links' "${md}: broken link '$target'" }
    }
  }

  # 6. Obvious secrets
  $secretPatterns = [ordered]@{
    'private key'        = '-----BEGIN (RSA |EC |OPENSSH |DSA |PGP )?PRIVATE KEY-----'
    'AWS access key'     = '\bAKIA[0-9A-Z]{16}\b'
    'Google API key'     = '\bAIza[0-9A-Za-z_\-]{35}\b'
    'GitHub token'       = '\bgh[pousr]_[A-Za-z0-9]{36,}\b'
    'Slack token'        = '\bxox[baprs]-[A-Za-z0-9-]{10,}\b'
  }
  $binaryExt = @('.png', '.jpg', '.jpeg', '.gif', '.webp', '.ico', '.ttf', '.otf', '.woff', '.woff2', '.pdf', '.zip', '.jar')
  foreach ($f in $files) {
    if ($binaryExt -contains ([IO.Path]::GetExtension($f).ToLowerInvariant())) { continue }
    if ($f -eq 'scripts/check-repo.ps1') { continue }   # contains the patterns themselves
    $text = Get-Content -LiteralPath $f -Raw -ErrorAction SilentlyContinue
    if (-not $text) { continue }
    foreach ($name in $secretPatterns.Keys) {
      if ($text -match $secretPatterns[$name]) { Add-Failure 'secrets' "${f}: looks like a $name" }
    }
  }
}
finally { Pop-Location }

if ($failures.Count -gt 0) {
  Write-Host "Repository checks FAILED ($($failures.Count)):" -ForegroundColor Red
  $failures | ForEach-Object { Write-Host "  $_" }
  exit 1
}
Write-Host "Repository checks passed ($($files.Count) files, $($agentFiles.Count) agents)." -ForegroundColor Green
exit 0
