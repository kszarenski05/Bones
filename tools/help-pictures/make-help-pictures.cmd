@echo off
rem SPDX-License-Identifier: CC-BY-NC-SA-4.0
rem Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
rem Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
rem Makes the help's pictures again, here on this computer, with Bones itself.
rem
rem   make-help-pictures.cmd            every help picture
rem   make-help-pictures.cmd spin       one topic's pictures only (its id, as in app\help\spin.md)
rem
rem The pictures are taken by Bones from its own window, so a window opens and changes by
rem itself for a few minutes: leave it alone until it closes. Nothing else on the screen is
rem pictured. The app's icon is not made here: tools\icon\make_icon.py draws it (it needs
rem Python 3 with Pillow), and only has to be run when the drawing in it is changed.
rem
rem Set BONES_GODOT_DIR to the folder that holds Godot 4.7.2 .NET before running this, as for
rem the build; once for good with: setx BONES_GODOT_DIR "<that folder>"
rem Nothing here touches Perforce.
setlocal enableextensions

for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
set "TOPIC=%~1"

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

echo Building Bones's code
dotnet build "%ROOT%\app\Bones.csproj" -nologo -v:q
if errorlevel 1 goto build_failed

echo Reading the app's files into Godot
"%GODOT%" --headless --path "%ROOT%\app" --import >nul 2>&1

set "ONLY="
if not "%TOPIC%"=="" set "ONLY=--helptopic=%TOPIC%"
echo Taking the help's pictures (a window opens; leave it until it closes)
"%GODOT%" --path "%ROOT%\app" --resolution 1600x900 -- --helppictures="%ROOT%\app\help\pictures" %ONLY%
if errorlevel 1 goto pictures_failed

echo Reading the new pictures into Godot
"%GODOT%" --headless --path "%ROOT%\app" --import >nul 2>&1

echo.
echo Done. The pictures are in %ROOT%\app\help\pictures
exit /b 0

:build_failed
echo.
echo The code did not build; the pictures were not taken. The messages above say why.
exit /b 1

:pictures_failed
echo.
echo Bones stopped before every picture was taken. The messages above name the ones that failed.
exit /b 1
