$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$output = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$test = Join-Path $output 'installed-runtime-tests.exe'
& $compiler /nologo /codepage:65001 /langversion:5 /target:exe /main:InstalledRuntimeTests "/out:$test" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll (Join-Path $root 'Program.cs') (Join-Path $root 'tests/windows-installed-runtime.cs')
if ($LASTEXITCODE -ne 0) { throw 'Installed-runtime test compilation failed.' }
& $test
if ($LASTEXITCODE -ne 0) { throw 'Clean-runtime discovery failed.' }
