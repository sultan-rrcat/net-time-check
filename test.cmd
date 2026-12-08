@echo off
setlocal
REM Runs the verification harness in tests\Verify. Exit code 0 = all checks passed.
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: dotnet SDK not found on PATH
  exit /b 1
)
dotnet run -c Release --project "%~dp0tests\Verify\Verify.csproj"
exit /b %errorlevel%
