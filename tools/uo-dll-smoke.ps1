# Copyright (c) 2026 credzba.
# This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

# Loads the built uo.dll the way an external caller does and exercises the ABI:
# Version/Open/Close, Query, Execute, every value type on the stack, the marker, and the
# string pointer/count forms. Run after publishing the NativeAOT library, e.g.:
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

    [DllImport(Dll, EntryPoint = "_UOQuery@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int Query(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOExecute@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int Execute(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOGetTop@4", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetTop(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOInsert@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void Insert(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetType@8", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetType(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOPushNil@4", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushNil(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOPushBoolean@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushBoolean(IntPtr handle, int value);

    [DllImport(Dll, EntryPoint = "_UOPushPointer@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushPointer(IntPtr handle, IntPtr value);

    [DllImport(Dll, EntryPoint = "_UOPushPtrOrNil@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushPtrOrNil(IntPtr handle, IntPtr value);

    [DllImport(Dll, EntryPoint = "_UOPushInteger@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushInteger(IntPtr handle, int value);

    [DllImport(Dll, EntryPoint = "_UOPushDouble@12", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushDouble(IntPtr handle, double value);

    [DllImport(Dll, EntryPoint = "_UOPushStrRef@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushStrRef(IntPtr handle, IntPtr value);

    [DllImport(Dll, EntryPoint = "_UOPushStrVal@8", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern void PushStrVal(IntPtr handle, string value);

    [DllImport(Dll, EntryPoint = "_UOPushLStrRef@12", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushLStrRef(IntPtr handle, IntPtr value, int length);

    [DllImport(Dll, EntryPoint = "_UOPushLStrVal@12", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern void PushLStrVal(IntPtr handle, string value, int length);

    [DllImport(Dll, EntryPoint = "_UOPushValue@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void PushValue(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetBoolean@8", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetBoolean(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetPointer@8", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr GetPointer(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetInteger@8", CallingConvention = CallingConvention.StdCall)]
    public static extern int GetInteger(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetDouble@8", CallingConvention = CallingConvention.StdCall)]
    public static extern double GetDouble(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetString@8", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr GetString(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOGetLString@12", CallingConvention = CallingConvention.StdCall)]
    public static extern IntPtr GetLString(IntPtr handle, int index, ref int length);

    [DllImport(Dll, EntryPoint = "_UORemove@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void Remove(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOSetTop@8", CallingConvention = CallingConvention.StdCall)]
    public static extern void SetTop(IntPtr handle, int index);

    [DllImport(Dll, EntryPoint = "_UOMark@4", CallingConvention = CallingConvention.StdCall)]
    public static extern void Mark(IntPtr handle);

    [DllImport(Dll, EntryPoint = "_UOClean@4", CallingConvention = CallingConvention.StdCall)]
    public static extern void Clean(IntPtr handle);
}
"@

function Assert-That($condition, $message) {
    if (-not $condition) { throw $message }
}

function Text([IntPtr] $pointer) {
    if ($pointer -eq [IntPtr]::Zero) { return '' }
    return [Runtime.InteropServices.Marshal]::PtrToStringAnsi($pointer)
}

function TextN([IntPtr] $pointer, [int] $length) {
    if ($pointer -eq [IntPtr]::Zero) { return '' }
    return [Runtime.InteropServices.Marshal]::PtrToStringAnsi($pointer, $length)
}

$version = [UoSmoke]::Version()
Assert-That ($version -eq 3) "Version: expected 3, got $version"

$handle = [UoSmoke]::Open()
Assert-That ($handle -ne [IntPtr]::Zero) 'Open returned no handle'

try {
    # Query and Execute.
    [UoSmoke]::PushStrVal($handle, 'GetCommands')
    Assert-That ([UoSmoke]::Query($handle) -eq 0) 'Query(GetCommands) failed'
    $commands = [UoSmoke]::GetTop($handle)
    Assert-That ($commands -ge 5) "GetCommands: expected at least 5, got $commands"

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'GetError')
    [UoSmoke]::PushInteger($handle, -1)
    Assert-That ([UoSmoke]::Query($handle) -eq 0) 'Query(GetError) failed'
    Assert-That ((Text ([UoSmoke]::GetString($handle, 1))) -eq 'ERR_NOTFOUND') 'GetError text'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'GetInit')
    Assert-That ([UoSmoke]::Query($handle) -eq 0) 'Query(GetInit) failed'
    $init = Text ([UoSmoke]::GetString($handle, 1))
    Assert-That ($init.StartsWith(' local exec')) 'GetInit text'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'Type')
    [UoSmoke]::PushStrVal($handle, 'AR')
    Assert-That ([UoSmoke]::Execute($handle) -eq 0) 'Execute(Type AR) failed'
    Assert-That ([UoSmoke]::GetInteger($handle, 1) -eq 1) 'Type AR kind'
    Assert-That ((Text ([UoSmoke]::GetString($handle, 2))) -eq 'n') 'Type AR mask'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'Get')
    [UoSmoke]::PushStrVal($handle, 'AR')
    Assert-That ([UoSmoke]::Execute($handle) -eq 0) 'Execute(Get AR) failed'
    Assert-That ([UoSmoke]::GetTop($handle) -eq 1) 'Get AR top'

    # Every value type, index translation, and the marker.
    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushInteger($handle, 42)
    Assert-That ([UoSmoke]::GetInteger($handle, 1) -eq 42) 'integer'
    Assert-That ([UoSmoke]::GetInteger($handle, -1) -eq 42) 'negative index'

    [UoSmoke]::PushDouble($handle, 3.5)
    Assert-That ([UoSmoke]::GetDouble($handle, 2) -eq 3.5) 'double'

    [UoSmoke]::PushBoolean($handle, 1)
    Assert-That ([UoSmoke]::GetBoolean($handle, 3) -eq -1) 'boolean true is -1'

    [UoSmoke]::PushNil($handle)
    Assert-That ([UoSmoke]::GetType($handle, 4) -eq 0) 'nil type'

    [UoSmoke]::PushPointer($handle, [IntPtr]0x1234)
    Assert-That ([UoSmoke]::GetPointer($handle, 5) -eq [IntPtr]0x1234) 'pointer'
    Assert-That ([UoSmoke]::GetType($handle, 5) -eq 2) 'pointer type'

    [UoSmoke]::PushPtrOrNil($handle, [IntPtr]::Zero)
    Assert-That ([UoSmoke]::GetType($handle, 6) -eq 0) 'ptr-or-nil zero'

    [UoSmoke]::PushValue($handle, 1)
    Assert-That ([UoSmoke]::GetInteger($handle, 7) -eq 42) 'PushValue'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushStrVal($handle, 'hello')
    Assert-That ((Text ([UoSmoke]::GetString($handle, 1))) -eq 'hello') 'string value'
    $length = 0
    $pointer = [UoSmoke]::GetLString($handle, 1, [ref]$length)
    Assert-That ($length -eq 5) 'string length'
    Assert-That ((Text $pointer) -eq 'hello') 'LString pointer'

    [UoSmoke]::PushLStrVal($handle, 'abcde', 3)
    $length = 0
    $pointer = [UoSmoke]::GetLString($handle, 2, [ref]$length)
    Assert-That ($length -eq 3) 'LStrVal length'
    Assert-That ((TextN $pointer 3) -eq 'abc') 'LStrVal text'

    $native = [Runtime.InteropServices.Marshal]::StringToHGlobalAnsi('reference')
    try {
        [UoSmoke]::PushStrRef($handle, $native)
        Assert-That ((Text ([UoSmoke]::GetString($handle, 3))) -eq 'reference') 'StrRef'
    }
    finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($native) }

    $native = [Runtime.InteropServices.Marshal]::StringToHGlobalAnsi('abcdef')
    try {
        [UoSmoke]::PushLStrRef($handle, $native, 4)
        $length = 0
        $pointer = [UoSmoke]::GetLString($handle, 4, [ref]$length)
        Assert-That ($length -eq 4) 'LStrRef length'
        Assert-That ((TextN $pointer 4) -eq 'abcd') 'LStrRef text'
    }
    finally { [Runtime.InteropServices.Marshal]::FreeHGlobal($native) }

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushInteger($handle, 1)
    [UoSmoke]::Mark($handle)
    [UoSmoke]::PushInteger($handle, 2)
    [UoSmoke]::Clean($handle)
    Assert-That ([UoSmoke]::GetTop($handle) -eq 1) 'Clean top'
    Assert-That ([UoSmoke]::GetInteger($handle, 1) -eq 2) 'Clean kept the later value'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushInteger($handle, 1)
    [UoSmoke]::PushInteger($handle, 2)
    [UoSmoke]::Remove($handle, 1)
    Assert-That ([UoSmoke]::GetInteger($handle, 1) -eq 2) 'Remove'

    [UoSmoke]::SetTop($handle, 0)
    [UoSmoke]::PushInteger($handle, 1)
    [UoSmoke]::PushInteger($handle, 2)
    [UoSmoke]::PushInteger($handle, 3)
    [UoSmoke]::Insert($handle, 1)
    Assert-That ([UoSmoke]::GetInteger($handle, 1) -eq 3) 'Insert moved the top'
    Assert-That ([UoSmoke]::GetInteger($handle, 2) -eq 1) 'Insert kept the first'
    Assert-That ([UoSmoke]::GetInteger($handle, 3) -eq 2) 'Insert kept the second'

    Write-Output "uo.dll: Version=$version, Query commands=$commands, types/strings/marker/Type/Get OK"
}
finally {
    [UoSmoke]::Close($handle)
}
