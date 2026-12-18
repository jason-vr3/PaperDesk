@echo off
setlocal
cd /d "%~dp0"
where node.exe >nul 2>nul
if not errorlevel 1 (
  node tools\serve.cjs 48633 --open
  goto :done
)
where py.exe >nul 2>nul
if not errorlevel 1 (
  py -3 tools\serve.py
  goto :done
)
if exist "%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin\node.exe" (
  "%USERPROFILE%\.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin\node.exe" tools\serve.cjs 48633 --open
  goto :done
)
echo Please install Node.js 22+ or Python 3, or deploy the dist folder with HTTPS.
:done
if errorlevel 1 pause
endlocal
