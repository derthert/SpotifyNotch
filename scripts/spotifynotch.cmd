@echo off
rem Exit on the same line, so cmd never re-reads this file after update/uninstall replaces it.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0spotifynotch.ps1" %* && exit /b 0 || exit /b 1
