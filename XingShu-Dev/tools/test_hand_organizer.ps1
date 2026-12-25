param([string]$Compiler = 'D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/Roslyn/csc.exe')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/hand-organizer-tests'
$taskSource = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/Utilities'
$null = New-Item -ItemType Directory -Force -Path $taskOutput
# Every test is a program of its own, built with the rules it looks at. None of them needs the game.
$taskTests = [ordered]@{
    HandCardOrganizerPolicyTests = 'HandCardOrganizerPolicy'
    HandCardPanelStateTests = 'HandCardPanelState', 'HandCardOrganizerPolicy'
    HandPanelMeshTests = 'HandPanelMesh'
    HandPanelLookTests = 'HandPanelLook', 'HandPanelMesh', 'HandCardPanelState', 'HandCardOrganizerPolicy'
}
foreach ($taskName in $taskTests.Keys) {
    $taskExe = Join-Path $taskOutput "$taskName.exe"
    $taskFiles = @(Join-Path $PSScriptRoot "MatchLifecycleTests/$taskName.cs") + @($taskTests[$taskName] | ForEach-Object { Join-Path $taskSource "$_.cs" })
    & $Compiler /nologo /langversion:latest "/out:$taskExe" $taskFiles
    if ($LASTEXITCODE -ne 0) { throw "$taskName compilation failed" }
    & $taskExe
    if ($LASTEXITCODE -ne 0) { throw "$taskName failed" }
}
