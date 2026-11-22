# Loads the built uo.dll the way an external caller does and exercises the ABI's first path:
# Version, Open, Query(GetCommands), Execute(Get AR), Close. Run after publishing the
# NativeAOT library, e.g.:
#   dotnet publish src/EasyUO.UoDll -c Release -r win-x64 -p:Platform=x64 -p:PublishAot=true -o artifacts/publish-uo
#   tools/uo-dll-smoke.ps1 -Path artifacts/publish-uo/uo.dll

param(
    [string] $Path = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\publish-uo\uo.dll')
)

$ErrorActionPreference = 'Stop'
$full = (Resolve-Path $Path).Path

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class UoSmoke
{
    const string Dll = @"$full";

    [DllImport(Dll, EntryPoint = "_UOVersion@0", CallingConvention = CallingConvention.StdCall)]
    public static extern int Version();

    [DllImport(Dll, EntryPoint = "_UOOpen@0", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr Open();

    [DllImport(Dll, EntryPoint = "_UOClose@4", CallingConvention = CallingConvention.StdCall)]
    public static extern void Close(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOPushStrVal@8", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern void PushStrVal(IntPtr handle, string value);

    [DllImport(Dll, EntryPoint = "_UOQuery@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int Query(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOExecute@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int Execute(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOGetTop@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetTop(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOSetTop@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void SetTop(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetInteger@8", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetInteger(IntPtr handle, int index);
}
"@

$version = [UoSmoke]::Version()
if ($version -ne 3) { throw "Version: expected 3, got $version" }

$handle = [UoSmoke]::Open()
if ($handle -eq [IntPtr]::Zero) { throw 'Open returned no handle' }

try {
    [UoSmoke]::PushStrVal($handle, 'GetCommands')
    if ([UoSmoke]::Query($handle) -ne 0) { throw 'Query(GetCommands) failed' }
    $commands = [UoSmoke]::GetTop($handle)
    if ($commands -lt 5) { throw "GetCommands: expected at least 5, got $commands" }

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'Get')
    [UoSmoke]::PushStrVal($handle, 'AR')
    if ([UoSmoke]::Execute($handle) -ne 0) { throw 'Execute(Get AR) failed' }
    if ([UoSmoke]::GetTop($handle) -ne 1) { throw 'Execute(Get AR) did not push one value' }

    Write-Output "uo.dll: Version=$version, Query commands=$commands, Get AR=$([UoSmoke]::GetInteger($handle, 1))"
}
finally {
    [UoSmoke]::Close($handle)
}
