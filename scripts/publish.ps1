<#
.SYNOPSIS
  Publishes a self-contained, single-file Windows x64 build (no .NET install needed on the target PC)
  and zips it as a portable package.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1
#>
[CmdletBinding()]
param(
    [string] $Runtime = 'win-x64',
    [switch] $SkipTests
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $SkipTests) {
    & "$PSScriptRoot/build.ps1" -Configuration Release
}

$out = Join-Path $root "artifacts/publish/$Runtime"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

dotnet publish src/MeetingAssistant.App/MeetingAssistant.App.csproj `
    -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -o $out
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

Copy-Item (Join-Path $root 'README.md') $out
$zip = Join-Path $root "artifacts/MeetingAssistant-$Runtime-portable.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip

Write-Host ""
Write-Host "Portable app: $out\MeetingAssistant.exe" -ForegroundColor Green
Write-Host "Zip package : $zip" -ForegroundColor Green
Write-Host "No API key is included. Each user enters their own key in Settings."
