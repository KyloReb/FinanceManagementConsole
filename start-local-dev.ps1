# Starts both the API and the Blazor host for local development.
# Usage: Run from the repository root in PowerShell: .\start-local-dev.ps1

$ErrorActionPreference = 'Stop'

Write-Host "Starting FMC.Api (https://localhost:7026 and http://localhost:7027)"
Start-Process -FilePath "dotnet" -ArgumentList "run","--project","FMC.Api","--urls","https://localhost:7026;http://localhost:7027" -WorkingDirectory "$PSScriptRoot" -NoNewWindow

Start-Sleep -Milliseconds 500

Write-Host "Starting FMC Blazor host (FMC project)"
Start-Process -FilePath "dotnet" -ArgumentList "run","--project","FMC/FMC.csproj" -WorkingDirectory "$PSScriptRoot" -NoNewWindow

Write-Host "Launched both processes. Use task manager or stop-process to terminate them."