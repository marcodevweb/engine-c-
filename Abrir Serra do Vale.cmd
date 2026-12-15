@echo off
cd /d "%~dp0"
start "" "%~dp0Runtime\SerraFPS\Engine.exe" --parked --drive-project "%~dp0Projects\SerraDoVale\Serra do Vale.engineproject"
