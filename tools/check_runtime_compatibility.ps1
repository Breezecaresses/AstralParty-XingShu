param([Parameter(Mandatory)][string]$RuntimeDll, [string]$HooksDll)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $taskRoot 'XingShu-Dev/tools/lib/Mono.Cecil.dll')
$taskResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
$taskResolver.AddSearchDirectory((Split-Path -Parent (Resolve-Path -LiteralPath $RuntimeDll).Path))
foreach ($taskDir in @('references/unity','references/framework','references/thirdparty','build/bin/Release')) {
    $taskResolver.AddSearchDirectory((Join-Path $taskRoot ('XingShu-Dev/' + $taskDir)))
}
$taskParameters = [Mono.Cecil.ReaderParameters]::new()
$taskParameters.AssemblyResolver = $taskResolver
$taskRuntime = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $RuntimeDll).Path, $taskParameters)
# The input may be named AstralParty.Runtime.before.dll beside an older candidate.
# Resolve hooks against this exact input rather than whichever same-name DLL is found first.
$taskRegister = [Mono.Cecil.DefaultAssemblyResolver].GetMethod('RegisterAssembly', [Reflection.BindingFlags]'Instance,NonPublic')
$null = $taskRegister.Invoke($taskResolver, @($taskRuntime))
if (!$HooksDll) { $HooksDll = Join-Path $taskRoot 'XingShu-Dev/build/bin/Release/XingShu.Runtime.dll' }
$taskHooks = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $HooksDll).Path, $taskParameters)
$taskCount = 0
foreach ($taskMember in $taskHooks.MainModule.GetMemberReferences()) {
    if ($taskMember.DeclaringType.Scope.Name -ne 'AstralParty.Runtime') { continue }
    $taskResolved = $taskMember.Resolve()
    if (!$taskResolved) { throw "Unresolved game member: $taskMember" }
    if (![object]::ReferenceEquals($taskResolved.Module, $taskRuntime.MainModule)) { throw "Game member resolved outside the selected runtime: $taskMember" }
    $taskCount++
}
$taskRequirements = @(
    @('UI.ExpressionWindow', '_btn_QuickReply'),
    @('UI.ExpressionWindow', 'quickReplyCts'),
    @('UI.ExpressionWindow', '_showQuickReply'),
    @('UI.ExpressionWindow', 'ChatConfigs'),
    @('FairyGUI.EventListener', '_bridge'),
    @('FairyGUI.EventBridge', '_isLocking'),
    @('GameLogic.AccountLogic', 'playerCareer'),
    @('GameLogic.ReplayLogic', '_cdnBaseUrl'),
    @('Core.Unit.CharacterMove', '_walkDirections'),
    @('Core.Unit.CharacterMove', 'pathQueue'),
    @('Core.Unit.Character', 'move'),
    @('Core.RoadLineManager', '_RunningCharacter'),
    @('Core.RoadLineManager', 'roadLines'),
    @('Core.RoadLineManager', 'stopEffects'),
    @('Core.RoadLineManager', '_SearchTerminals'),
    @('Core.RoadLineManager', '_SearchPossiblePaths'),
    @('Core.StopEffectData', 'WalkStopEffect'),
    @('Core.WalkStopEffect', '_SelectedLand'),
    @('GameLogic.OperationTimer', 'timerDict'),
    @('UI.FightWindow', 'challengeActionSn'),
    @('UI.FightWindow', '_AttackerData'),
    @('UI.FightWindow', '_DefenderData'),
    @('UI.UIManager', '_cachedFightWindow'),
    @('UI.UIManager', 'propUpWindows'),
    @('UI.SkillWindow', 'skillShowCts'),
    @('UI.BattleInfoPanel', 'showTimeTsc'),
    @('Core.Net.RPCMsgManager', '_OnPushRPCMsg'),
    @('Core.Net.RPCMsgManager', '_lockObj'),
    @('Core.Net.NetManager', '_Reconnecting'),
    @('Core.Net.NetManager', 'pingStartTime'),
    @('Core.Net.NetManager', '_clientUpdateServerTimeTick'),
    @('Tools.CTimerSystem', 'm_AllTimers'),
    @('Tools.CTimerHandle', 'm_unLastCallTick'),
    @('Core.Unit.BattleFullScreenQuad', '_trackSpeed'),
    @('UI.CriManaMovieControllerForGGraph', 'CurrentVideoKey'),
    @('Core.Unit.BattleCustomVideoQuad', 'speed'),
    @('UI.UILandEventWindow', 'showCard'),
    @('UI.AccountInfoWindow', 'playerCareer'),
    @('UI.AccountInfoWindow', 'operatorData'),
    @('UI.UIAccountInfo_Com_Main', 'btn_GameProgression'),
    @('UI.BattlePlayerInfoWindow', 'ShowPlayer'),
    @('UI.UIRoomHero_Com_Player', 'playerData'),
    @('UI.UICom_PlayerInfo', '_playerData'),
    @('UI.UICom_RoomSetting', 'DifficultyIndex'),
    @('UI.UICom_RoomSetting', '_roomSetting_ComboBox_popup'),
    @('UI.UICom_RoomSetting', 'Maps'),
    @('GameLogic.HomeLogic', 'homeMessages'),
    @('GameLogic.HomeLogic', 'messageIndex'),
    @('UI.TextureManager', '_cachedTextureDict'),
    @('SkinOffsetConfigure', 'imageName_'),
    @('SkinOffsetConfigure', 'offsetX_'),
    @('SkinOffsetConfigure', 'offsetY_'),
    @('SkinOffsetConfigure', 'characterStateSkinOffsetX_'),
    @('SkinOffsetConfigure', 'characterStateSkinOffsetY_'),
    @('SkinOffsetConfigure', 'characterStateSkinScale_'),
    @('SkinStandingPaintingConfigureItem', 'character_'),
    @('SkinStandingPaintingConfigureItem', 'sfwCharacter_'),
    @('SkinStandingPaintingConfigureItem', 'inGameCharacter_'),
    @('SkinStandingPaintingConfigureItem', 'inGameCharacterSFW_'),
    @('SkinStandingPaintingConfigureItem', 'characterReady_'),
    @('SkinStandingPaintingConfigureItem', 'sfwCharacterReady_'),
    @('SkinStandingPaintingConfigureItem', 'characterThin_'),
    @('SkinStandingPaintingConfigureItem', 'sfwCharacterThin_'),
    @('SkinStandingPaintingConfigureItem', 'rolePhoto_'),
    @('SkinStandingPaintingConfigureItem', 'sfwRolePhoto_'),
    @('SkinStandingPaintingConfigureItem', 'skillVideo_'),
    @('SkinStandingPaintingConfigureItem', 'sfwSkillVideo_')
)
foreach ($taskRequirement in $taskRequirements) {
    $taskType = $taskRuntime.MainModule.Types | Where-Object FullName -eq $taskRequirement[0]
    if (!$taskType -or !($taskType.Fields | Where-Object Name -eq $taskRequirement[1])) {
        throw "Missing reflected field: $($taskRequirement -join '::')"
    }
}
# PortraitChoiceRecords writes every SFW picture of a skin: the fields above and the busts, which it reaches without
# reflection. A new one would keep following the native artwork setting without any error, so it has to be found here.
# Static codecs and field numbers are not pictures.
$taskSfwKnown = @($taskRequirements | Where-Object { $_[0] -eq 'SkinStandingPaintingConfigureItem' -and $_[1] -match 'sfw' } |
    ForEach-Object { "$($_[1]) System.String" }) + 'sfwBust_ Google.Protobuf.Collections.RepeatedField`1<System.String>'
