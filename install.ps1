param(
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$BuildScript = Join-Path $Root "build.ps1"
$BuiltExe = Join-Path $Root "dist\SpotHush.exe"

if (-not (Test-Path $BuiltExe)) {
    & $BuildScript
}

$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\SpotHush"
if (-not (Test-Path $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}

# Stop existing running instance cleanly if upgrading.
Get-Process -Name "SpotHush" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$TargetExe = Join-Path $InstallDir "SpotHush.exe"
Copy-Item -Path $BuiltExe -Destination $TargetExe -Force

# Enable automatic start with Windows so SpotHush runs silently whenever Spotify opens.
$RunKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Set-ItemProperty -Path $RunKey -Name "SpotHush" -Value "`"$TargetExe`" --autostart"

# Create Start Menu shortcut.
$ProgramsDir = [Environment]::GetFolderPath("Programs")
$ShortcutPath = Join-Path $ProgramsDir "SpotHush.lnk"
$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)
$Shortcut.TargetPath = $TargetExe
$Shortcut.WorkingDirectory = $InstallDir
$Shortcut.Description = "SpotHush — Automatic Spotify Ad Muter"
$Shortcut.IconLocation = "$TargetExe,0"
$Shortcut.Save()

Write-Host ""
Write-Host "SpotHush installed successfully!" -ForegroundColor Green
Write-Host "  App:       $TargetExe"
Write-Host "  Auto-Run:  Enabled (runs silently in system tray on Windows login)"
Write-Host "  Shortcut:  $ShortcutPath"

if (-not $NoLaunch) {
    Start-Process -FilePath $TargetExe -ArgumentList "--minimized"
    Write-Host "  Status:    Running silently in the system tray right now!" -ForegroundColor Cyan
}
