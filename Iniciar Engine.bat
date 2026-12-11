@echo off
cd /d "%~dp0"
if exist "%~dp0Engine.exe" (
    start "" "%~dp0Engine.exe"
) else (
    echo Engine.exe nao encontrado. Execute Scripts\publish.ps1 primeiro.
    pause
)
