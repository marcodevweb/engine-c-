@echo off
cd /d "%~dp0"
start "" "%~dp0Runtime\Ride911\Engine.exe" --parked --drive-project "%~dp0Projects\Teste Engine\Teste Engine.engineproject"
