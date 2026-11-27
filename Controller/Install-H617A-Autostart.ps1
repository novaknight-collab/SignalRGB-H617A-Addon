param(
    [switch]$Remove
)

$ErrorActionPreference = "Stop"
$exePath = Join-Path $PSScriptRoot "H617AController.exe"
$startupFolder = [Environment]::GetFolderPath([System.Environment+SpecialFolder]::Startup)
$shortcutPath = Join-Path $startupFolder "H617AController.lnk"

if ($Remove) {
    if (Test-Path $shortcutPath) {
        Remove-Item -LiteralPath $shortcutPath -Force
        Write-Host "H617AController has been removed from Windows startup."
    }
    else {
        Write-Host "No H617AController startup shortcut was found."
    }
    exit 0
}

if (-not (Test-Path $exePath)) {
    throw "H617AController.exe was not found beside this script. Extract the complete build ZIP first."
}

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exePath
$shortcut.WorkingDirectory = $PSScriptRoot
$shortcut.Description = "Connects to the Govee H617A and receives SignalRGB lighting data."
$shortcut.IconLocation = "$exePath,0"
$shortcut.Save()

Write-Host "Automatic startup is installed."
Write-Host "H617AController will launch when you sign in to Windows."
Write-Host "The controller will discover and connect to the H617A automatically."
Write-Host "To remove it later, run this script again with -Remove."
