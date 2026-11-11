@echo off
setlocal
set "DOTNET_ROOT=%~dp0runtime"
set "DOTNET_MULTILEVEL_LOOKUP=0"
"%~dp0runtime\dotnet.exe" "%~dp0app\server\LeadDesk.dll" --Desktop:Command=certificate
