# irm https://raw.githubusercontent.com/derthert/SpotifyNotch/main/install.ps1 | iex
# Optional: SPOTIFYNOTCH_NO_AUTOSTART=1, SPOTIFYNOTCH_ZIP=<local zip>

& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference    = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $Repo       = 'derthert/SpotifyNotch'
    $Asset      = 'SpotifyNotch-win-x64.zip'
    $InstallDir = Join-Path $env:LOCALAPPDATA 'SpotifyNotch'
    $AppDir     = Join-Path $InstallDir 'app'
    $BinDir     = Join-Path $InstallDir 'bin'
    $Exe        = Join-Path $AppDir 'SpotifyNotch.exe'
    $RunKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

    function Step($msg) { Write-Host "  -> $msg" -ForegroundColor Cyan }
    function Ok($msg)   { Write-Host "  [+] $msg" -ForegroundColor Green }
    function Fail($msg) { Write-Host "  [x] $msg" -ForegroundColor Red; throw $msg }

    Write-Host ''
    Write-Host '  Installing SpotifyNotch' -ForegroundColor White
    Write-Host '  -----------------------' -ForegroundColor DarkGray

    if ([Environment]::OSVersion.Version.Build -lt 19041) {
        Fail 'Windows 10 (2004) or newer is required.'
    }

    Step 'Checking for the .NET 8 Desktop Runtime'
    $hasRuntime = $false
    try {
        $runtimes = & dotnet --list-runtimes 2>$null
        $hasRuntime = [bool]($runtimes | Select-String 'Microsoft\.WindowsDesktop\.App 8\.')
    } catch { }

    if (-not $hasRuntime) {
        Step 'Installing the .NET 8 Desktop Runtime (one time)'
        $installed = $false
        if (Get-Command winget -ErrorAction SilentlyContinue) {
            winget install --id Microsoft.DotNet.DesktopRuntime.8 -e --silent --accept-source-agreements --accept-package-agreements | Out-Null
            $installed = ($LASTEXITCODE -eq 0)
        }
        if (-not $installed) {
            $rt = Join-Path $env:TEMP 'windowsdesktop-runtime-8-win-x64.exe'
            Invoke-WebRequest 'https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe' -OutFile $rt -UseBasicParsing
            Start-Process $rt -ArgumentList '/install', '/quiet', '/norestart' -Wait
            Remove-Item $rt -ErrorAction SilentlyContinue
        }
        Ok '.NET 8 Desktop Runtime is ready'
    } else {
        Ok '.NET 8 Desktop Runtime is already installed'
    }

    $wasAutostart = [bool](Get-ItemProperty -Path $RunKey -Name 'SpotifyNotch' -ErrorAction SilentlyContinue)
    Get-Process -Name 'SpotifyNotch' -ErrorAction SilentlyContinue | ForEach-Object {
        $_ | Stop-Process -Force
        $_ | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    }

    $zip = $env:SPOTIFYNOTCH_ZIP
    $tempZip = $null
    if (-not $zip) {
        Step 'Downloading the latest release'
        $tempZip = Join-Path $env:TEMP $Asset
        Invoke-WebRequest "https://github.com/$Repo/releases/latest/download/$Asset" -OutFile $tempZip -UseBasicParsing
        $zip = $tempZip
    }

    Step "Installing to $InstallDir"
    if (Test-Path $AppDir) { Remove-Item $AppDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    Expand-Archive -Path $zip -DestinationPath $InstallDir -Force
    if ($tempZip) { Remove-Item $tempZip -ErrorAction SilentlyContinue }
    if (-not (Test-Path $Exe)) { Fail 'SpotifyNotch.exe was not found in the package.' }
    Ok 'Files copied'

    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $parts = @(); if ($userPath) { $parts = $userPath.Split(';') | Where-Object { $_ } }
    if ($parts -notcontains $BinDir) {
        [Environment]::SetEnvironmentVariable('Path', (($parts + $BinDir) -join ';'), 'User')
    }
    if (($env:Path.Split(';')) -notcontains $BinDir) { $env:Path = "$env:Path;$BinDir" }
    Ok 'Added the `spotifynotch` command'

    # Updates keep the previous autostart choice
    $keep = $env:SPOTIFYNOTCH_KEEP_AUTOSTART -eq '1'
    $enable = if ($keep) { $wasAutostart } else { $env:SPOTIFYNOTCH_NO_AUTOSTART -ne '1' }
    if ($enable) {
        New-ItemProperty -Path $RunKey -Name 'SpotifyNotch' -Value "`"$Exe`"" -PropertyType String -Force | Out-Null
        Ok 'Will start automatically with Windows'
    } else {
        Remove-ItemProperty -Path $RunKey -Name 'SpotifyNotch' -ErrorAction SilentlyContinue
    }

    Start-Process -FilePath $Exe
    $ver = (Get-Item $Exe).VersionInfo.ProductVersion
    Ok "SpotifyNotch $ver is running"

    Write-Host ''
    Write-Host '  Commands (open a new terminal):' -ForegroundColor White
    Write-Host '    spotifynotch status          show status'
    Write-Host '    spotifynotch autostart off   do not start with Windows'
    Write-Host '    spotifynotch update          update to the latest release'
    Write-Host '    spotifynotch uninstall       remove the app'
    Write-Host '    spotifynotch help            all commands'
    Write-Host ''
}
