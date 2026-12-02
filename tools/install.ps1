# Installs a copy built from source (tools\publish.ps1) for the current user, without administrator
# rights, and starts it. Downloaded releases come with an installer instead; see the README.
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1                         install or update
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1 -Uninstall              remove it, keep its data
#   powershell -ExecutionPolicy Bypass -File tools\install.ps1 -Uninstall -RemoveData  remove it and its data
#
# The app asks on its first start whether it should start with Windows.
param([switch]$Uninstall, [switch]$RemoveData)

$ErrorActionPreference = 'Stop'
$root   = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'publish\TelemetryTamer.exe'
$target = Join-Path $env:LOCALAPPDATA 'Programs\TelemetryTamer'
$exe    = Join-Path $target 'TelemetryTamer.exe'
$link   = Join-Path ([Environment]::GetFolderPath('Programs')) 'Telemetry Tamer.lnk'

# Ask a running copy to close, so it can remove its icon. Whatever is left is stopped oldest first:
# the oldest process is the guard, and stopping it first means it cannot restart the other one.
if (Get-Process TelemetryTamer -ErrorAction SilentlyContinue) {
    if (Test-Path $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -Wait }
    Get-Process TelemetryTamer -ErrorAction SilentlyContinue | Sort-Object StartTime | Stop-Process -Force
    Start-Sleep -Milliseconds 300
}

if ($Uninstall) {
    # The app removes its own data, startup entry included; it asks for administrator approval only
    # if there is undo data from changes made with administrator rights.
    if ($RemoveData -and (Test-Path $exe)) { Start-Process -FilePath $exe -ArgumentList '--remove-data' -Wait }
    Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'TelemetryTamer' -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name 'TelemetryTamer' -ErrorAction SilentlyContinue
    Remove-Item $target -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $link -ErrorAction SilentlyContinue
    if ($RemoveData) { 'Removed, with its settings, undo data and log. Settings it fixed stay as they are.' }
    else { 'Removed. Its settings and undo data are kept (HKCU\Software\TelemetryTamer), so fixes can still be undone after a reinstall; use -RemoveData to remove them too.' }
    return
}

if (-not (Test-Path $source)) { throw "Build it first: tools\publish.ps1 (missing $source)" }
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item $source $exe -Force

# Start menu shortcut.
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($link)
$shortcut.TargetPath = $exe
$shortcut.Description = 'Watches Windows telemetry and privacy settings'
$shortcut.Save()

Start-Process -FilePath $exe
"Installed to $exe and started. Look for the shield in the notification area."
