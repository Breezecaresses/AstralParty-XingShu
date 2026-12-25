param([string]$Compiler = 'D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/Roslyn/csc.exe')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/party-detector-tests'
$null = New-Item -ItemType Directory -Force -Path $taskOutput
$taskExe = Join-Path $taskOutput 'PartyDetectorMathTests.exe'
& $Compiler /nologo /langversion:latest "/out:$taskExe" (Join-Path $PSScriptRoot 'MatchLifecycleTests/PartyDetectorMathTests.cs') (Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Utilities/PartyDetectorMath.cs')
if ($LASTEXITCODE -ne 0) { throw 'Party detector test compilation failed' }
& $taskExe
if ($LASTEXITCODE -ne 0) { throw 'Party detector tests failed' }
