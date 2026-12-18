$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Test-Path '.venv/Scripts/python.exe')) {
    python -m venv .venv
    if ($LASTEXITCODE) { throw 'Python 3.12 x64 is required.' }
}
& .\.venv\Scripts\python.exe -m pip install -r requirements-build.txt
if ($LASTEXITCODE) { throw 'Dependency installation failed.' }
& .\.venv\Scripts\python.exe -m unittest discover -v
if ($LASTEXITCODE) { throw 'Checks failed.' }
& .\.venv\Scripts\python.exe scripts/build.py
if ($LASTEXITCODE) { throw 'Build failed.' }
& .\.venv\Scripts\python.exe scripts/verify.py
if ($LASTEXITCODE) { throw 'Portable checks failed.' }
