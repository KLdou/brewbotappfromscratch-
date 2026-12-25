@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File "%~dp0Print-BrewLabel.ps1" -Gui
