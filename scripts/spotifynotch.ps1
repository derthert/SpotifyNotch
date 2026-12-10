# Usage: spotifynotch <command> [option]

param(
    [Parameter(Position = 0)] [string] $Command = 'help',
    [Parameter(Position = 1)] [string] $Option
)

$ErrorActionPreference = 'Stop'

$Repo       = 'derthert/SpotifyNotch'
$Root       = Split-Path $PSScriptRoot -Parent
$Exe        = Join-Path $Root 'app\SpotifyNotch.exe'
$BinDir     = $PSScriptRoot
$RunKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$RunName    = 'SpotifyNotch'
$InstallUrl = "https://raw.githubusercontent.com/$Repo/main/install.ps1"

function Write-Ok($msg)   { Write-Host "  [+] $msg" -ForegroundColor Green }
function Write-Info($msg) { Write-Host "  [i] $msg" -ForegroundColor Cyan }
function Write-Warn($msg) { Write-Host "  [!] $msg" -ForegroundColor Yellow }

function Get-NotchProcess {
    Get-Process -Name 'SpotifyNotch' -ErrorAction SilentlyContinue
}

function Test-Autostart {
    [bool](Get-ItemProperty -Path $RunKey -Name $RunName -ErrorAction SilentlyContinue)
}

function Start-Notch {
    if (Get-NotchProcess) { Write-Info 'SpotifyNotch is already running.'; return }
    if (-not (Test-Path $Exe)) { Write-Warn "App not found: $Exe"; exit 1 }
    Start-Process -FilePath $Exe
    Write-Ok 'SpotifyNotch started.'
}

function Stop-Notch {
    $p = Get-NotchProcess
    if (-not $p) { Write-Info 'SpotifyNotch is not running.'; return }
    $p | Stop-Process -Force
    $p | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    Write-Ok 'SpotifyNotch stopped.'
}

function Set-Autostart([string]$state) {
    switch ($state) {
        'on' {
            New-ItemProperty -Path $RunKey -Name $RunName -Value "`"$Exe`"" -PropertyType String -Force | Out-Null
            Write-Ok 'Autostart is ON: SpotifyNotch will start with Windows.'
        }
        'off' {
            Remove-ItemProperty -Path $RunKey -Name $RunName -ErrorAction SilentlyContinue
            Write-Ok 'Autostart is OFF.'
        }
        default {
            $s = if (Test-Autostart) { 'ON' } else { 'OFF' }
            Write-Info "Autostart: $s"
        }
    }
}

function Show-Status {
    $running = if (Get-NotchProcess) { 'running' } else { 'stopped' }
    $auto    = if (Test-Autostart) { 'on' } else { 'off' }
    $ver     = if (Test-Path $Exe) { (Get-Item $Exe).VersionInfo.ProductVersion } else { '-' }
    Write-Host ''
    Write-Host '  SpotifyNotch' -ForegroundColor White
    Write-Host "  Version     : $ver"
    Write-Host "  Status      : $running"
    Write-Host "  Autostart   : $auto"
    Write-Host "  Install dir : $Root"
    Write-Host ''
}

function Remove-FromUserPath([string]$dir) {
    $path = [Environment]::GetEnvironmentVariable('Path', 'User')
    if (-not $path) { return }
    $parts = $path.Split(';') | Where-Object { $_ -and ($_.TrimEnd('\') -ne $dir.TrimEnd('\')) }
    [Environment]::SetEnvironmentVariable('Path', ($parts -join ';'), 'User')
}

function Uninstall-Notch {
    Stop-Notch
    Remove-ItemProperty -Path $RunKey -Name $RunName -ErrorAction SilentlyContinue
    Remove-FromUserPath $BinDir
    # This script runs from the install dir, so delete it after a short delay
    Start-Process -FilePath 'cmd.exe' -ArgumentList "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q `"$Root`"" -WindowStyle Hidden
    Write-Ok 'SpotifyNotch has been uninstalled.'
}

function Show-Help {
    Write-Host @'

  SpotifyNotch - a Dynamic Island for Spotify at the top of your screen

  Usage: spotifynotch <command>

    start             Start the app
    stop              Stop the app
    restart           Restart the app
    status            Show version, running state and autostart
    autostart on      Start with Windows
    autostart off     Do not start with Windows
    autostart         Show autostart state
    update            Update to the latest release
    uninstall         Remove the app completely
    version           Print the version
    help              Show this help

'@
}

switch ($Command.ToLower()) {
    'start'     { Start-Notch }
    'stop'      { Stop-Notch }
    'restart'   { Stop-Notch; Start-Notch }
    'status'    { Show-Status }
    'autostart' { Set-Autostart ($Option + '').ToLower() }
    'update'    {
        Write-Info 'Downloading the latest release...'
        $env:SPOTIFYNOTCH_KEEP_AUTOSTART = '1'
        Invoke-RestMethod $InstallUrl | Invoke-Expression
    }
    'uninstall' { Uninstall-Notch }
    'version'   { if (Test-Path $Exe) { (Get-Item $Exe).VersionInfo.ProductVersion } }
    { $_ -in 'help', '-h', '--help', '/?' } { Show-Help }
    default     { Write-Warn "Unknown command: $Command"; Show-Help; exit 1 }
}
