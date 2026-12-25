param([string]$Compiler = 'D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/Roslyn/csc.exe')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/player-panel-layout-tests'
$null = New-Item -ItemType Directory -Force -Path $taskOutput
$taskExe = Join-Path $taskOutput 'PlayerPanelLayoutTests.exe'
& $Compiler /nologo /langversion:latest "/out:$taskExe" (Join-Path $PSScriptRoot 'MatchLifecycleTests/PlayerPanelLayoutTests.cs') (Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Utilities/PlayerPanelLayout.cs')
if ($LASTEXITCODE -ne 0) { throw 'Player panel layout test compilation failed' }
& $taskExe
if ($LASTEXITCODE -ne 0) { throw 'Player panel layout tests failed' }
