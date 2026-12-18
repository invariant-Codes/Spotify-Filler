$ErrorActionPreference = "Stop"

# Stop running SpotHush process.
Get-Process -Name "SpotHush" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 250

# Remove Windows auto-start entry.
$RunKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Get-ItemProperty -Path $RunKey -Name "SpotHush" -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $RunKey -Name "SpotHush" -Force
}

# Remove Start Menu shortcut.
$ProgramsDir = [Environment]::GetFolderPath("Programs")
$ShortcutPath = Join-Path $ProgramsDir "SpotHush.lnk"
if (Test-Path $ShortcutPath) {
    Remove-Item -Path $ShortcutPath -Force
}

# Remove installed executable folder.
$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\SpotHush"
if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
}

Write-Host "SpotHush has been uninstalled cleanly." -ForegroundColor Green
Write-Host "(Saved stats/config remain in %AppData%\SpotHush if you reinstall later.)"
