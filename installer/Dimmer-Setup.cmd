@echo off
if not exist "%~dp0Dateien\Setup.ps1" (
  echo Bitte zuerst die ZIP-Datei entpacken: Rechtsklick, "Alle extrahieren".
  echo Please extract the ZIP file first: right-click, "Extract all".
  pause
  exit /b 1
)
start "" /min conhost.exe powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0Dateien\Setup.ps1"
