@echo off
setlocal
pushd "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
  echo Install the .NET 10 SDK before running this project. See README.md.
  goto fail
)
dotnet restore CoastCarry.slnx --locked-mode
if errorlevel 1 goto fail
if /I "%~1"=="check" (
  dotnet run --no-restore --project tests\CoastCarry.Checks
  if errorlevel 1 goto fail
) else if "%~1"=="" (
  dotnet run --no-restore --no-launch-profile --project src\CoastCarry.Api
  if errorlevel 1 goto fail
) else (
  echo Choose Start.cmd, Diagnose.cmd or Start.cmd check.
  goto fail
)
popd
exit /b 0
:fail
echo Please read the troubleshooting section of README.md.
popd
pause
exit /b 1
