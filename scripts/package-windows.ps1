param([string]$Executable)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist/windows'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
# An explicit allowlist prevents local profiles, credentials and test outputs entering artifacts.
foreach ($name in @('dsh-launcher.exe', 'readme.md', 'QUICKSTART.md', 'CHANGELOG.md', 'SECURITY.md', 'THIRD_PARTY_NOTICES.md')) {
    $source = if ($name -eq 'dsh-launcher.exe' -and $Executable) { (Resolve-Path -LiteralPath $Executable).Path } else { Join-Path $root $name }
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing release input: $name" }
    Copy-Item -LiteralPath $source -Destination (Join-Path $dist $name) -Force
}
$archive = Join-Path $root 'dist/dsh-launcher-windows.zip'
$files = @('dsh-launcher.exe', 'readme.md', 'QUICKSTART.md', 'CHANGELOG.md', 'SECURITY.md', 'THIRD_PARTY_NOTICES.md') | ForEach-Object { Join-Path $dist $_ }
Compress-Archive -LiteralPath $files -DestinationPath $archive -Force
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  dsh-launcher-windows.zip" | Set-Content -LiteralPath (Join-Path $root 'dist/SHA256SUMS-windows.txt') -Encoding ascii
Write-Output 'Packaged allowlisted Windows executable and public documentation; no runtime profile or credentials.'
