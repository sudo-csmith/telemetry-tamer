# Installs, uses and uninstalls the built installer, and checks every trace it leaves.
#   pwsh tools/test-installer.ps1 -Setup dist/TelemetryTamer-<version>-setup-win-x64.exe
#
# It runs only on GitHub's build machines, which are thrown away afterwards: anywhere else it would
# replace a real installation and remove its settings.
param([Parameter(Mandatory)][string]$Setup)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'This test installs and removes Telemetry Tamer. It only runs on GitHub''s build machines.' }

$script:failed = 0
function Check([string]$name, [bool]$ok) {
    if ($ok) { "  PASS  $name" } else { "  FAIL  $name"; $script:failed++ }
}

$dir = Join-Path $env:LOCALAPPDATA 'Programs\TelemetryTamer'
$exe = Join-Path $dir 'TelemetryTamer.exe'
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Telemetry Tamer.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$approvedKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TelemetryTamer'
$settingsKey = 'HKCU:\Software\TelemetryTamer'
$logFolder = Join-Path $env:LOCALAPPDATA 'TelemetryTamer'

function Get-Value($key, $name) { (Get-ItemProperty -Path $key -Name $name -ErrorAction SilentlyContinue).$name }

function Install([string[]]$arguments) {
    $p = Start-Process -FilePath $Setup -ArgumentList $arguments -Wait -PassThru
    Check "installer finished ($($arguments -join ' '))" ($p.ExitCode -eq 0)
}

function Uninstall([string[]]$arguments) {
    # The uninstaller copies itself to a temporary folder and runs from there, so wait for the folder to go.
    Start-Process -FilePath (Join-Path $dir 'Uninstall.exe') -ArgumentList $arguments -Wait
    $deadline = (Get-Date).AddSeconds(60)
    while ((Test-Path $dir) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
}

function Check-Removed {
    Check 'program folder removed' (-not (Test-Path $dir))
    Check 'Start menu shortcut removed' (-not (Test-Path $link))
    Check 'startup entry removed' ($null -eq (Get-Value $runKey 'TelemetryTamer'))
    Check 'startup switch record removed' ($null -eq (Get-Value $approvedKey 'TelemetryTamer'))
    Check 'Settings > Apps entry removed' (-not (Test-Path $uninstallKey))
}

"== 1. Install with the default choices"
Install @('/S')
Check 'program installed' (Test-Path $exe)
foreach ($f in 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt', 'dotnet-LICENSE.txt', 'dotnet-THIRD-PARTY-NOTICES.txt', 'Uninstall.exe') {
    Check "$f installed" (Test-Path (Join-Path $dir $f))
}
Check 'Start menu shortcut' (Test-Path $link)
Check 'startup entry points at the program' ((Get-Value $runKey 'TelemetryTamer') -eq "`"$exe`" --tray")
Check 'Settings > Apps entry' ((Get-Value $uninstallKey 'DisplayName') -eq 'Telemetry Tamer')
Check 'the app will not ask about startup again' ((Get-Value $settingsKey 'StartupAsked') -eq 1)
Check 'nothing written outside the user profile' (-not (Test-Path 'HKLM:\SOFTWARE\TelemetryTamer'))

"== 2. The installed program works"
$report = Join-Path $env:RUNNER_TEMP 'report.json'
$p = Start-Process -FilePath $exe -ArgumentList '--report', $report -Wait -PassThru
Check 'scan ran (exit code 0 or 2)' ($p.ExitCode -in 0, 2)
Check 'scan covered every check' (@((Get-Content $report -Raw | ConvertFrom-Json).checks).Count -ge 80)

"== 3. Uninstall, keeping the app's own data"
Uninstall @('/S')
Check-Removed
Check 'settings kept (silent uninstall keeps them)' (Test-Path $settingsKey)

"== 4. Install without startup, then remove the app's data"
Install @('/S', '/NOSTARTUP')
Check 'no startup entry with /NOSTARTUP' ($null -eq (Get-Value $runKey 'TelemetryTamer'))
# Undo data like a real user's: a log, and undo data for an administrator change. The build machine
# runs elevated, so --remove-data can delete the HKLM part without a prompt.
New-Item -ItemType Directory -Force -Path $logFolder | Out-Null
Set-Content -Path (Join-Path $logFolder 'TelemetryTamer.log') -Value 'test'
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$adminUndo = "HKLM:\SOFTWARE\TelemetryTamer\Undo\$sid\test.check"
New-Item -Path $adminUndo -Force | Out-Null
Set-ItemProperty -Path $adminUndo -Name 'reg|HKLM|N|SOFTWARE\Test|Value' -Value 'missing'
$p = Start-Process -FilePath $exe -ArgumentList '--remove-data', '--dry-run' -Wait -PassThru
Check 'dry run removes nothing' ($p.ExitCode -eq 0 -and (Test-Path $settingsKey) -and (Test-Path $logFolder) -and (Test-Path $adminUndo))
$p = Start-Process -FilePath $exe -ArgumentList '--remove-data' -Wait -PassThru
Check 'data removal finished (exit code 0)' ($p.ExitCode -eq 0)
Check 'settings and undo data removed' (-not (Test-Path $settingsKey))
Check 'log removed' (-not (Test-Path $logFolder))
Check 'administrator undo data removed, and the empty key with it' (-not (Test-Path 'HKLM:\SOFTWARE\TelemetryTamer'))

"== 5. Uninstall with /REMOVEDATA"
Set-ItemProperty -Path (New-Item -Path $settingsKey -Force).PSPath -Name 'Profile' -Value 'Balanced'
Uninstall @('/S', '/REMOVEDATA')
Check-Removed
Check 'settings removed with /REMOVEDATA' (-not (Test-Path $settingsKey))

""
if ($script:failed) { throw "$script:failed installer check(s) failed." }
"All installer checks passed."
