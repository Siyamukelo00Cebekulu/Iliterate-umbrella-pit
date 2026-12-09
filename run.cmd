@echo off
setlocal
dotnet run --project "%~dp0src\PaddockMaster.Cli\PaddockMaster.Cli.csproj" -- %*
exit /b %errorlevel%
