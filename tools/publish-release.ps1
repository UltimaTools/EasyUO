# Copyright (c) 2026 credzba.
# This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

# Builds the NeoEzUO release package:
#
#   artifacts/NeoEzUO-<version>-win64/        unzipped, ready to run
#   artifacts/NeoEzUO-<version>-win64.zip     the release download
#   artifacts/NeoEzUO-<version>-win64.zip.sha256
#
# The three WinForms apps are self-contained win-x64; uo.dll is the NativeAOT
# shared library with the Pascal export names. Tests run first unless -SkipTests
# is passed. Nothing from tests/fixtures or the UO client data is included.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1 -Version 0.1.0

param(
    [string] $Version = '0.1.0',
    [string] $OutputRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'),
    [switch] $SkipTests
)

$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^\d+\.\d+\.\d+([-.+][0-9A-Za-z.-]+)?$') {
    throw "publish-release: '$Version' is not a release version (expected e.g. 0.1.0)"
}

$root = Split-Path $PSScriptRoot -Parent
if (-not [System.IO.Path]::IsPathRooted($OutputRoot)) {
    $OutputRoot = Join-Path $root $OutputRoot
}

$packageName = "NeoEzUO-$Version-win64"
$packageDir  = Join-Path $OutputRoot $packageName
$zipPath     = Join-Path $OutputRoot "$packageName.zip"
$hashPath    = "$zipPath.sha256"
$aotDir      = Join-Path $OutputRoot '_uo-aot'

function Invoke-DotNet {
    param([string[]] $Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed ($LASTEXITCODE)"
    }
}

Push-Location $root
try {
    # Start from a clean package; never let an old publish leak into the zip.
    foreach ($path in @($packageDir, $zipPath, $hashPath, $aotDir)) {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }
    New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

    if (-not $SkipTests) {
        Invoke-DotNet @(
            'test', 'EasyUO.sln', '-c', 'Release',
            '-p:Platform=x64', "-p:NeoEzUOReleaseVersion=$Version"
        )
    }

    $publishCommon = @(
        '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-p:Platform=x64', "-p:Version=$Version",
        "-p:NeoEzUOReleaseVersion=$Version",
        '-p:DebugType=None', '-p:DebugSymbols=false'
    )

    foreach ($project in @(
        'src/EasyUO.App/EasyUO.App.csproj',
        'src/EasyUO.MenuDesigner/EasyUO.MenuDesigner.csproj',
        'src/EasyUO.Updater/EasyUO.Updater.csproj'
    )) {
        $arguments = @('publish', $project) + $publishCommon + @('-o', $packageDir)
        Invoke-DotNet $arguments
    }

    # uo.dll is published on its own so none of the AOT intermediate files
    # (import library, symbols, object files) reach the package.
    Invoke-DotNet @(
        'publish', 'src/EasyUO.UoDll/EasyUO.UoDll.csproj',
        '-c', 'Release', '-r', 'win-x64',
        '-p:Platform=x64', '-p:PublishAot=true',
        "-p:Version=$Version", "-p:NeoEzUOReleaseVersion=$Version",
        '-o', $aotDir
    )

    $uoDll = Join-Path $aotDir 'uo.dll'
    if (-not (Test-Path -LiteralPath $uoDll)) {
        throw "publish-release: NativeAOT publish did not produce $uoDll"
    }
    Copy-Item -LiteralPath $uoDll -Destination (Join-Path $packageDir 'uo.dll')

    # The offline help the Help menu opens, plus the notices every binary
    # distribution must reproduce.
    foreach ($name in @(
        'README.md',
        'LICENSE',
        'NOTICE',
        'THIRD-PARTY-NOTICES.md',
        'PORTING.md',
        'CHANGELOG.md'
    )) {
        Copy-Item -LiteralPath (Join-Path $root $name) -Destination $packageDir
    }
    Copy-Item -LiteralPath (Join-Path $root 'docs') `
        -Destination (Join-Path $packageDir 'docs') -Recurse
    Copy-Item -LiteralPath (Join-Path $root 'licenses') `
        -Destination (Join-Path $packageDir 'licenses') -Recurse

    foreach ($required in @(
        'NeoEzUO.exe', 'NeoEzUOMenuDesigner.exe', 'NeoEzUOUpdtr.exe', 'uo.dll',
        'licenses\EasyUO-Reforged-LICENSE.txt',
        'licenses\ClassicUO-LICENSE.txt',
        'licenses\dotnet-LICENSE.txt'
    )) {
        $path = Join-Path $packageDir $required
        if (-not (Test-Path -LiteralPath $path) -or (Get-Item -LiteralPath $path).Length -eq 0) {
            throw "publish-release: $required is missing or empty"
        }
    }

    # Test fixtures contain UO client data and recordings. They are development
    # material, not something NeoEzUO has the right to redistribute.
    $forbidden = Get-ChildItem -LiteralPath $packageDir -Recurse -File |
        Where-Object {
            $relative = $_.FullName.Substring($packageDir.Length + 1)
            $_.Extension -in @('.mul', '.uop') -or $relative -match '^tests\\'
        }
    if ($forbidden) {
        throw "publish-release: development fixtures leaked into the package: $($forbidden.FullName -join ', ')"
    }

    # Load the published uo.dll the way an external caller does.
    & (Join-Path $PSScriptRoot 'uo-dll-smoke.ps1') -Path (Join-Path $packageDir 'uo.dll')
    if ($LASTEXITCODE -ne 0) {
        throw "publish-release: uo.dll smoke test failed ($LASTEXITCODE)"
    }

    # SHA-256 manifest for the extracted files. Paths use '/' so the file also
    # works with sha256sum on Linux/macOS.
    $sumPath = Join-Path $packageDir 'SHA256SUMS.txt'
    $entries = Get-ChildItem -LiteralPath $packageDir -Recurse -File |
        Where-Object { $_.FullName -ne $sumPath } |
        ForEach-Object {
            [pscustomobject]@{
                FullName = $_.FullName
                Relative = $_.FullName.Substring($packageDir.Length + 1).Replace('\', '/')
            }
        } |
        Sort-Object Relative

    $lines = foreach ($entry in $entries) {
        $hash = (Get-FileHash -LiteralPath $entry.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($entry.Relative)"
    }
    Set-Content -LiteralPath $sumPath -Value $lines -Encoding Ascii

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $packageDir,
        $zipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $true)

    $zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath $hashPath `
        -Value "$zipHash  $packageName.zip" -Encoding Ascii

    Write-Host ''
    Write-Host "Package:  $packageDir"
    Write-Host "Zip:      $zipPath"
    Write-Host "SHA-256:  $hashPath"
}
finally {
    Pop-Location
}
