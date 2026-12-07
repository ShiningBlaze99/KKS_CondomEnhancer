@echo off
rem Double-click: build KKS_CondomEnhancer and install to BepInEx\plugins\KKS_CondomEnhancer
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build_and_deploy.ps1" > "%~dp0build_log.txt" 2>&1
type "%~dp0build_log.txt"
pause