$taskSkinType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'SkinStandingPaintingConfigureItem'
$taskSfwFound = @($taskSkinType.Fields | Where-Object { !$_.IsStatic -and $_.Name -match 'sfw' } |
    ForEach-Object { "$($_.Name) $($_.FieldType.FullName)" })
$taskSfwChanges = @($taskSfwFound | Where-Object { $_ -cnotin $taskSfwKnown } | ForEach-Object { "new $_" }) +
    @($taskSfwKnown | Where-Object { $_ -cnotin $taskSfwFound } | ForEach-Object { "gone $_" })
if ($taskSfwChanges) {
    throw "SFW pictures of skins changed, expected $($taskSfwKnown.Count) but found $($taskSfwFound.Count): $($taskSfwChanges -join ', ')"
}
$taskSettingType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'UI.SettingWindow'
$taskSettingChanged = @($taskSettingType.Methods | Where-Object {
    $_.Name -eq 'OnAdultSwitch' -and !$_.IsStatic -and $_.ReturnType.FullName -eq 'System.Void' -and
    $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.FullName -eq 'FairyGUI.EventContext'
})
if ($taskSettingChanged.Count -ne 1) { throw 'Missing or ambiguous native artwork setting callback' }
# PortraitChoiceRuntime calls this by its name to draw the character of the player again during a match. The one of the
# base class does nothing.
$taskPanelType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'UI.BattleInfoPanel'
$taskPanelRedraw = @($taskPanelType.Methods | Where-Object {
    $_.Name -eq 'AdultMode' -and $_.IsPublic -and !$_.IsStatic -and
    $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.FullName -eq 'System.Boolean'
})
if ($taskPanelRedraw.Count -ne 1) { throw 'Missing reflected method: UI.BattleInfoPanel::AdultMode(System.Boolean)' }
$taskFightType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'UI.FightWindow'
foreach ($mName in @('FightCuePoint', 'FightFinish')) {
    if (!($taskFightType.Methods | Where-Object { $_.Name -eq $mName -and !$_.IsStatic })) {
        throw "Missing reflected method: UI.FightWindow::$mName"
    }
}
$taskSkillType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'UI.SkillWindow'
if (!($taskSkillType.Methods | Where-Object { $_.Name -eq 'OnVideoFinished' -and !$_.IsStatic })) {
    throw 'Missing reflected method: UI.SkillWindow::OnVideoFinished'
}
if (!($taskSkinType.Fields | Where-Object Name -eq 'fanfarePerform_')) {
    throw 'Missing reflected field: SkinStandingPaintingConfigureItem::fanfarePerform_'
}
$taskPendantType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'SkinSkinPendantConfigure'
if (!$taskPendantType -or !($taskPendantType.Fields | Where-Object Name -eq 'replacePerform_')) {
    throw 'Missing reflected field: SkinSkinPendantConfigure::replacePerform_'
}
$taskNetType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'Core.Net.NetManager'
if (!$taskNetType -or !($taskNetType.Methods | Where-Object {
    $_.Name -eq 'UpdatePingState' -and !$_.IsStatic -and $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.FullName -eq 'System.Single'
})) {
    throw 'Missing reflected method: Core.Net.NetManager::UpdatePingState(System.Single)'
}
$taskSettingsType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'Core.GameSettings'
if (!$taskSettingsType -or !($taskSettingsType.Methods | Where-Object {
    $_.Name -eq 'GetShortcutKey' -and $_.IsStatic -and $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.Name -eq 'KeyboardType'
})) {
    throw 'Missing reflected method: Core.GameSettings::GetShortcutKey(KeyboardType)'
}
$taskMarkDetectType = $taskRuntime.MainModule.Types | Where-Object FullName -eq 'Core.Mark.MarkDetectionSystem'
if (!$taskMarkDetectType -or !($taskMarkDetectType.Methods | Where-Object {
    $_.Name -eq 'DetectWorld' -and !$_.IsStatic -and $_.Parameters.Count -eq 0
})) {
    throw 'Missing reflected method: Core.Mark.MarkDetectionSystem::DetectWorld()'
}
Write-Output "PASS: $taskCount game member references resolve; $($taskRequirements.Count) reflected fields, native artwork callback, match redraw and speed/quick-phrase methods exist; all $($taskSfwFound.Count) SFW pictures of skins are known"
$taskHooks.Dispose()
$taskRuntime.Dispose()
