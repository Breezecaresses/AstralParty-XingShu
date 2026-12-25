param(
    [string]$Compiler
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/room-record-popup-skip-tests'
$rtDir = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime'
$runtimeDll = Join-Path $taskRoot 'XingShu-Dev/build/bin/Release/XingShu.Runtime.dll'

function Find-XingShuCscCompiler {
    foreach ($hostExe in Get-Command dotnet.exe -All -CommandType Application -ErrorAction SilentlyContinue) {
        $sdks = & $hostExe.Source --list-sdks
        $available = foreach ($line in $sdks) {
            if ($line -match '^(\d+\.\d+\.\d+)(\S*)\s+\[(.+)\]$') {
                $version = [version]$Matches[1]
                $path = Join-Path $Matches[3] ($Matches[1] + $Matches[2] + '/Roslyn/bincore/csc.dll')
                if ($version.Major -ge 8 -and (Test-Path -LiteralPath $path -PathType Leaf)) {
                    [pscustomobject]@{ Version = $version; Path = $path }
                }
            }
        }
        if ($available) { return ($available | Sort-Object Version -Descending | Select-Object -First 1).Path }
    }
    foreach ($csc in Get-Command csc.exe -All -CommandType Application -ErrorAction SilentlyContinue) {
        if ($csc.Source -match '[\\/]Roslyn[\\/]csc\.exe$') { return $csc.Source }
    }
    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
        $path = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' |
            Select-Object -First 1
        if ($path -and (Test-Path -LiteralPath $path -PathType Leaf)) { return $path }
    }
    throw 'Install .NET SDK 8+ or Visual Studio Roslyn, or pass -Compiler.'
}

if (-not $Compiler) { $Compiler = Find-XingShuCscCompiler }
$null = New-Item -ItemType Directory -Force -Path $taskOutput

function Invoke-XingShuCsc {
    if ($Compiler.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
        $dotnet = Join-Path (Get-Item -LiteralPath $Compiler).Directory.Parent.Parent.Parent.Parent.FullName 'dotnet.exe'
        $fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
        & $dotnet $Compiler /noconfig /nostdlib "/r:$fx/mscorlib.dll" "/r:$fx/System.dll" "/r:$fx/System.Core.dll" @args
    } else {
        & $Compiler @args
    }
    if ($LASTEXITCODE -ne 0) { throw 'RoomRecordAndPopupSkipTests compilation failed' }
}

$exe = Join-Path $taskOutput 'RoomRecordAndPopupSkipTests.exe'
Invoke-XingShuCsc /nologo /langversion:latest "/out:$exe" `
    (Join-Path $PSScriptRoot 'MatchLifecycleTests/RoomRecordAndPopupSkipTests.cs') `
    (Join-Path $rtDir 'Social/RoomRecordPolicy.cs') `
    (Join-Path $rtDir 'Utilities/PopupSkipPolicy.cs')

& $exe $runtimeDll
if ($LASTEXITCODE -ne 0) { throw 'RoomRecordAndPopupSkipTests failed' }
