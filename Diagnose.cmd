@echo off
setlocal
pushd "%~dp0" || exit /b 1
findstr /L /C:"LocalSetup.Diagnose()" "src\CoastCarry.Api\Program.cs" >nul
if errorlevel 1 (
  echo Stop. Run this from the complete M1.1 folder with its matching API source.
  popd
  exit /b 1
)
dotnet restore CoastCarry.slnx --locked-mode
if errorlevel 1 (
  popd
  exit /b 1
)
dotnet run --no-restore --no-launch-profile --project src\CoastCarry.Api -- --diagnose
set "diagnosis=%errorlevel%"
popd
exit /b %diagnosis%
