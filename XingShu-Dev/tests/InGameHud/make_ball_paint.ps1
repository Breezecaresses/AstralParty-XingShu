# Writes AstralParty-Hub/src/test/fixtures/ball_paint.json anew: what the ball of the game looks like, for the launcher to compare with.
# With -Hues it only tells the main hue of each figure in a file, one line each: its number and its 256 cells in full colour.
param(
    [string]$Compiler = 'D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/Roslyn/csc.exe',
    [string]$Hues = ''
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/in-game-hud-tests'
$taskSource = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime/UI/Ball'
$null = New-Item -ItemType Directory -Force -Path $taskOutput
$taskExe = Join-Path $taskOutput 'BallPaint.exe'
$taskFiles = @(Join-Path $PSScriptRoot 'BallPaint.cs') + @('Cells', 'Look', 'Motion', 'Duck', 'Ufo', 'Carton', 'Mug', 'Sign', 'Patch', 'Tile', 'Handheld' | ForEach-Object { Join-Path $taskSource "Ball$_.cs" })
& $Compiler /nologo /langversion:latest /optimize+ /nowarn:0649 "/out:$taskExe" $taskFiles
if ($LASTEXITCODE -ne 0) { throw 'BallPaint compilation failed' }
if ($Hues) { & $taskExe --hues $Hues } else { & $taskExe $taskRoot }
if ($LASTEXITCODE -ne 0) { throw 'BallPaint failed' }
