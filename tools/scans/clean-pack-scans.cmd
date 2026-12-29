@echo off
rem SPDX-License-Identifier: CC-BY-NC-SA-4.0
rem Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
rem Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
rem Lists what Bones has written into the collection's scan files, and takes it out. Run from the
rem Godot editor, Bones writes a scan's details, and any marks made on it, into the scan's file
rem when it is shown; what is given away holds only what came with each scan.
rem Run it before publishing: core.tests fails while there is anything to clean.
rem
rem   clean-pack-scans.cmd            list what would be cleaned
rem   clean-pack-scans.cmd --clean    clean it (the files as they were go to build\scan-clean-backup)
rem
rem It needs only .NET. Nothing here touches Perforce.
setlocal enableextensions
for %%I in ("%~dp0..\..") do set "ROOT=%%~fI"
dotnet run --project "%ROOT%\tools\publish" -- scans %*
exit /b %errorlevel%
