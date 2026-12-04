$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework C# compiler not found.' }
$output = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$test = Join-Path $output 'windows-portability-tests.exe'
& $compiler /nologo /codepage:65001 /langversion:5 /target:exe /main:WindowsPortabilityTests "/out:$test" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll (Join-Path $root 'Program.cs') (Join-Path $root 'tests/windows-portability.cs')
if ($LASTEXITCODE -ne 0) { throw 'Portability test compilation failed.' }
& $test
if ($LASTEXITCODE -ne 0) { throw 'Portability regression tests failed.' }

# Real STA windows and native minimize messages, isolated from profiles/services.
$trayTest = Join-Path $output 'windows-tray-tests.exe'
& $compiler /nologo /codepage:65001 /langversion:5 /target:exe /main:WindowsTrayTests "/out:$trayTest" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/win32icon:$(Join-Path $root 'deepseek.ico')" "/resource:$(Join-Path $root 'deepseek.ico'),DshLauncher.Icon" (Join-Path $root 'Program.cs') (Join-Path $root 'tests/windows-tray.cs')
if ($LASTEXITCODE -ne 0) { throw 'Tray lifecycle test compilation failed.' }
& $trayTest
if ($LASTEXITCODE -ne 0) { throw 'Tray lifecycle regression tests failed.' }
