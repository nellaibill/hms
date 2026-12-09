@echo off
rem Double-click for the HMS local menu, or run "HMS-Local.cmd start" / "stop" / "status" / "ready" ...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0HmsLocal.ps1" %*
if "%~1"=="" pause
