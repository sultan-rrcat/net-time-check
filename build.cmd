@echo off
setlocal
REM Requires: .NET 8 SDK + .NET Framework 4.8 Developer Pack (see README).
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: dotnet SDK not found on PATH
  exit /b 1
)
dotnet build NetTimeCheck.csproj -c Release -o dist --nologo -v:minimal
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
REM Only NetTimeCheck.exe is deployed; remove side files.
del /q dist\*.pdb dist\*.config 2>nul
echo BUILD OK: dist\NetTimeCheck.exe
powershell -NoProfile -Command "Get-FileHash dist\NetTimeCheck.exe -Algorithm SHA256 | Format-List Hash,Path"
endlocal
