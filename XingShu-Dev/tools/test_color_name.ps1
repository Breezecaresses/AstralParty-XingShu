param(
    [string]$Compiler
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/color-name-tests'
$taskSocial = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Social'

function Find-XingShuColorNameCompiler {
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
    throw 'Install .NET SDK 8+ or Visual Studio Roslyn, or pass -Compiler with the path to csc.exe or SDK csc.dll.'
}

if (-not $Compiler) { $Compiler = Find-XingShuColorNameCompiler }
$null = New-Item -ItemType Directory -Force -Path $taskOutput

function Invoke-XingShuCsc {
    if ($Compiler.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
        $dotnet = Join-Path (Get-Item -LiteralPath $Compiler).Directory.Parent.Parent.Parent.Parent.FullName 'dotnet.exe'
        $fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
        & $dotnet $Compiler /noconfig /nostdlib "/r:$fx/mscorlib.dll" "/r:$fx/System.dll" "/r:$fx/System.Core.dll" @args
    } else {
        & $Compiler @args
    }
    if ($LASTEXITCODE -ne 0) { throw 'ColorName test compilation failed' }
}

# 1. Backward compatibility regression: ColorNamePolicyTests
$policyExe = Join-Path $taskOutput 'ColorNamePolicyTests.exe'
Invoke-XingShuCsc /nologo /langversion:latest "/out:$policyExe" `
    (Join-Path $PSScriptRoot 'MatchLifecycleTests/ColorNamePolicyTests.cs') `
    (Join-Path $taskSocial 'ColorNamePolicy.cs')
& $policyExe
if ($LASTEXITCODE -ne 0) { throw 'ColorNamePolicyTests failed' }

# 2. Full upgraded ColorName unit test suite
$suiteExe = Join-Path $taskOutput 'ColorNameTests.exe'
Invoke-XingShuCsc /nologo /langversion:latest /define:XINGSHU_COLOR_NAME_UNIT_TEST "/out:$suiteExe" `
    (Join-Path $PSScriptRoot 'MatchLifecycleTests/ColorNameTests.cs') `
    (Join-Path $taskSocial 'ColorNamePolicy.cs') `
    (Join-Path $taskSocial 'ColorNamePalettes.cs') `
    (Join-Path $taskSocial 'ColorNameRenderer.cs') `
    (Join-Path $taskSocial 'ColorNameProfileStore.cs')
& $suiteExe
if ($LASTEXITCODE -ne 0) { throw 'ColorNameTests failed' }
