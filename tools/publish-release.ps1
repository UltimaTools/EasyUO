# Builds the three WinForms executables into one folder for a live-client test.
#
# uo.dll is deliberately not included yet: the managed EasyUO.UoDll project is
# not a native library, and the NativeAOT export surface is still to come. Putting
# a managed uo.dll next to the app would invite a caller to load something that
# cannot satisfy the C ABI.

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

    Write-Host "Published EasyUO.exe, EUOMenuDesigner.exe and EUOUpdtr.exe to $Output"
}
finally {
    Pop-Location
}
