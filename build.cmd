@echo off
setlocal
REM Requires: .NET 8 SDK + .NET Framework 4.8 Developer Pack (see README).
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: dotnet SDK not found on PATH
  exit /b 1
)
dotnet build "%~dp0src\NetTimeCheck\NetTimeCheck.csproj" -c Release -o "%~dp0dist" --nologo -v:minimal
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
REM Only NetTimeCheck.exe is deployed; remove side files.
del /q "%~dp0dist\*.pdb" "%~dp0dist\*.config" 2>nul
echo BUILD OK: dist\NetTimeCheck.exe
powershell -NoProfile -Command "Get-FileHash '%~dp0dist\NetTimeCheck.exe' -Algorithm SHA256 | Format-List Hash,Path"
endlocal
