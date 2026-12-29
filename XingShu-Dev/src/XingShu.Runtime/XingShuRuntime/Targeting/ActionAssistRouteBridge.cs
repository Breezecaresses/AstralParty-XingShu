using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core;
using Core.Camera;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Native 3D board route preview, fork arrow clicker, FreeCamera-safe camera preview,
    /// and zero-lazy-creation modal detector for ActionAssist's movement navigation bar.
    /// Zero Harmony patches; cleans up orphan direction VFX and calls ResetAllLineRendererEffect()
    /// on clear (fixing QuickRoute's un-reset line renderer leak).
    /// </summary>
    internal sealed class ActionAssistRouteBridge
    {
        private static readonly BindingFlags NonPubInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo FieldStopEffects = typeof(RoadLineManager).GetField("stopEffects", NonPubInst);
        private static readonly FieldInfo FieldRoadLines = typeof(RoadLineManager).GetField("roadLines", NonPubInst);
        private static readonly FieldInfo FieldWalkStopEffect = typeof(StopEffectData).GetField("WalkStopEffect", NonPubInst);
        private static readonly FieldInfo FieldCharacterMove = typeof(Character).GetField("move", NonPubInst);
        private static readonly FieldInfo FieldPathQueue = typeof(CharacterMove).GetField("pathQueue", NonPubInst);

        private int _previewGen;
        private int _previewLandId = -1;
        private int _flashedPassLandId = -1;
        private bool _cameraMovedByMod;
        private string _directionEffectName;
        private readonly List<RoadLineData> _activeDirectionLines = new List<RoadLineData>(8);

        internal bool HasPreview => _previewLandId >= 0 || _flashedPassLandId >= 0 || _activeDirectionLines.Count > 0;
        internal bool CameraMovedByMod => _cameraMovedByMod;

        internal static bool IsForkSelecting()
        {
            try
            {
                var arrowMgr = SimpleSingletonProvider<MoveArrowManager>.inst;
                return arrowMgr != null && arrowMgr.IsSelectDir() && arrowMgr.ArrowPool != null && arrowMgr.ArrowPool.Count > 0;
            }
            catch { return false; }
        }

        internal static List<int> ReadActiveForkArrowTargets()
        {
            var list = new List<int>(4);
            try
            {
                var arrowMgr = SimpleSingletonProvider<MoveArrowManager>.inst;
                if (arrowMgr == null || !arrowMgr.IsSelectDir() || arrowMgr.ArrowPool == null) return list;
                for (int i = 0; i < arrowMgr.ArrowPool.Count; i++)
                {
                    var arrow = arrowMgr.ArrowPool[i];
                    if (arrow != null && arrow.gameObject != null && arrow.gameObject.activeInHierarchy && arrow.EndLandId >= 0)
                    {
                        if (!list.Contains(arrow.EndLandId)) list.Add(arrow.EndLandId);
                    }
                }
            }
            catch { }
            return list;
        }

        internal static List<int> ReadNativeStopTerminals()
        {
            var list = new List<int>(8);
            try
            {
                var roadMgr = SimpleSingletonProvider<RoadLineManager>.inst;
                if (roadMgr == null || FieldStopEffects == null) return list;
                var stops = FieldStopEffects.GetValue(roadMgr) as IList;
                if (stops == null) return list;
                for (int i = 0; i < stops.Count; i++)
                {
                    if (stops[i] is StopEffectData sd && sd.Terminal >= 0 && !list.Contains(sd.Terminal))
                    {
                        list.Add(sd.Terminal);
                    }
                }
            }
            catch { }
            return list;
        }

        internal static List<int> ReadNativeFirstStepsForTerminal(int terminalId)
        {
            var list = new List<int>(4);
            try
            {
                var roadMgr = SimpleSingletonProvider<RoadLineManager>.inst;
                if (roadMgr == null) return list;
                var paths = roadMgr.GetTargetPathsByTerminal(terminalId);
                if (paths == null) return list;
                for (int i = 0; i < paths.Count; i++)
                {
                    var line = paths[i];
                    if (line?.Path != null && line.Path.Count >= 2 && !list.Contains(line.Path[1]))
                    {
                        list.Add(line.Path[1]);
                    }
                }
            }
            catch { }
            return list;
        }

        internal static bool IsCharacterMidWalk(Character character)
        {
            if (character == null) return false;
            try
            {
                if (character.standLand != null && character.standLand.Id == character.fromLandId)
                {
                    return true;
                }
                if (FieldCharacterMove != null && FieldPathQueue != null)
                {
                    object moveObj = FieldCharacterMove.GetValue(character);
                    if (moveObj != null && FieldPathQueue.GetValue(moveObj) is ICollection q && q.Count > 0)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static bool IsMidMoveModalOpen()
        {
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr == null) return false;
                return ShownNativeWindows.Find<FightWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandShopWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<ATMWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandFillingStationWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<RelicWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandEventWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandGambleWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandLotteryWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandDivinationWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandVendorWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LandBuildShopWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<CardWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<ChooseRoundCardWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<LoseCardWindow>(uiMgr) != null
                    || ShownNativeWindows.Find<AccountInfoWindow>(uiMgr) != null;
            }
            catch { return false; }
        }

        internal static bool IsCameraBlending()
        {
            try
            {
                if (MapCameraGUI.IsCameraEnabled) return false;
                var brain = SimpleSingletonProvider<BattleSceneController>.inst?.cinemachineBrain;
                return brain != null && brain.IsBlending;
            }
            catch { return false; }
        }

        internal bool TryPreviewOption(RouteNavOption option, int curStandLandId, bool moveCamera, out bool cameraMovedNow)
        {
            cameraMovedNow = false;
            if (option == null) return false;

            ClearPreview(restoreCamera: false, selfChar: null);
            int gen = ++_previewGen;
            _previewLandId = option.LandId;

            try
            {
                var landMgr = SimpleSingletonProvider<LandManager>.inst;
                var targetLand = landMgr != null ? landMgr.GetLandById(option.LandId) : null;
                if (targetLand == null) return false;

                // Highlight fork arrows leading to this option
                if (IsForkSelecting() && option.ValidFirstSteps.Count > 0)
                {
                    var arrowMgr = SimpleSingletonProvider<MoveArrowManager>.inst;
                    if (arrowMgr != null)
                    {
                        for (int i = 0; i < option.ValidFirstSteps.Count; i++)
                        {
                            try { arrowMgr.ShowArrowEffect(curStandLandId, option.ValidFirstSteps[i]); } catch { }
                        }
                    }
                }

                // Move camera to target tile (FreeCamera-safe!)
                if (moveCamera && IsForkSelecting() && !IsCameraBlending())
                {
                    try
                    {
                        var camMgr = SimpleSingletonProvider<CameraManager>.inst;
                        MapCameraGUI.JumpToFreeCameraTarget(camMgr, targetLand.transform.position);
                        _cameraMovedByMod = true;
                        cameraMovedNow = true;
                    }
                    catch { }
                }

                // Native 3D trail preview or pass-through tile flash
                if (!option.IsPassThrough && TryShowManagedTerminalPreview(option.LandId, gen))
                {
                    return true;
                }

                try
                {
                    targetLand.LandShowFlash();
                    _flashedPassLandId = option.LandId;
                }
                catch { }
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal bool TryClickForkArrow(IList<int> validFirstSteps)
        {
            if (validFirstSteps == null || validFirstSteps.Count == 0) return false;
            try
            {
                var arrowMgr = SimpleSingletonProvider<MoveArrowManager>.inst;
                if (arrowMgr == null || !arrowMgr.IsSelectDir() || arrowMgr.ArrowPool == null) return false;
                for (int i = 0; i < arrowMgr.ArrowPool.Count; i++)
                {
                    var arrow = arrowMgr.ArrowPool[i];
                    if (arrow == null || arrow.gameObject == null || !arrow.gameObject.activeInHierarchy) continue;
                    if (!validFirstSteps.Contains(arrow.EndLandId)) continue;
                    GObject btn = arrow.Arrow;
                    if (btn == null || btn.isDisposed) continue;

                    ClearPreview(restoreCamera: false, selfChar: null);
                    _cameraMovedByMod = false;
                    btn.onClick.Call();
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal void ClearPreview(bool restoreCamera, Character selfChar)
        {
            _previewGen++;
            _previewLandId = -1;

            try
            {
                for (int i = 0; i < _activeDirectionLines.Count; i++)
                {
                    try { _activeDirectionLines[i]?.DestroyDirection(); } catch { }
                }
                _activeDirectionLines.Clear();
            }
            catch { }

            try
            {
                var roadMgr = SimpleSingletonProvider<RoadLineManager>.inst;
                if (roadMgr != null)
                {
                    roadMgr.CloseAllDirections();
                    roadMgr.ResetAllLineRendererEffect();
                    ClearSelectedStopEffects(roadMgr);
                }
            }
            catch { }

            if (_flashedPassLandId >= 0)
            {
                try
                {
                    var land = SimpleSingletonProvider<LandManager>.inst?.GetLandById(_flashedPassLandId);
                    land?.LandCloseFlash();
                }
                catch { }
                _flashedPassLandId = -1;
            }

            if (restoreCamera && _cameraMovedByMod && selfChar != null)
            {
                _cameraMovedByMod = false;
                try
                {
                    MapCameraGUI.ReturnCameraToCharacter(SimpleSingletonProvider<CameraManager>.inst, selfChar);
                }
                catch { }
            }
        }

        internal void SweepOrphanedDirectionObjectsIfNativeRoadsClosed()
        {
            try
            {
                var roadMgr = SimpleSingletonProvider<RoadLineManager>.inst;
                if (roadMgr != null && FieldRoadLines != null)
                {
                    var lines = FieldRoadLines.GetValue(roadMgr) as IList;
                    if (lines != null && lines.Count > 0) return;
                }

                string effectName = ResolveDirectionEffectName();
                if (string.IsNullOrEmpty(effectName)) return;
                var sceneUi = SimpleSingletonProvider<BattleSceneController>.inst?.SceneUI;
                if (sceneUi == null) return;
                Transform root = sceneUi.transform;
                for (int i = root.childCount - 1; i >= 0; i--)
                {
                    Transform ch = root.GetChild(i);
                    if (ch != null && ch.name.StartsWith(effectName, StringComparison.Ordinal))
                    {
                        UnityEngine.Object.Destroy(ch.gameObject);
                    }
                }
            }
            catch { }
        }

        private bool TryShowManagedTerminalPreview(int targetLandId, int gen)
        {
            var roadMgr = SimpleSingletonProvider<RoadLineManager>.inst;
            if (roadMgr == null) return false;

            bool foundStop = false;
            try
            {
                var stops = FieldStopEffects?.GetValue(roadMgr) as IList;
                if (stops != null)
                {
                    for (int i = 0; i < stops.Count; i++)
                    {
                        if (!(stops[i] is StopEffectData sd)) continue;
                        var wse = FieldWalkStopEffect?.GetValue(sd) as WalkStopEffect;
                        if (wse != null && wse.SelectedEffect != null)
                        {
                            bool match = sd.Terminal == targetLandId;
                            wse.SelectedEffect.SetActive(match);
                            if (match) foundStop = true;
                        }
                    }
                }
            }
            catch { }

            if (!foundStop) return false;

            try
            {
                roadMgr.CloseAllDirections();
                roadMgr.ShrinkUnselectedLineRendererEffect(targetLandId);
            }
            catch { }

            var rawLines = roadMgr.GetTargetPathsByTerminal(targetLandId);
            if (rawLines == null || rawLines.Count == 0) return true;

            var pathList = new List<IList<int>>(rawLines.Count);
            for (int i = 0; i < rawLines.Count; i++)
            {
                pathList.Add(rawLines[i]?.Path);
            }
            var chosenIdx = RouteNavigationMath.SelectRepresentativePathIndices(pathList, 4);
            string effectName = ResolveDirectionEffectName();
            if (!string.IsNullOrEmpty(effectName))
            {
                for (int i = 0; i < chosenIdx.Count; i++)
                {
                    RoadLineData line = rawLines[chosenIdx[i]];
                    if (line != null)
                    {
                        SpawnGuardedDirectionAsync(line, effectName, gen).Forget();
                    }
                }
            }
            return true;
        }

        private async UniTaskVoid SpawnGuardedDirectionAsync(RoadLineData line, string effectName, int gen)
        {
            try
            {
                await line.InstantiateDirection(effectName);
                if (gen != _previewGen || !CanKeepPreviewAlive())
                {
                    try { line.DestroyDirection(); } catch { }
                    return;
                }
                _activeDirectionLines.Add(line);
            }
            catch { }
        }

        private bool CanKeepPreviewAlive()
        {
            try
            {
                if (SimpleSingletonProvider<SceneManager>.inst?.currentType?.Value != SceneType.Battle) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm?.room?.roomController?.roomStateType != RoomStateType.RUNNING) return false;
                var self = gm.battle?.GetSelfPlayerData();
                return self?.CharacterInst != null && self.CharacterInst.canStep > 0;
            }
            catch { return false; }
        }

        private static void ClearSelectedStopEffects(RoadLineManager roadMgr)
        {
            try
            {
                var stops = FieldStopEffects?.GetValue(roadMgr) as IList;
                if (stops == null) return;
                for (int i = 0; i < stops.Count; i++)
                {
                    if (stops[i] is StopEffectData sd)
                    {
                        var wse = FieldWalkStopEffect?.GetValue(sd) as WalkStopEffect;
                        if (wse != null && wse.SelectedEffect != null)
                        {
                            wse.SelectedEffect.SetActive(false);
                        }
                    }
                }
            }
            catch { }
        }

        private string ResolveDirectionEffectName()
        {
            if (_directionEffectName != null) return _directionEffectName;
            try
            {
                var cfg = UIHelper.GetEffectDataConfigure(2002);
                _directionEffectName = cfg != null ? (cfg.EffectName ?? string.Empty) : string.Empty;
            }
            catch
            {
                _directionEffectName = string.Empty;
            }
            return _directionEffectName;
        }
    }
}
