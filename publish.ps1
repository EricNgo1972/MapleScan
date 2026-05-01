#!/usr/bin/env pwsh
<#
    Builds MapleScan as a single self-contained Windows x64 .exe and drops it
    into ./dist as MapleScan-{version}.exe. No .NET runtime is required on the
    target machine — staff download one file and double-click it.

    Usage:
        pwsh ./publish.ps1
        # or, from cmd:
        publish.cmd
#>

param(
    [string]$Configuration = 'Release',
    [string]$Runtime       = 'win-x64'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root 'MapleScan/MapleScan.csproj'
$dist = Join-Path $root 'dist'

# Read <Version> from the .csproj so the artifact filename is self-describing.
$xml     = [xml](Get-Content $proj)
$version = ($xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($version)) { $version = '1.0.0' }

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Path $dist | Out-Null

Write-Host "Publishing MapleScan v$version ($Runtime, $Configuration) -> $dist" -ForegroundColor Cyan

# Why these flags:
#   PublishSingleFile=true                       collapse DLLs into the .exe
#   SelfContained=true                           bundle the .NET runtime
#   IncludeNativeLibrariesForSelfExtract=true    PdfSharpCore + Svg.NET ship
#                                                native deps that must unpack
#                                                on first run
#   EnableCompressionInSingleFile=true           ~30% smaller download
#   DebugType=embedded                           keep readable stack traces,
#                                                no loose .pdb to ship
# Trimming is OFF on purpose — WinForms + Svg.NET both use reflection that
# trimming silently breaks; the file-size win isn't worth the runtime crashes.

& dotnet publish $proj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=embedded `
    -p:Version=$version `
    -o $dist `
    --nologo

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

# Drop everything except the .exe — the only file users actually download.
Get-ChildItem $dist -Exclude 'MapleScan.exe' | Remove-Item -Recurse -Force

# Stamp the filename with the version so the download page can serve
# version-pinned URLs side by side with a "latest" alias.
$final = Join-Path $dist "MapleScan-$version.exe"
Move-Item (Join-Path $dist 'MapleScan.exe') $final -Force

# Report size + SHA-256 so the user can post both on the download page —
# integrity check + "what am I about to download" reassurance.
$info = Get-Item $final
$hash = (Get-FileHash $final -Algorithm SHA256).Hash.ToLowerInvariant()
$mb   = [math]::Round($info.Length / 1MB, 1)

Write-Host ''
Write-Host "Built:    $($info.FullName)" -ForegroundColor Green
Write-Host "Size:     $mb MB"
Write-Host "SHA-256:  $hash"
