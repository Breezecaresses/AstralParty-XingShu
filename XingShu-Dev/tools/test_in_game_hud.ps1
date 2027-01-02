param(
    [string]$Compiler = 'D:/Program Files/Microsoft Visual Studio/2022/Community/MSBuild/Current/Bin/Roslyn/csc.exe',
    [string]$Python = ''
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$taskOutput = Join-Path $taskRoot 'XingShu-Dev/build/in-game-hud-tests'
$taskSource = Join-Path $taskRoot 'XingShu-Dev/src/XingShu.Runtime/XingShuRuntime'
$taskTestRoot = Join-Path $taskRoot 'XingShu-Dev/tests'
$null = New-Item -ItemType Directory -Force -Path $taskOutput
# Every test is a program of its own, built with the rules it looks at (0649: the rest of the runtime,
# which fills the fields, is not part of it). None of them needs the game.
$taskHead = 'Utilities/PlayerHeadLayout', 'Utilities/PlayerHeadShape', 'Engine/MonsterBadgeModel'
$taskTests = [ordered]@{
    'InGameHud/StatsBoardTests' = 'Utilities/StepAside', 'Utilities/StatsBoardData', 'Utilities/StatsBoardSheet', 'Utilities/StatsBoardLook', 'Utilities/StatsReport', 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/TeamPickTests' = 'Utilities/StepAside', 'Utilities/TeamPickLook', 'Utilities/TeamPickSettings', 'Utilities/StatsBoardData', 'Utilities/StatsBoardSheet', 'Utilities/StatsBoardLook', 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/MissionPanelTests' = 'Utilities/MissionPanelRules', 'Utilities/MissionPanelLook', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/FriendChatTests' = 'Utilities/FriendChatRules', 'Utilities/FriendChatLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/BonnieStagesTests' = 'Utilities/BonnieTrail', 'Utilities/BonnieLook', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/EmmaCardPeekTests' = 'Utilities/EmmaCardPeekPolicy', 'Utilities/NativeHideUiPolicy'
    '../tools/MatchLifecycleTests/SelectionShowcaseStoreTests' = 'MatchPort/SelectionShowcaseStore', 'MatchPort/SelectionShowcaseLayoutPolicy'
    'InGameHud/HeroPickTests' = 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/RoomSeatTests' = 'Utilities/RoomSeatLayout', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/BallTests' = 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'UI/Ball/BallShow', 'UI/Ball/BallDays', 'UI/Ball/BallPlaylet', 'UI/Ball/BallYearCards', 'UI/Ball/BallDiceThrow', 'UI/Ball/BallCoinRain', 'UI/Ball/BallDuckWalk', 'UI/Ball/BallParachute', 'UI/Ball/BallGiftBox', 'UI/Ball/BallFinale', 'UI/Ball/BallGreeting', 'UI/Ball/BallBirthday', 'UI/Ball/BallLion', 'UI/Ball/BallTreat', 'UI/Ball/BallOnlookers', 'UI/Ball/BallAlbum', 'UI/Ball/BallMoment', 'UI/Ball/BallAntics', 'UI/Ball/BallRare', 'UI/Ball/BallPhoenix', 'UI/Ball/BallSteamDragon', 'UI/Ball/BallWhale', 'UI/Ball/BallPaperMech', 'UI/Ball/BallOneCut', 'UI/Ball/BallBlackHole', 'UI/Ball/BallBossCat', 'UI/Ball/BallMoonRabbit'
    'InGameHud/PlayerHeadLayoutTests' = $taskHead
    'InGameHud/PlayerHeadShapeTests' = $taskHead
    'InGameHud/PlayerHeadViewTests' = @('Utilities/PlayerHeadView') + $taskHead
    'InGameHud/PlayerHeadFigureTests' = @('Utilities/PlayerHeadFigure') + $taskHead
    'InGameHud/PlayerHeadIconsTests' = @('Utilities/PlayerHeadIcons') + $taskHead
    'InGameHud/PlayerHeadTopTests' = 'Utilities/PlayerHeadTop'
    'InGameHud/PlayerHeadSignsTests' = 'Utilities/PlayerHeadSigns', 'Engine/MonsterBadgeModel'
    'InGameHud/PlayerHeadPlacementTests' = 'Utilities/PlayerHeadPlacement', 'Engine/MonsterBadgeModel'
    'InGameHud/PlayerHeadColumnTests' = 'Utilities/PlayerHeadPlacement', 'Engine/MonsterBadgeModel', 'Utilities/PlayerPanelLayout'
    'InGameHud/MonsterBadgeLayoutTests' = 'Engine/MonsterBadgeLayout', 'Engine/MonsterBadgeWords', 'Engine/MonsterBadgeModel', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/PlateCrowdTests' = 'CameraPort/PlateCrowd', 'CameraPort/PortMath', 'Engine/MonsterBadgeLayout', 'Engine/MonsterBadgeWords', 'Engine/MonsterBadgeModel', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/MonsterBadgeModelTests' = 'Engine/MonsterBadgeModel', 'Utilities/MonsterCooldownLedger'
    'InGameHud/MonsterBadgeColumnTests' = 'Engine/MonsterBadgeModel'
    'InGameHud/MonsterHitRulesTests' = 'Utilities/MonsterHitRules', 'Utilities/MonsterDice', 'Utilities/KillProbabilityMath'
    'InGameHud/PveEntryMathTests' = 'Utilities/PveEntryMath', 'Utilities/KillProbabilityMath'
    'InGameHud/AttackAdviceTests' = 'Utilities/AttackAdviceMath', 'Utilities/DefensePointMath', 'Utilities/MonsterHitRules', 'Utilities/MonsterDice', 'Utilities/KillProbabilityMath'
    '../tools/MatchLifecycleTests/DefensePointMathTests' = 'Utilities/DefensePointMath', 'Utilities/KillProbabilityMath'
    '../tools/MatchLifecycleTests/BattleCardPointsMathTests' = 'Utilities/BattleCardPointsMath', 'Utilities/KillProbabilityMath', 'Utilities/FightHudFacts', 'Utilities/CombatDetailHudPolicy', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/FightCourse', 'Utilities/FightCourseDraw', 'Targeting/SpawnNotice', 'Targeting/SpawnMarkLayout', 'Targeting/EventMonsterSpawnMath', 'CameraPort/PortMath', 'Utilities/FightHudInk'
    'InGameHud/MonsterRoundCooldownsTests' = 'Utilities/MonsterRoundCooldowns'
    'InGameHud/MonsterTargetActionTests' = 'Targeting/MonsterTargetModels', 'Targeting/MonsterTargetMath', 'Targeting/MonsterTargetPreview', 'Targeting/MonsterActionPolicy'
    'InGameHud/SpawnNoticeTests' = 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Targeting/EventMonsterSpawnCatalog', 'Targeting/EventMonsterSpawnMemory'
    'InGameHud/SpawnMarkLayoutTests' = 'Targeting/SpawnMarkLayout', 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/ShopCoinsTests' = 'Utilities/ShopSkipPolicy'
    'InGameHud/QuickPhraseTests' = 'Utilities/QuickPhrasePolicy'
    'InGameHud/SkipAskTests' = 'Utilities/SkipAskSlip', 'Utilities/ShopSkipPolicy', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Targeting/SpawnMarkLayout', 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Engine/MonsterBadgeLayout', 'Engine/MonsterBadgeWords', 'Engine/MonsterBadgeModel', 'CameraPort/PortMath'
    'InGameHud/MonsterOrderTests' = 'Utilities/MonsterOrder', 'Utilities/MonsterOrderLook', 'Utilities/OrderSpot', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/MutatorAidTests' = 'Utilities/MutatorAidPolicy', 'Utilities/MutatorSlip', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'Targeting/SpawnMarkLayout', 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/ChipPriceTagTests' = 'Utilities/ChipPriceTag', 'Targeting/SpawnMarkLayout', 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/MonsterWayTests' = 'Targeting/MonsterWay'
    'InGameHud/LandingNoteLayoutTests' = 'Targeting/LandingNoteLayout', 'Targeting/LandingThreatMath', 'Targeting/MonsterTargetModels', 'Targeting/MonsterTargetMath', 'Targeting/MonsterTargetPreview', 'Targeting/MonsterBranchProfiles', 'Targeting/SpawnMarkLayout', 'Targeting/SpawnNotice', 'Targeting/EventMonsterSpawnMath', 'Engine/MonsterBadgeLayout', 'Engine/MonsterBadgeWords', 'Engine/MonsterBadgeModel', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/LandingPreviewLayoutTests' = 'Utilities/LandingPreviewLayout', 'Utilities/LandingPreviewPlace', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath', 'Targeting/MoveAssistMath'
    'InGameHud/InsightLayoutTests' = 'Utilities/InsightLayout', 'Utilities/GameInsightMath', 'Utilities/MegathSkillDamageMath', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    '../tools/MatchLifecycleTests/GameInsightMathTests' = 'Utilities/GameInsightMath'
    '../tools/MatchLifecycleTests/LazyHelperPolicyTests' = 'Utilities/LazyHelperPolicy', 'Utilities/DailyStarCoinShopPolicy'
    'InGameHud/FightHudLayoutTests' = 'Utilities/FightCourse', 'Utilities/FightCourseDraw', 'Targeting/SpawnNotice', 'Targeting/SpawnMarkLayout', 'Targeting/EventMonsterSpawnMath', 'CameraPort/PortMath', 'Utilities/FightHudInk', 'Utilities/FightHudFacts', 'Utilities/FightHudDraw', 'Utilities/FightHudLayout', 'Utilities/CombatDetailHudPolicy', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/PlayerPanelSignsTests' = 'Utilities/PlayerPanelSigns', 'Utilities/HeroPickDraw', 'Utilities/HeroPickLayout', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'Engine/MonsterBadgeLayout', 'Engine/MonsterBadgeWords', 'Engine/MonsterBadgeModel', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/SideColumnTests' = 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'CameraPort/PortMath'
    'InGameHud/CombatDetailAndAndroidHotUpdateTests' = 'Utilities/CombatDetailHudPolicy', 'Engine/AndroidCoreHotUpdaterCore', 'Engine/XingShuPluginMetadata'
    'InGameHud/DesktopCoreReleaseTests' = 'Engine/DesktopCoreRelease', 'Engine/AndroidCoreHotUpdaterCore', 'Engine/XingShuPluginMetadata'
    'InGameHud/DesktopCoreUpdateCheckTests' = 'Engine/DesktopCoreUpdateCheck', 'Engine/DesktopCoreRelease', 'Engine/AndroidCoreHotUpdaterCore', 'Engine/XingShuPluginMetadata'
    'InGameHud/BattleProfileTests' = 'Social/BattleProfilePolicy'
    'InGameHud/RoomQuickBarPlaceTests' = 'Social/RoomQuickBarPlace', 'Utilities/PlayerPanelLayout'
    'InGameHud/HandsTagTests' = 'Utilities/HandsTagLayout', 'Utilities/HandsHelpPolicy', '../XingShu/Runtime/PendingMobileLogin', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/HandsPhoneTests' = 'Utilities/HandsPhoneLook', 'Utilities/HandsHelpPolicy', '../XingShu/Runtime/PendingMobileLogin', 'Utilities/StatsBoardData', 'Utilities/StatsBoardSheet', 'Utilities/StatsBoardLook', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/SideColumnLayout', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'UI/Center/CenterLines'
    'InGameHud/EscRosterTests' = 'Utilities/EscRosterLayout', 'Utilities/PlayerPanelLayout'
    'InGameHud/SkipAnimationTests' = 'Utilities/SkipAnimationPolicy'
    'InGameHud/SpeedRulesTests' = 'Utilities/SpeedRules'
    'InGameHud/SpeedLinkTests' = 'Utilities/SpeedRules', 'Utilities/SpeedLink'
    'InGameHud/SpeedPadTests' = 'Utilities/SpeedPadLayout', 'Utilities/StepAside', 'Utilities/SpeedRules', 'Utilities/FightHudInk', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape'
    'InGameHud/AutoFrontTests' = 'Utilities/AutoFrontPolicy'
    'InGameHud/PortraitChoiceTests' = 'Utilities/PortraitChoicePolicy'
    'InGameHud/PortraitChoiceRecordsTests' = 'Utilities/PortraitChoiceRecords', 'Utilities/PortraitChoicePolicy', 'Utilities/PortraitEditions', 'Utilities/PortraitEditions.Table'
    'InGameHud/PortraitEditionsTests' = 'Utilities/PortraitEditions', 'Utilities/PortraitEditions.Table'
    'InGameHud/CenterPortraitsTests' = 'Utilities/PortraitEditions', 'Utilities/PortraitEditions.Table', 'UI/Center/CenterPortraits', 'UI/Center/CenterCardArt', 'UI/Center/CenterWindow', 'UI/Center/CenterTune', 'UI/Center/CenterCredit', 'UI/Center/CenterCreditTeams', 'UI/Center/CenterCreditSource', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'UI/Center/CenterNode', 'UI/Center/CenterWorld', 'UI/Center/CenterBinding', 'UI/Center/CenterCatalog', 'UI/Center/CenterRows', 'UI/Center/CenterLooks', 'UI/Center/CenterPlacing', 'UI/Center/CenterPicker', 'UI/Center/CenterSketch', 'UI/Center/CenterPictures', 'UI/Center/CenterGlyphs', 'UI/Center/CenterRaster', 'UI/Center/CenterLines', 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/PortraitChoicePolicy', 'Utilities/CardArtChoicePolicy'
    'InGameHud/CenterCreditTests' = 'UI/Center/CenterPortraits', 'UI/Center/CenterCardArt', 'UI/Center/CenterWindow', 'UI/Center/CenterTune', 'UI/Center/CenterCredit', 'UI/Center/CenterCreditTeams', 'UI/Center/CenterCreditSource', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'UI/Center/CenterNode', 'UI/Center/CenterWorld', 'UI/Center/CenterBinding', 'UI/Center/CenterCatalog', 'UI/Center/CenterRows', 'UI/Center/CenterLooks', 'UI/Center/CenterPlacing', 'UI/Center/CenterPicker', 'UI/Center/CenterSketch', 'UI/Center/CenterPictures', 'UI/Center/CenterGlyphs', 'UI/Center/CenterRaster', 'UI/Center/CenterLines', 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/PortraitChoicePolicy', 'Utilities/CardArtChoicePolicy'
    'InGameHud/CardArtChoiceTests' = 'UI/Center/CenterPortraits', 'UI/Center/CenterCardArt', 'UI/Center/CenterWindow', 'UI/Center/CenterTune', 'UI/Center/CenterCredit', 'UI/Center/CenterCreditTeams', 'UI/Center/CenterCreditSource', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'UI/Center/CenterNode', 'UI/Center/CenterWorld', 'UI/Center/CenterBinding', 'UI/Center/CenterCatalog', 'UI/Center/CenterRows', 'UI/Center/CenterLooks', 'UI/Center/CenterPlacing', 'UI/Center/CenterPicker', 'UI/Center/CenterSketch', 'UI/Center/CenterPictures', 'UI/Center/CenterGlyphs', 'UI/Center/CenterRaster', 'UI/Center/CenterLines', 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/PortraitChoicePolicy', 'Utilities/CardArtChoicePolicy', 'Utilities/DesktopFolderOpenerPolicy'
    'InGameHud/AutoSkipPageTests' = 'UI/Center/CenterPortraits', 'UI/Center/CenterCardArt', 'UI/Center/CenterWindow', 'UI/Center/CenterTune', 'UI/Center/CenterCredit', 'UI/Center/CenterCreditTeams', 'UI/Center/CenterCreditSource', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'UI/Center/CenterNode', 'UI/Center/CenterWorld', 'UI/Center/CenterBinding', 'UI/Center/CenterCatalog', 'UI/Center/CenterRows', 'UI/Center/CenterLooks', 'UI/Center/CenterPlacing', 'UI/Center/CenterPicker', 'UI/Center/CenterSketch', 'UI/Center/CenterPictures', 'UI/Center/CenterGlyphs', 'UI/Center/CenterRaster', 'UI/Center/CenterLines', 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/PortraitChoicePolicy', 'Utilities/CardArtChoicePolicy'
    'InGameHud/SubtitlePanelTests' = 'UI/Center/CenterPortraits', 'UI/Center/CenterCardArt', 'UI/Center/CenterWindow', 'UI/Center/CenterTune', 'UI/Center/CenterCredit', 'UI/Center/CenterCreditTeams', 'UI/Center/CenterCreditSource', 'Utilities/HeroPickLayout', 'Utilities/HeroPickDraw', 'Utilities/StatsBoardSheet', 'Utilities/SideColumnLayout', 'UI/Center/CenterNode', 'UI/Center/CenterWorld', 'UI/Center/CenterBinding', 'UI/Center/CenterCatalog', 'UI/Center/CenterRows', 'UI/Center/CenterLooks', 'UI/Center/CenterPlacing', 'UI/Center/CenterPicker', 'UI/Center/CenterSketch', 'UI/Center/CenterPictures', 'UI/Center/CenterGlyphs', 'UI/Center/CenterRaster', 'UI/Center/CenterLines', 'UI/Ball/BallCells', 'UI/Ball/BallLook', 'UI/Ball/BallMotion', 'UI/Ball/BallDuck', 'UI/Ball/BallUfo', 'UI/Ball/BallCarton', 'UI/Ball/BallMug', 'UI/Ball/BallSign', 'UI/Ball/BallPatch', 'UI/Ball/BallTile', 'UI/Ball/BallHandheld', 'Utilities/PlayerPanelLayout', 'Utilities/PlayerPanelShape', 'Utilities/PortraitChoicePolicy', 'Utilities/CardArtChoicePolicy', 'Utilities/StepAside'
    'InGameHud/HandsHelpTests' = 'Utilities/HandsHelpPolicy', 'Utilities/HandsGuideLink', '../XingShu/Runtime/PendingMobileLogin'
    'InGameHud/HandsRelayTests' = 'Utilities/HandsHelpPolicy', 'Utilities/HandsGuideLink', '../XingShu/Runtime/PendingMobileLogin', '../XingShu/Runtime/RuntimeProcessIdentity', '../XingShu/Bridge/XingShuBridgeClient', '../XingShu/Bridge/BridgeProtocol', '../XingShu/Bridge/BridgeEnvelope', '../XingShu/Bridge/BridgeJson', '../XingShu/Transport/IXingShuTransport', '../XingShu/Transport/LoopbackTcpTransport', '../XingShu/Spectator/SpectatorStateStore', '../XingShu/Spectator/SpectatorHandPayload', '../XingShu/Truth/HandTruthSource', '../XingShu/Truth/HandSessionLifecycle', '../XingShu/Truth/CloudMirrorStore'
    'EventMonsterSpawnMathTests' = 'Targeting/EventMonsterSpawnMath', 'Targeting/EventMonsterSpawnCatalog', 'Targeting/EventMonsterSpawnMemory'
}
Push-Location $taskRoot
try {
    foreach ($taskName in $taskTests.Keys) {
        $taskExe = Join-Path $taskOutput "$(Split-Path -Leaf $taskName).exe"
        $taskFiles = @(Join-Path $taskTestRoot "$taskName.cs") + @($taskTests[$taskName] | ForEach-Object { Join-Path $taskSource "$_.cs" })
        & $Compiler /nologo /langversion:latest /optimize+ /nowarn:0649 /define:XINGSHU_MODULAR_LAUNCHER "/out:$taskExe" $taskFiles
        if ($LASTEXITCODE -ne 0) { throw "$taskName compilation failed" }
        & $taskExe
        if ($LASTEXITCODE -ne 0) { throw "$taskName failed" }
    }
    # The wiring between those rules and the game, checked against the source text.
    $taskPython = if ($Python) { , $Python } elseif (Get-Command py -ErrorAction SilentlyContinue) { 'py', '-3' } else { , 'python' }
    $taskArguments = @($taskPython | Select-Object -Skip 1) + @('-B', '-X', 'utf8', '-m', 'unittest', 'discover', '-s', (Join-Path $taskTestRoot 'InGameHud'), '-p', 'test_*.py')
    & $taskPython[0] $taskArguments
    if ($LASTEXITCODE -ne 0) { throw 'In-game HUD source checks failed' }
}
finally { Pop-Location }
