# Builds the app and its installer with only the .NET SDK (no Visual Studio needed).
#   .\build.ps1               -> version from src\Directory.Build.props
#   .\build.ps1 -Version 2.1.0
param([string]$Version = "")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$props = @("-c", "Release", "--nologo", "-v", "q")
if ($Version) { $props += "-p:Version=$($Version.TrimStart('v'))" }

Remove-Item -Recurse -Force artifacts -ErrorAction SilentlyContinue
dotnet build src\CursorChanger @props -o artifacts\app
if ($LASTEXITCODE) { throw "App build failed" }
dotnet build src\Setup @props -o artifacts\setup "-p:PayloadPath=$PSScriptRoot\artifacts\app\RobloxCursorChanger.exe"
if ($LASTEXITCODE) { throw "Setup build failed" }

New-Item -ItemType Directory -Force artifacts\release | Out-Null
Copy-Item artifacts\setup\RobloxCursorChangerSetup.exe artifacts\release\
Copy-Item artifacts\app\RobloxCursorChanger.exe artifacts\release\RobloxCursorChanger-portable.exe
Get-ChildItem artifacts\release | Format-Table Name, Length
