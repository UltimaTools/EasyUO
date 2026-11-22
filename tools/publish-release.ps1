# Builds the three WinForms executables into one folder for a live-client test.
#
# uo.dll is a NativeAOT shared library with the Pascal export names, so it ships
# next to the executables. tools/uo-dll-smoke.ps1 loads it and exercises the ABI.

param(
    [string] $Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\publish-live')
)

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    dotnet publish 'src/EasyUO.App/EasyUO.App.csproj' `
        -c Release -r win-x64 --self-contained false `
        -p:Platform=x64 -o $Output

    dotnet publish 'src/EasyUO.MenuDesigner/EasyUO.MenuDesigner.csproj' `
        -c Release -r win-x64 --self-contained false `
        -p:Platform=x64 -o $Output

    dotnet publish 'src/EasyUO.Updater/EasyUO.Updater.csproj' `
        -c Release -r win-x64 --self-contained false `
        -p:Platform=x64 -o $Output

    dotnet publish 'src/EasyUO.UoDll/EasyUO.UoDll.csproj' `
        -c Release -r win-x64 `
        -p:Platform=x64 -p:PublishAot=true -o $Output

    Write-Host "Published EasyUO.exe, EUOMenuDesigner.exe, EUOUpdtr.exe and uo.dll to $Output"
}
finally {
    Pop-Location
}
