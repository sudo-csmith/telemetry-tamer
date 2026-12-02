# Builds the single-file native executable into .\publish.
#   powershell -ExecutionPolicy Bypass -File tools\publish.ps1
# Needs the .NET 10 SDK and Visual Studio 2022 or later (or its Build Tools) with the MSVC x64 tools and a Windows SDK.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# The Native AOT build calls vcvarsall, which expects vswhere.exe on the PATH.
$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $installer) { $env:PATH = "$env:PATH;$installer" }

# Oldest first: that is the guard, which would otherwise restart the copy it watches.
Get-Process TelemetryTamer -ErrorAction SilentlyContinue | Where-Object { $_.Path -like (Join-Path $root 'publish\*') } | Sort-Object StartTime | Stop-Process -Force

dotnet test (Join-Path $root 'tests\TelemetryTamer.Tests\TelemetryTamer.Tests.csproj') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Tests failed; not publishing.' }

dotnet publish (Join-Path $root 'src\TelemetryTamer\TelemetryTamer.csproj') -c Release -r win-x64 -o (Join-Path $root 'publish') --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$exe = Get-Item (Join-Path $root 'publish\TelemetryTamer.exe')
'Built {0} ({1:N0} KB)' -f $exe.FullName, ($exe.Length / 1KB)
