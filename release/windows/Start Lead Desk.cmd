@echo off
setlocal
set "DOTNET_ROOT=%~dp0runtime"
set "DOTNET_MULTILEVEL_LOOKUP=0"
start "Lead Desk" /min "%~dp0runtime\dotnet.exe" "%~dp0app\server\LeadDesk.dll"
echo Lead Desk is starting. Your browser will open when it is ready.
echo If it does not open, visit http://127.0.0.1:5080
echo See QUICKSTART.html for setup and port conflicts.
