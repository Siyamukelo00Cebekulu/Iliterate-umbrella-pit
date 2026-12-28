@echo off
setlocal
dotnet run -c Release --project "%~dp0src\PaddockMaster.Cli\PaddockMaster.Cli.csproj" -- %*
exit /b %errorlevel%
