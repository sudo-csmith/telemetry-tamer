# Builds the installer and the portable zip into .\dist, with a SHA256SUMS.txt:
#   powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 [-Version 1.2.3] [-SkipInstaller]
#
# Official releases are built only by the GitHub workflow (.github/workflows/build.yml), on GitHub's
# machines. Running this anywhere else is for testing.
#
# Needs the .NET 10 SDK and Visual Studio 2022 or later (or its Build Tools) with the C++ tools.
# NSIS, which builds the installer, is downloaded from its official project page and checked against
# the SHA-256 below before it is used. -SkipInstaller builds the portable zip only, without NSIS.
param(
    [string]$Version,
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'

# NSIS 3.13 (zlib/libpng license). To update: change both lines, after checking the new file.
$nsisVersion = '3.13'
$nsisSha256 = 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8'
$nsisUrl = "https://downloads.sourceforge.net/project/nsis/NSIS%203/$nsisVersion/nsis-$nsisVersion.zip"

if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version + '-local'
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z][0-9A-Za-z.-]*)?$') { throw "Version must look like 1.2.3 or 1.2.3-tag, not '$Version'." }

# Text for the installer's license page. Each paragraph becomes one line, so that the page wraps it
# to its own width; a heading keeps its underline on the line below it.
function ConvertTo-PageText([string]$Path) {
    $blocks = (Get-Content $Path -Raw) -replace "`r`n", "`n" -split "`n[ \t]*`n"
    $parts = foreach ($block in $blocks) {
        $lines = @($block.Trim() -split "`n" | ForEach-Object { $_.Trim() })
        if (-not $lines[0]) { continue }
        if ($lines.Count -ge 2 -and $lines[1] -match '^[=-]{3,}$') {
            $heading = $lines[0] + "`r`n" + $lines[1]
            if ($lines.Count -gt 2) { $heading + "`r`n" + ($lines[2..($lines.Count - 1)] -join ' ') } else { $heading }
        } else {
            $lines -join ' '
        }
    }
    $parts -join "`r`n`r`n"
}
$numericVersion = ($Version -split '-')[0] + '.0'

$work = Join-Path ([IO.Path]::GetTempPath()) ('tt-release-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$artifacts = Join-Path $work 'build'
$stage = Join-Path $work 'stage'
New-Item -ItemType Directory -Force -Path $stage, $dist | Out-Null

# The Native AOT build finds the C++ linker through vswhere.
$vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $vsInstaller) { $env:PATH = "$env:PATH;$vsInstaller" }

try {
    "== Tests"
    dotnet test (Join-Path $root 'tests\TelemetryTamer.Tests\TelemetryTamer.Tests.csproj') -c Release --nologo -v q --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    "== Program ($Version)"
    dotnet publish (Join-Path $root 'src\TelemetryTamer\TelemetryTamer.csproj') -c Release -r win-x64 --nologo -v q --artifacts-path $artifacts "-p:Version=$Version"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $exe = Get-ChildItem (Join-Path $artifacts 'publish') -Recurse -Filter 'TelemetryTamer.exe' | Select-Object -First 1
    Copy-Item $exe.FullName $stage

    "== License notices"
    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $stage 'LICENSE.txt')
    Copy-Item (Join-Path $root 'installer\THIRD-PARTY-NOTICES.txt') $stage
    # .NET's license, from the SDK that built the program.
    $dotnetLicense = Join-Path (Split-Path (Get-Command dotnet).Source) 'LICENSE.txt'
    if (-not (Test-Path $dotnetLicense)) { throw "The .NET license was not found at $dotnetLicense." }
    Copy-Item $dotnetLicense (Join-Path $stage 'dotnet-LICENSE.txt')
    # The third-party notices of the runtime that was compiled in: from the compiler package used.
    $assetsFile = Get-ChildItem (Join-Path $artifacts 'obj\TelemetryTamer') -Recurse -Filter 'project.assets.json' | Select-Object -First 1
    $assets = Get-Content $assetsFile.FullName -Raw | ConvertFrom-Json
    $ilc = $assets.libraries.PSObject.Properties | Where-Object { $_.Name -like 'runtime.win-x64.Microsoft.DotNet.ILCompiler/*' } | Select-Object -First 1
    $packages = ($assets.packageFolders.PSObject.Properties | Select-Object -First 1).Name
    $notices = Join-Path (Join-Path $packages $ilc.Value.path) 'THIRD-PARTY-NOTICES.TXT'
    if (-not (Test-Path $notices)) { throw "The .NET third-party notices were not found at $notices." }
    Copy-Item $notices (Join-Path $stage 'dotnet-THIRD-PARTY-NOTICES.txt')

    "== Portable zip"
    $zip = Join-Path $dist "TelemetryTamer-$Version-portable-win-x64.zip"
    Remove-Item $zip -ErrorAction SilentlyContinue
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    $outputs = @($zip)

    if (-not $SkipInstaller) {
        "== Installer (NSIS $nsisVersion)"
        $nsisZip = Join-Path $work "nsis-$nsisVersion.zip"
        # curl, because SourceForge answers PowerShell's own download command with a web page
        # instead of the file.
        curl.exe -fsSL --retry 3 --retry-delay 5 -o $nsisZip $nsisUrl
        if ($LASTEXITCODE -ne 0) { throw "NSIS could not be downloaded (curl exit code $LASTEXITCODE)." }
        $hash = (Get-FileHash $nsisZip -Algorithm SHA256).Hash
        if ($hash -ne $nsisSha256) {
            throw "The NSIS download does not match the expected SHA-256 (got $hash, $((Get-Item $nsisZip).Length) bytes). Not using it."
        }
        Expand-Archive $nsisZip -DestinationPath $work
        $makensis = Join-Path $work "nsis-$nsisVersion\makensis.exe"

        # The license page shows Telemetry Tamer's license and then the third-party notices, so that
        # accepting it also covers the conditions on the Microsoft C runtime code in the program.
        $licensePage = Join-Path $work 'license-page.txt'
        $pageText = (@('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt') | ForEach-Object { ConvertTo-PageText (Join-Path $stage $_) }) -join "`r`n`r`n`r`n"
        if ($pageText -match '[^\x00-\x7F]') { throw 'The license page text must be plain ASCII.' }
        [IO.File]::WriteAllText($licensePage, $pageText + "`r`n", [Text.Encoding]::ASCII)

        $setup = Join-Path $dist "TelemetryTamer-$Version-setup-win-x64.exe"
        & $makensis /V2 /INPUTCHARSET UTF8 "/DVERSION=$Version" "/DVERSION_NUMERIC=$numericVersion" "/DSOURCE=$stage" "/DOUTFILE=$setup" `
            "/DICON=$(Join-Path $root 'assets\app.ico')" "/DLICENSE_PAGE=$licensePage" (Join-Path $root 'installer\TelemetryTamer.nsi')
        if ($LASTEXITCODE -ne 0) { throw 'The installer could not be built.' }
        $outputs += $setup
    }

    "== Checksums"
    $sums = foreach ($file in $outputs) { '{0}  {1}' -f (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $file -Leaf) }
    # LF line endings: sha256sum -c reads a CR as part of the file name.
    [IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), (@($sums) -join "`n") + "`n")

    ""
    "Built into ${dist}:"
    Get-ChildItem $dist | ForEach-Object { '  {0,-48} {1,9:N0} KB' -f $_.Name, ($_.Length / 1KB) }
}
finally {
    dotnet build-server shutdown | Out-Null
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
