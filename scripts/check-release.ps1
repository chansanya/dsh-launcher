param([string]$Root = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
# Check only files Git would publish, not ignored local executables or profiles.
$names = @(& git -C $Root ls-files --cached --others --exclude-standard)
if ($LASTEXITCODE -ne 0) { throw 'Run this check inside the initialized project repository.' }
$rules = [ordered]@{
    'GitHub credential' = '\bgh[pousr]_[\w]{20,}|\bgithub_pat_[\w]{20,}'
    'Private key' = '-----BEGIN (?:RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----'
    'Embedded access URL' = '(?i)[?&]token=[A-Za-z0-9._~%+/-]{12,}'
    'Secret placeholder copied from a private session' = '\{\{SECRET_[\w]+\}\}'
    'Personal Windows path' = '(?i)\b[A-Z]:[\\/]+Users[\\/]+(?!Public\b|Default\b)[\w.-]+[\\/]'
    'Common provider credential' = '\b(?:sk-[\w-]{24,}|AKIA[A-Z0-9]{16})\b'
    'Non-example credential assignment' = '(?im)^\s*(?:export\s+)?(?:OPENAI_API_KEY|DEEPSEEK_API_KEY|GITHUB_TOKEN|GH_TOKEN|SSH_PASSWORD)\s*=\s*["'']?[A-Za-z0-9][\w./+\-=]{11,}'
}
$issues = New-Object System.Collections.Generic.List[string]
foreach ($name in $names) {
    if ([string]::IsNullOrWhiteSpace($name)) { continue }
    $relative = $name.Replace('\', '/')
    if ($relative -match '(?i)(^|/)(\.dsh|node_modules|npm-cache|\.env)(/|$)|\.(exe|dll|pdb|log|pid|pem|key|pfx|p12)$') {
        $issues.Add("Forbidden release file: $relative")
        continue
    }
    if ($relative.EndsWith('.ico')) { continue }
    $path = Join-Path $Root $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
    $content = [IO.File]::ReadAllText($path)
    foreach ($rule in $rules.GetEnumerator()) {
        if ([regex]::IsMatch($content, $rule.Value)) {
            # Never print matching lines: a scanner must not itself disclose credentials.
            $issues.Add("$relative : $($rule.Key)")
        }
    }
}
if ($issues.Count) {
    foreach ($issue in $issues) { Write-Output "FAIL $issue" }
    throw "Release-content check failed ($($issues.Count) findings). No credential values were printed."
}
Write-Output "PASS release-content check: $($names.Count) publishable files; no known secret patterns, private user paths or runtime artifacts."
Write-Output 'This is a defense-in-depth pattern check, not a guarantee that all possible sensitive data is detected.'
