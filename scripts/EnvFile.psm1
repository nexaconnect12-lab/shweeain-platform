# Reads a Docker Compose .env file the way Compose does, for the local helper scripts.
# - KEY=value; surrounding spaces trimmed
# - "double" or 'single' quoted values: quotes removed, '#' inside kept
# - unquoted values: a '#' starts a comment only when preceded by whitespace (Compose rule), so 'abc#def' is kept whole
function Read-EnvFile {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Path)

    $values = [ordered]@{}
    foreach ($line in Get-Content -LiteralPath $Path) {
        if ($line -notmatch '^\s*(?:export\s+)?([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$') { continue }
        $name = $Matches[1]
        $raw = $Matches[2].Trim()
        if ($raw -match '^"((?:[^"\\]|\\.)*)"') { $value = $Matches[1] -replace '\\"', '"' }
        elseif ($raw -match "^'([^']*)'") { $value = $Matches[1] }
        else { $value = ($raw -replace '\s+#.*$', '').TrimEnd() }
        $values[$name] = $value
    }
    $values
}

Export-ModuleMember -Function Read-EnvFile
