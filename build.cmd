@echo off
setlocal
set "scriptDir=%~dp0"
set "output=dsh-launcher.exe"
set "pauseBuild=1"

:parseArgs
if "%~1"=="" goto compile
if /i "%~1"=="/nopause" goto noPause
set "output=%~nx1"
shift
goto parseArgs

:noPause
set "pauseBuild=0"
shift
goto parseArgs

:compile
set "compiler=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" set "compiler=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%compiler%" goto missingCompiler
if not exist "%scriptDir%Program.cs" goto missingSource
if not exist "%scriptDir%deepseek.ico" goto missingIcon

echo Building %output% ...
"%compiler%" /nologo /codepage:65001 /langversion:5 /target:winexe /out:"%scriptDir%%output%" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /win32icon:"%scriptDir%deepseek.ico" /resource:"%scriptDir%deepseek.ico",DshLauncher.Icon "%scriptDir%Program.cs"
set "result=%errorlevel%"
if not "%result%"=="0" goto failed
echo.
echo Build succeeded: "%scriptDir%%output%"
goto finish

:failed
echo.
echo Build failed. See the compiler error above.
echo The output EXE may be in use. No running process was stopped.
goto finish

:missingCompiler
echo ERROR: .NET Framework C# compiler was not found.
set "result=1"
goto finish

:missingIcon
echo ERROR: deepseek.ico was not found beside this script.
set "result=1"
goto finish

:missingSource
echo ERROR: Program.cs was not found beside this script.
set "result=1"

:finish
echo.
if "%pauseBuild%"=="1" pause
exit /b %result%
