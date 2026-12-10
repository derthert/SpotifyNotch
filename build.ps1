# Builds the release package: dist/SpotifyNotch-win-x64.zip

param([string] $Version)

$ErrorActionPreference = 'Stop'
$versionArg = if ($Version) { "-p:Version=$($Version.TrimStart('v'))" } else { $null }
$root    = $PSScriptRoot
$out     = Join-Path $root 'dist'
$staging = Join-Path $out 'staging'

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $staging 'app'), (Join-Path $staging 'bin') | Out-Null

dotnet publish (Join-Path $root 'src\SpotifyNotch.csproj') -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=none $versionArg -o (Join-Path $staging 'app')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

Copy-Item (Join-Path $root 'scripts\spotifynotch.cmd'), (Join-Path $root 'scripts\spotifynotch.ps1') (Join-Path $staging 'bin')

$zip = Join-Path $out 'SpotifyNotch-win-x64.zip'
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip
Remove-Item $staging -Recurse -Force
Write-Host "Package ready: $zip" -ForegroundColor Green
