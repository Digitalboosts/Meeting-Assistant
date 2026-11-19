<#
.SYNOPSIS
  Restores, builds and tests Meeting Assistant.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')] [string] $Configuration = 'Release',
    [switch] $SkipTests
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "The .NET SDK was not found. Install the .NET 10 SDK (x64) from https://dotnet.microsoft.com/download/dotnet/10.0 and reopen PowerShell."
}
Write-Host "Using .NET SDK $(dotnet --version)"

dotnet restore MeetingAssistant.sln
if ($LASTEXITCODE -ne 0) { throw "Restore failed." }

dotnet build MeetingAssistant.sln -c $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

if (-not $SkipTests) {
    dotnet test tests/MeetingAssistant.Core.Tests/MeetingAssistant.Core.Tests.csproj -c $Configuration --no-build --logger "console;verbosity=normal"
    if ($LASTEXITCODE -ne 0) { throw "Tests failed." }
}

$exe = Join-Path $root "src/MeetingAssistant.App/bin/$Configuration/net10.0-windows/MeetingAssistant.exe"
Write-Host ""
Write-Host "Build complete. Run the app with:" -ForegroundColor Green
Write-Host "  $exe"
