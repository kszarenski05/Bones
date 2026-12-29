@echo off
rem SPDX-License-Identifier: CC-BY-NC-SA-4.0
rem Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
rem Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
rem Makes the Windows build of Bones and puts the content packs beside it.
rem
rem   export-windows.cmd            the build for students, in build\windows
rem   export-windows.cmd debug      a build that reports more, in build\windows-debug
rem
rem The build for students is then packed into the two downloads given away (D-302):
rem build\Bones-<version>-windows.zip (the program) and build\Bones-<version>-scans.zip
rem (the packs folder). Packing needs only .NET, as the build does.
rem
rem Set BONES_GODOT_DIR to the folder that holds Godot 4.7.2 .NET before running this,
rem once for good with: setx BONES_GODOT_DIR "<that folder>"
rem Nothing here touches Perforce.
setlocal enableextensions

set "KIND=%~1"
if "%KIND%"=="" set "KIND=release"
if /i "%KIND%"=="release" goto kind_ok
if /i "%KIND%"=="debug" goto kind_ok
echo Usage: %~nx0 [release ^| debug]
exit /b 2
:kind_ok

for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"

if not defined BONES_GODOT_DIR goto no_godot_dir
set "GODOT_DIR=%BONES_GODOT_DIR%"
set "GODOT="
for %%F in ("%GODOT_DIR%\Godot_v*_console.exe") do set "GODOT=%%~fF"
if not defined GODOT for %%F in ("%GODOT_DIR%\Godot_v*.exe") do set "GODOT=%%~fF"
if defined GODOT goto godot_ok
echo Godot was not found in %GODOT_DIR%.
echo Set BONES_GODOT_DIR to the folder that holds the Godot .NET program and run this again.
exit /b 1
:no_godot_dir
echo BONES_GODOT_DIR is not set. Set it to the folder that holds Godot 4.7.2 .NET, for example:
echo   setx BONES_GODOT_DIR "C:\Tools\Godot_v4.7.2-stable_mono_win64"
echo then open a new command window and run this again.
exit /b 1
:godot_ok

set "TEMPLATES=%APPDATA%\Godot\export_templates\4.7.2.stable.mono"
if exist "%TEMPLATES%\windows_%KIND%_x86_64.exe" goto templates_ok
echo The export templates for Godot 4.7.2 .NET are not installed.
echo In Godot: Editor, Manage Export Templates, Download and Install. Then run this again.
echo Looked for: %TEMPLATES%\windows_%KIND%_x86_64.exe
exit /b 1
:templates_ok

set "OUT=%ROOT%\build\windows"
if /i "%KIND%"=="debug" set "OUT=%ROOT%\build\windows-debug"
if not exist "%OUT%" mkdir "%OUT%"

rem Godot waits, before it closes, for every helper that .NET started for the build. Left to itself .NET keeps
rem them for up to a quarter of an hour, ready for a next build, and this script would stand still that long.
set "MSBUILDDISABLENODEREUSE=1"
set "UseSharedCompilation=false"
set "DOTNET_CLI_USE_MSBUILD_SERVER=0"

echo Making the %KIND% build of Bones in %OUT%
"%GODOT%" --headless --path "%ROOT%\app" --export-%KIND% "Windows Desktop" "%OUT%\Bones.exe"
if errorlevel 1 goto export_failed
if not exist "%OUT%\Bones.exe" goto export_failed

echo Copying the content packs beside the program
robocopy "%ROOT%\packs" "%OUT%\packs" /MIR /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 goto packs_failed

if /i not "%KIND%"=="release" goto done
echo Packing the two downloads
dotnet run --project "%ROOT%\tools\publish" -- zips "%OUT%"
if errorlevel 1 goto zip_failed
:done
echo.
echo Done. Run %OUT%\Bones.exe
echo To give Bones to someone, give them both zips in build\ (or the whole folder): the program needs the packs beside it.
exit /b 0

:export_failed
echo.
echo The build was not made. The messages above say why.
exit /b 1

:zip_failed
echo.
echo The program was built but the two downloads were not packed. The messages above say why.
exit /b 1

:packs_failed
echo.
echo The program was built but the content packs could not be copied to %OUT%\packs.
exit /b 1
