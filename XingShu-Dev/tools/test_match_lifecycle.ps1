param(
    [string]$Compiler,
    [switch]$PluginScopeOnly,
    [switch]$SdkIntegration
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/lifecycle-tests'
$taskSource = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime'
function Find-XingShuLifecycleCompiler {
    # A runtime-only dotnet.exe may precede the SDK on PATH.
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

if (-not $Compiler) { $Compiler = Find-XingShuLifecycleCompiler }
$null = New-Item -ItemType Directory -Force -Path $taskOutput
function Invoke-XingShuLifecycleCompiler {
    if ($Compiler.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) {
        # SDK Roslyn also works on Windows without a Visual Studio installation.
        $dotnet = Join-Path (Get-Item -LiteralPath $Compiler).Directory.Parent.Parent.Parent.Parent.FullName 'dotnet.exe'
        $fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
        & $dotnet $Compiler /noconfig /nostdlib "/r:$fx/mscorlib.dll" "/r:$fx/System.dll" "/r:$fx/System.Core.dll" @args
    } else {
        & $Compiler @args
    }
    if ($LASTEXITCODE -ne 0) { throw 'Lifecycle test compilation failed' }
}
if (-not $PluginScopeOnly) {
    $taskExe = Join-Path $taskOutput 'HandSessionLifecycleTests.exe'
    Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$taskExe" (Join-Path $PSScriptRoot 'MatchLifecycleTests/Program.cs') (Join-Path $taskSource 'XingShu/Truth/HandSessionLifecycle.cs') (Join-Path $taskSource 'XingShu/Truth/CloudMirrorStore.cs') (Join-Path $taskSource 'XingShu/Runtime/PendingMobileLogin.cs') (Join-Path $taskSource 'XingShuRuntime/Utilities/HandsHelpPolicy.cs')
    & $taskExe
    if ($LASTEXITCODE -ne 0) { throw 'Lifecycle tests failed' }
    $taskExe = Join-Path $taskOutput 'ThinkingTimeTests.exe'
    $sources = @(
        "$PSScriptRoot/MatchLifecycleTests/ThinkingTimeTests.cs"
        "$taskSource/XingShuRuntime/Utilities/ThinkingTime.cs"
        "$taskSource/XingShuRuntime/Utilities/ThinkingClock.cs"
        "$taskSource/XingShuRuntime/Utilities/DecisionProgressOwner.cs"
    )
    Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$taskExe" @sources
    & $taskExe
    if ($LASTEXITCODE -ne 0) { throw 'Thinking-time integration tests failed' }

    $taskExe = Join-Path $taskOutput 'WatchAndRouteNavTests.exe'
    $sources = @(
        "$PSScriptRoot/MatchLifecycleTests/WatchAndRouteNavTests.cs"
        "$taskSource/XingShuRuntime/Social/WatchAssistantMath.cs"
        "$taskSource/XingShuRuntime/Targeting/RouteNavigationMath.cs"
    )
    Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$taskExe" @sources
    & $taskExe
    if ($LASTEXITCODE -ne 0) { throw 'WatchAssistant & RouteNavigation math tests failed' }
}

$testDir = Join-Path $PSScriptRoot 'MatchLifecycleTests'
$taskExe = Join-Path $taskOutput 'PluginHotReloadTests.exe'
$sources = @(
    "$testDir/PluginHotReloadTests.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuPluginMetadata.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuAssemblyLoadBudget.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuPluginHotUpdaterCore.cs"
    "$taskSource/XingShuRuntime/Engine/PluginInstallTransaction.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuZipReader.cs"
)
Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$taskExe" @sources
& $taskExe
if ($LASTEXITCODE -ne 0) { throw 'Plugin hot reload tests failed' }

$taskExe = Join-Path $taskOutput 'PluginScopeLifecycleTests.exe'
$sources = @(
    "$testDir/PluginScopeLifecycleTests.cs"
    "$testDir/PluginScopeDoubles.cs"
    "$taskSource/XingShuRuntime/Engine/IXingShuPlugin.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuPluginEngine.cs"
    "$taskSource/XingShuRuntime/Engine/BuiltInPlugins.cs"
    "$taskSource/XingShuRuntime/Engine/PluginInstallTransaction.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuPluginHotUpdaterCore.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuZipReader.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuPluginMetadata.cs"
    "$taskSource/XingShuRuntime/Engine/XingShuAssemblyLoadBudget.cs"
    "$taskSource/XingShuRuntime/UI/XingShuCenterPluginHost.cs"
    "$taskSource/XingShuRuntime/Utilities/AssistBall.cs"
    "$taskSource/XingShuRuntime/Utilities/PluginQuickMenu.cs"
)
Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$taskExe" @sources
foreach ($name in 'ScopeFixture', 'ScopeReplacement') {
    Invoke-XingShuLifecycleCompiler /nologo /langversion:latest /target:library "/r:$taskExe" "/out:$taskOutput/$name.dll" "$testDir/PluginScopeFixture.cs"
}
Invoke-XingShuLifecycleCompiler /nologo /langversion:latest /target:library /define:LEGACY_FIXTURE "/r:$taskExe" "/out:$taskOutput/ScopeLegacy.dll" "$testDir/PluginScopeFixture.cs"
& $taskExe "$taskOutput/ScopeFixture.dll" "$taskOutput/ScopeReplacement.dll" "$taskOutput/ScopeLegacy.dll"
if ($LASTEXITCODE -ne 0) { throw 'Plugin scope lifecycle tests failed' }

if ($SdkIntegration) {
    # Build our own fixtures. Never load a third-party plugin supplied by a caller.
    $hostPath = Join-Path $taskOutput 'XingShu.Runtime.exe'
    $fixtureSources = @("$testDir/SdkArchiveLifecycleTests.cs") + $sources[1..($sources.Length - 1)]
    Invoke-XingShuLifecycleCompiler /nologo /langversion:latest "/out:$hostPath" @fixtureSources
    $sdk = Join-Path $taskRoot 'tools/xingshu_sdk.py'
    $trial = Join-Path $taskOutput ('sdk-' + [Guid]::NewGuid().ToString('N'))
    $id = 'org.starlake.test'
    $packages = @()
    foreach ($template in 'assets', 'reminder') {
        $project = Join-Path $trial $template
        $version = if ($template -eq 'assets') { '1.0.0' } else { '1.1.0' }
        & python -B $sdk new $project --id $id --template $template
        if ($LASTEXITCODE) { throw "SDK fixture creation failed ($template)" }
        $path = Join-Path $project 'plugin.json'
        $manifest = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
        $manifest.version = $version
        $manifest.author = 'SDK regression'
        [IO.File]::WriteAllText($path, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
        & python -B $sdk pack $project
        if ($LASTEXITCODE) { throw "SDK fixture build failed ($template)" }
        $packages += Join-Path $project "dist/$id-$version.zip"
    }
    & $hostPath @packages
    if ($LASTEXITCODE) { throw 'SDK release ZIP lifecycle tests failed' }
}
