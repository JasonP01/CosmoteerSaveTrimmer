@echo off
cd /d "%~dp0"
dotnet publish -c Release -o dist
if errorlevel 1 pause
