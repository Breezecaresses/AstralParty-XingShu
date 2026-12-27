using System;
using System.Collections.Generic;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Normal-movement destination navigation bar &amp; multi-fork auto-walk controller for `action-assist`.
    /// Integrates QuickRoute's destination-grouped top bar, two-tap preview/auto-go, multi-fork continuation,
    /// and FreeCamera-safe camera preview with XingShu's dark-glass UI, XingShuOverlayInput protection,
    /// zero-lazy-creation modal guards, and full PC + Android PE touch ergonomics.
    /// </summary>
    internal sealed class ActionAssistRouteNavController
    {
        private readonly ActionAssistRouteBridge _bridge = new ActionAssistRouteBridge();

        private const double ComputeInterval = 0.14;
        private const double ForkEntryDelay = 0.10;
        private const double ForkClickCooldown = 1.20;
        private const double TurnAwayResetGrace = 0.35;
        private const double StepZeroResetGrace = 0.65;
        private const double TargetMissingGrace = 0.35;

        private bool _navEnabled = XingShuConfigKeys.ActionAssistNavBarEnabledDefault;
        private bool _autoGoEnabled = XingShuConfigKeys.ActionAssistAutoGoDefault;
        private bool _cameraPreviewEnabled = XingShuConfigKeys.ActionAssistCameraPreviewDefault;
        private float _offsetY = XingShuConfigKeys.ActionAssistNavOffsetYDefault;
        private float _scale = XingShuConfigKeys.ActionAssistNavScaleDefault;

        // Movement & lock state machine
        private List<RouteNavGroup> _groups = new List<RouteNavGroup>();
        private int _lockedLandId = -1;
        private bool _lockedIsPassThrough;
        private bool _isAutoMoving;
        private int _lockedRound = -1;
        private int _lastStableStep;
        private int _lastStandLandId = -1;
        private double _nextComputeAt;
        private double _turnAwaySince = -1.0;
        private double _stepZeroSince = -1.0;
        private double _targetMissingSince = -1.0;
        private bool _wasForkSelecting;
        private double _forkEnteredAt;
        private string _lastForkClickKey = string.Empty;
        private double _lastForkClickAt;
        private bool _wasMoving;
        private string _lastHudSig = string.Empty;

        // FairyGUI HUD elements
        private GComponent _barRoot;
        private GComponent _dropdownLayer;
        private GComponent _dropdownRoot;
        private int _openDropdownLandType = int.MinValue;
        private float _barWidth;
        private float _barHeight;
        private float _lastRootW;
        private float _lastRootH;

        internal void Configure(bool navEnabled, bool autoGo, bool cameraPreview, float offsetY, float scale)
        {
            bool visualChanged = _navEnabled != navEnabled
                || _autoGoEnabled != autoGo
                || Mathf.Abs(_offsetY - offsetY) > 0.5f
                || Mathf.Abs(_scale - scale) > 0.01f;

            _navEnabled = navEnabled;
            _autoGoEnabled = autoGo;
            _cameraPreviewEnabled = cameraPreview;
            _offsetY = Mathf.Clamp(offsetY, XingShuConfigKeys.ActionAssistNavOffsetYMin, XingShuConfigKeys.ActionAssistNavOffsetYMax);
            _scale = Mathf.Clamp(scale, XingShuConfigKeys.ActionAssistNavScaleMin, XingShuConfigKeys.ActionAssistNavScaleMax);

            if (!_navEnabled)
            {
                ResetState(restoreCamera: true);
                HideHud();
            }
            else if (visualChanged)
            {
                _lastHudSig = string.Empty;
            }
        }

        internal void Tick(bool masterEnabled)
        {
            if (!masterEnabled || !_navEnabled)
            {
                if (_barRoot != null || _lockedLandId >= 0 || _bridge.HasPreview)
                {
                    ResetState(restoreCamera: true);
                    HideHud();
                }
                return;
            }

            double now = ThinkingClock.RealSeconds();
            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var sceneMgr = SimpleSingletonProvider<SceneManager>.inst;
            if (gm == null || sceneMgr == null || sceneMgr.currentType == null || sceneMgr.currentType.Value != SceneType.Battle
                || gm.room?.roomController?.roomStateType != RoomStateType.RUNNING
                || gm.battle == null || gm.account == null
                || (gm.replay != null && gm.replay.Session != null && gm.replay.Session.IsReplay))
            {
                if (_wasMoving || _lockedLandId >= 0 || _barRoot != null)
                {
                    ResetState(restoreCamera: false);
                    HideHud();
                }
                return;
            }

            long selfId = gm.account.GetPlayerID();
            var selfData = gm.battle.GetSelfPlayerData();
            var selfChar = selfData?.CharacterInst;
            var standLand = selfChar?.standLand;
            bool isMyTurn = gm.battle.curPlayerId == selfId && (gm.watch == null || !gm.watch.PlayerIsWatcher());
            int curRound = gm.room?.curRoomInfo?.Round ?? 0;

            // Round changed -> clean reset
            if (_lockedRound >= 0 && curRound != _lockedRound)
            {
                ResetState(restoreCamera: false);
                HideHud();
                return;
            }

            // Not our turn grace period
            if (!isMyTurn || selfChar == null || standLand == null)
            {
                if (_turnAwaySince < 0f) _turnAwaySince = now;
                if (now - _turnAwaySince >= TurnAwayResetGrace)
                {
                    if (_wasMoving) _bridge.SweepOrphanedDirectionObjectsIfNativeRoadsClosed();
                    ResetState(restoreCamera: false);
                    HideHud();
                }
                else
                {
                    SetHudVisible(false);
                }
                return;
            }
            _turnAwaySince = -1f;

            // Mid-walk modal open (shop / fight / event / relic / remote dice): keep lock state alive, just hide bar
            if (ActionAssistRouteBridge.IsMidMoveModalOpen())
            {
                SetHudVisible(false);
                CloseDropdown();
                return;
            }

            int steps = selfChar.canStep;
            if (steps <= 0)
            {
                // Release immediately if we landed on our locked tile
                if (_lockedLandId >= 0 && standLand.Id == _lockedLandId)
                {
                    ResetState(restoreCamera: false);
                    HideHud();
                    _bridge.SweepOrphanedDirectionObjectsIfNativeRoadsClosed();
                    return;
                }
                if (_stepZeroSince < 0f) _stepZeroSince = now;
                if (now - _stepZeroSince >= StepZeroResetGrace)
                {
                    if (_wasMoving) _bridge.SweepOrphanedDirectionObjectsIfNativeRoadsClosed();
                    ResetState(restoreCamera: false);
                    HideHud();
                }
                else
                {
                    SetHudVisible(false);
                }
                return;
            }
            _stepZeroSince = -1f;
            _wasMoving = true;

            // Stepped on MoveAgain / extra steps granted -> clear previous lock cleanly
            if (_lastStableStep > 0 && steps > _lastStableStep && _lockedLandId >= 0)
            {
                ResetLockOnly(selfChar, restoreCamera: false);
            }
            _lastStableStep = steps;

            // Pass-through destination arrived -> release lock so remaining steps are free
            if (_lockedLandId >= 0 && _lockedIsPassThrough && standLand.Id == _lockedLandId)
            {
                ResetLockOnly(selfChar, restoreCamera: false);
            }

            bool isFork = ActionAssistRouteBridge.IsForkSelecting();
            if (isFork && !_wasForkSelecting)
            {
                _forkEnteredAt = now;
            }
            _wasForkSelecting = isFork;

            // Skip recompute while character is walking between tiles
            bool midWalk = !isFork && ActionAssistRouteBridge.IsCharacterMidWalk(selfChar);
            if (!midWalk && (now >= _nextComputeAt || standLand.Id != _lastStandLandId))
            {
                _nextComputeAt = now + ComputeInterval;
                _lastStandLandId = standLand.Id;
                RecomputeGroups(gm, selfData, selfChar, standLand, steps, isFork);
            }

            if (_groups.Count == 0)
            {
                SetHudVisible(false);
                return;
            }

            // Revalidate locked target against latest reachable groups
            RouteNavOption lockedOpt = FindOptionByLandId(_lockedLandId);
            if (_lockedLandId >= 0)
            {
                if (lockedOpt == null)
                {
                    if (isFork)
                    {
                        if (_targetMissingSince < 0f) _targetMissingSince = now;
                        if (now - _targetMissingSince >= TargetMissingGrace)
                        {
                            ResetLockOnly(selfChar, restoreCamera: false);
                        }
                    }
                }
                else
                {
                    _targetMissingSince = -1f;
                    // Auto-click matching fork arrow when auto-moving
                    if (_isAutoMoving && _autoGoEnabled && isFork && (now - _forkEnteredAt) >= ForkEntryDelay)
                    {
                        string clickKey = $"{standLand.Id}_{steps}_{lockedOpt.LandId}";
                        if (clickKey != _lastForkClickKey || (now - _lastForkClickAt) >= ForkClickCooldown)
                        {
                            if (_bridge.TryClickForkArrow(lockedOpt.ValidFirstSteps))
                            {
                                _lastForkClickKey = clickKey;
                                _lastForkClickAt = now;
                                CloseDropdown();
                            }
                        }
                    }
                }
            }

            RenderHud(steps, lockedOpt, curRound, standLand.Id, selfChar);
            GuardHudPosition();
        }

        internal void Dispose()
        {
            ResetState(restoreCamera: false);
            HideHud();
        }

        private void RecomputeGroups(
            GameLogicManager gm,
            BattlePlayerData selfData,
            Character selfChar,
            UnitLand standLand,
            int steps,
            bool isFork)
        {
            var landMgr = SimpleSingletonProvider<LandManager>.inst;
            if (landMgr == null || landMgr.NodeDict == null || landMgr.NodeDict.Count == 0)
            {
                _groups.Clear();
                return;
            }

            // Build live occupant sets
            var monsterTiles = new HashSet<int>();
            var playerTiles = new HashSet<int>();
            var hazardTiles = new HashSet<int>();
            long selfId = selfData.player != null ? selfData.player.Id : 0L;
            int selfSlot = selfData.player != null ? selfData.player.Slot : -1;
            bool forceDir = selfData.player?.Hero != null && selfData.player.Hero.ForceDir;

            try
            {
                var pList = gm.battle?.PlayerDatas;
                if (pList != null)
                {
                    for (int i = 0; i < pList.Count; i++)
                    {
                        var p = pList[i];
                        if (p?.player == null) continue;
                        if (p.Property?.HP != null && p.Property.HP.Value <= 0) continue;
                        int nid = p.CharacterInst?.standLand != null ? p.CharacterInst.standLand.Id : p.player.NodeId;
                        if (nid < 0) continue;
                        if (p.characterType == CharacterType.Monster) monsterTiles.Add(nid);
                        else if (p.characterType == CharacterType.Hero && p.player.Id != selfId) playerTiles.Add(nid);
                    }
                }
                var summons = gm.battle?.summon?._landSummonDict;
                if (summons != null)
                {
                    foreach (var kv in summons)
                    {
                        var lbd = kv.Value;
                        if (lbd != null && lbd.LandId >= 0 && (lbd.FinishSummon || (lbd.buffData != null && lbd.buffData.KeepRound != 0)))
                        {
                            hazardTiles.Add(lbd.LandId);
                        }
                    }
                }
            }
            catch { }

            List<int> allowedFirst = null;
            if (isFork)
            {
                var arrows = ActionAssistRouteBridge.ReadActiveForkArrowTargets();
                if (arrows.Count >= 2) allowedFirst = arrows;
            }
            var nativeStops = ActionAssistRouteBridge.ReadNativeStopTerminals();

            var metaCache = new Dictionary<int, RouteNavTileMeta>(64);
            Func<int, RouteNavTileMeta> metaResolver = nid =>
            {
                if (metaCache.TryGetValue(nid, out var cached)) return cached;
                UnitLand land = null;
                landMgr.NodeDict.TryGetValue(nid, out land);
                if (land == null || land.Disable)
                {
                    var empty = new RouteNavTileMeta { NodeId = -1 };
                    metaCache[nid] = empty;
                    return empty;
                }
                int lt = (int)land.LandType;
                string typeName = ResolveLandTypeName(land);
                string iconUrl = string.Empty;
                try { iconUrl = land.GetLandIcon() ?? string.Empty; } catch { }
                var meta = new RouteNavTileMeta
                {
                    NodeId = nid,
                    LandType = lt,
                    TypeName = typeName,
                    IconUrl = iconUrl,
                    IsSelfBorn = land.LandType == LandType.Born && selfSlot >= 0 && land.PlayerSerialNumber == selfSlot,
                    IsFillingStation = land.LandType == LandType.FillingStation,
                    HasMonster = monsterTiles.Contains(nid),
                    HasHazard = hazardTiles.Contains(nid),
                    HasOtherPlayer = playerTiles.Contains(nid),
                };
                metaCache[nid] = meta;
                return meta;
            };

            Func<int, int, IList<int>> nextResolver = (cur, prev) =>
            {
                if (!landMgr.NodeDict.TryGetValue(cur, out var land) || land == null || land.Disable) return null;
                try
                {
                    var cand = land.CanSelectedLandId(prev);
                    if (cand != null && cand.Count > 0) return FilterEnabled(landMgr, cand);
                }
                catch { }
                return FilterEnabled(landMgr, land.AdjacencyLandIds);
            };

            _groups = RouteNavigationMath.SolveGroups(
                standLand.Id,
                selfChar.fromLandId,
                forceDir,
                steps,
                nextResolver,
                metaResolver,
                allowedFirst,
                nativeStops,
                ActionAssistRouteBridge.ReadNativeFirstStepsForTerminal);
        }

        private static List<int> FilterEnabled(LandManager mgr, IList<int> ids)
        {
            if (ids == null || ids.Count == 0) return null;
            var res = new List<int>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                if (mgr.NodeDict.TryGetValue(id, out var l) && l != null && !l.Disable)
                {
                    res.Add(id);
                }
            }
            return res;
        }

        private static string ResolveLandTypeName(UnitLand land)
        {
            if (land == null) return "地块";
            try
            {
                int lt = (int)land.LandType;
                if (StaticConfigure.Land?.InfoDict != null && StaticConfigure.Land.InfoDict.TryGetValue(lt, out var cfg) && cfg != null && cfg.NameID > 0)
                {
                    string loc = cfg.NameID.GetLocal(UIStringType.Land);
                    if (!string.IsNullOrEmpty(loc)) return ShortenLandLabel(loc);
                }
            }
            catch { }
            return ShortenLandLabel(land.LandType.ToString());
        }

        private static string ShortenLandLabel(string name)
        {
            if (string.IsNullOrEmpty(name)) return "格";
            if (name.Length > 5) return name.Substring(0, 5);
            return name;
        }

        private RouteNavOption FindOptionByLandId(int landId)
        {
            if (landId < 0) return null;
            for (int g = 0; g < _groups.Count; g++)
            {
                var opts = _groups[g].Options;
                for (int i = 0; i < opts.Count; i++)
                {
                    if (opts[i].LandId == landId) return opts[i];
                }
            }
            return null;
        }

        // =====================================================================
        // User Click Interaction (Two-Tap Preview -> Auto-Walk)
        // =====================================================================

        private void OnOptionClicked(RouteNavOption opt, int curRound, int standLandId, Character selfChar)
        {
            if (opt == null) return;
            CloseDropdown();

            // Clicking already auto-moving target cancels it cleanly
            if (_isAutoMoving && _lockedLandId == opt.LandId)
            {
                ResetLockOnly(selfChar, restoreCamera: true);
                _lastHudSig = string.Empty;
                return;
            }

            // Second tap on already previewed target -> start auto-go!
            if (_lockedLandId == opt.LandId && !_isAutoMoving && _autoGoEnabled)
            {
                if (_cameraPreviewEnabled && ActionAssistRouteBridge.IsForkSelecting() && !_bridge.CameraMovedByMod)
                {
                    // Camera couldn't glide on 1st click because Cinemachine was blending; preview first!
                    _bridge.TryPreviewOption(opt, standLandId, moveCamera: true, out _);
                    _lastHudSig = string.Empty;
                    return;
                }
                StartAutoGo(opt, curRound, standLandId);
                return;
            }

            // First tap: lock target + preview 3D trail + glide camera
            _lockedLandId = opt.LandId;
            _lockedIsPassThrough = opt.IsPassThrough;
            _isAutoMoving = false;
            _lockedRound = curRound;
            _targetMissingSince = -1f;
            _bridge.TryPreviewOption(opt, standLandId, moveCamera: _cameraPreviewEnabled, out _);
            _lastHudSig = string.Empty;
        }

        private void StartAutoGo(RouteNavOption opt, int curRound, int standLandId)
        {
            if (opt == null) return;
            _lockedLandId = opt.LandId;
            _lockedIsPassThrough = opt.IsPassThrough;
            _isAutoMoving = true;
            _lockedRound = curRound;
            _lastForkClickKey = string.Empty;
            _lastHudSig = string.Empty;

            if (ActionAssistRouteBridge.IsForkSelecting())
            {
                if (_bridge.TryClickForkArrow(opt.ValidFirstSteps))
                {
                    _lastForkClickKey = $"{standLandId}_{_lastStableStep}_{opt.LandId}";
                    _lastForkClickAt = ThinkingClock.RealSeconds();
                }
            }
        }

        private void ResetLockOnly(Character selfChar, bool restoreCamera)
        {
            _lockedLandId = -1;
            _lockedIsPassThrough = false;
            _isAutoMoving = false;
            _targetMissingSince = -1f;
            _lastForkClickKey = string.Empty;
            _bridge.ClearPreview(restoreCamera, selfChar);
            CloseDropdown();
            _lastHudSig = string.Empty;
        }

        private void ResetState(bool restoreCamera)
        {
            Character selfChar = null;
            if (restoreCamera)
            {
                try { selfChar = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.GetSelfPlayerData()?.CharacterInst; } catch { }
            }
            _groups.Clear();
            _lockedLandId = -1;
            _lockedIsPassThrough = false;
            _isAutoMoving = false;
            _lockedRound = -1;
            _lastStableStep = 0;
            _lastStandLandId = -1;
            _turnAwaySince = -1f;
            _stepZeroSince = -1f;
            _targetMissingSince = -1f;
            _wasForkSelecting = false;
            _wasMoving = false;
            _lastForkClickKey = string.Empty;
            _lastHudSig = string.Empty;
            _bridge.ClearPreview(restoreCamera, selfChar);
            CloseDropdown();
        }

        // =====================================================================
        // Dark-Glass Responsive FairyGUI Top Navigation Bar
        // =====================================================================

        private float S(float v) => v * _scale;
        private int SFont(float v) => Mathf.Max(11, Mathf.RoundToInt(v * _scale));

        private void RenderHud(int steps, RouteNavOption lockedOpt, int curRound, int standLandId, Character selfChar)
        {
            if (GRoot.inst == null) return;

            string sig = BuildHudSignature(steps, lockedOpt);
            if (_barRoot != null && !_barRoot.isDisposed && sig == _lastHudSig)
            {
                _barRoot.visible = true;
                return;
            }
            _lastHudSig = sig;
            RebuildBar(steps, lockedOpt, curRound, standLandId, selfChar);
        }

        private string BuildHudSignature(int steps, RouteNavOption lockedOpt)
        {
            var sb = new System.Text.StringBuilder(160);
            sb.Append(steps).Append('|').Append(_lockedLandId).Append('|').Append(_isAutoMoving ? '1' : '0')
              .Append('|').Append(_autoGoEnabled ? '1' : '0')
              .Append('|').Append(_openDropdownLandType)
              .Append('|').Append(Mathf.RoundToInt(_scale * 100f))
              .Append('|').Append(Mathf.RoundToInt(_offsetY));
            for (int i = 0; i < _groups.Count; i++)
            {
                var g = _groups[i];
                sb.Append(';').Append(g.LandType).Append(':').Append(g.Options.Count);
                if (g.Options.Count == 1)
                {
                    var o = g.Options[0];
                    sb.Append('#').Append(o.LandId).Append(o.HasMonster ? 'M' : '_').Append(o.HasHazard ? 'H' : '_');
                }
            }
            if (lockedOpt != null) sb.Append("->").Append(lockedOpt.DisplayLabel);
            return sb.ToString();
        }

        private void RebuildBar(int steps, RouteNavOption lockedOpt, int curRound, int standLandId, Character selfChar)
        {
            if (_barRoot != null && !_barRoot.isDisposed) _barRoot.Dispose();
            _barRoot = null;

            bool mobile = Application.isMobilePlatform;
            float btnH = S(mobile ? 52f : 44f);
            float padX = S(10f);
            float padY = S(7f);
            float gapX = S(7f);
            float gapY = S(6f);
            float maxBarW = Mathf.Min(S(1280f), Mathf.Max(360f, GRoot.inst.width - 36f));

            var bar = new GComponent
            {
                name = "__xs_action_nav_bar__",
                opaque = true,
                touchable = true,
                sortingOrder = 505,
            };

            // Collect ordered pill widgets so we can wrap cleanly into rows
            var items = new List<GComponent>(_groups.Count + 4);

            // 1. Status badge
            string statusText;
            int statusAccentRgb;
            int statusTextRgb;
            if (lockedOpt != null && _isAutoMoving)
            {
                statusText = $"剩{steps}步 · 锁定→{lockedOpt.DisplayLabel}";
                statusAccentRgb = ComicChrome.Mint;
                statusTextRgb = ComicChrome.MintSoft;
            }
            else if (lockedOpt != null)
            {
                statusText = $"剩{steps}步 · 预览:{lockedOpt.DisplayLabel}";
                statusAccentRgb = ComicChrome.Sky;
                statusTextRgb = ComicChrome.SkySoft;
            }
            else
            {
                statusText = $"剩{steps}步 · 选目标";
                statusAccentRgb = ComicChrome.Lit;
                statusTextRgb = ComicChrome.Lit;
            }
            items.Add(BuildTextPill(statusText, btnH, ComicChrome.Plate, statusAccentRgb, statusTextRgb, null, isAction: false));

            // 2. Destination group buttons
            for (int g = 0; g < _groups.Count; g++)
            {
                RouteNavGroup grp = _groups[g];
                bool groupSelected = lockedOpt != null && lockedOpt.LandType == grp.LandType;
                if (grp.Options.Count == 1)
                {
                    RouteNavOption single = grp.Options[0];
                    items.Add(BuildDestinationButton(
                        single.DisplayLabel,
                        single.IconUrl,
                        btnH,
                        selected: groupSelected,
                        autoMoving: groupSelected && _isAutoMoving,
                        hasMonster: single.HasMonster,
                        hasHazard: single.HasHazard,
                        isSelfBorn: single.IsSelfBorn,
                        () => OnOptionClicked(single, curRound, standLandId, selfChar)));
                }
                else
                {
                    string lbl = $"{grp.TypeName}×{grp.Options.Count} ▾";
                    bool anyMonster = false;
                    bool anyHazard = false;
                    for (int k = 0; k < grp.Options.Count; k++)
                    {
                        if (grp.Options[k].HasMonster) anyMonster = true;
                        if (grp.Options[k].HasHazard) anyHazard = true;
                    }
                    GComponent grpBtn = null;
                    grpBtn = BuildDestinationButton(
                        lbl,
                        grp.IconUrl,
                        btnH,
                        selected: groupSelected,
                        autoMoving: groupSelected && _isAutoMoving,
                        hasMonster: anyMonster,
                        hasHazard: anyHazard,
                        isSelfBorn: false,
                        () => ToggleGroupDropdown(grp, grpBtn, curRound, standLandId, selfChar));
                    items.Add(grpBtn);
                }
            }

            // 3. Contextual "前往" and "取消" buttons when an option is selected
            if (lockedOpt != null)
            {
                if (!_isAutoMoving && _autoGoEnabled)
                {
                    items.Add(BuildTextPill(
                        "前往",
                        btnH,
                        ComicChrome.Mint,
                        ComicChrome.Ink,
                        ComicChrome.Text,
                        () => StartAutoGo(lockedOpt, curRound, standLandId),
                        isAction: true));
                }
                items.Add(BuildTextPill(
                    "取消",
                    btnH,
                    ComicChrome.Crimson,
                    ComicChrome.Ink,
                    ComicChrome.Text,
                    () => ResetLockOnly(selfChar, restoreCamera: true),
                    isAction: true));
            }

            // Wrap rows
            float curX = padX;
            float curY = padY;
            float maxUsedX = padX;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (i > 0 && curX + it.width + padX > maxBarW)
                {
                    curX = padX;
                    curY += btnH + gapY;
                }
                it.SetXY(curX, curY);
                curX += it.width + gapX;
                if (curX - gapX > maxUsedX) maxUsedX = curX - gapX;
            }

            _barWidth = Mathf.Clamp(maxUsedX + padX, S(220f), maxBarW);
            _barHeight = curY + btnH + padY;

            // PR #13 opaque die-cut comic shell
            ComicChrome.AddPlate(bar, 0f, 0f, _barWidth, _barHeight,
                faceRgb: ComicChrome.Face, corner: S(12f), rim: 2.8f, dieCut: true, halftone: true);

            for (int i = 0; i < items.Count; i++) bar.AddChild(items[i]);

            LockSize(bar, _barWidth, _barHeight);
            GRoot.inst.AddChild(bar);
            XingShuOverlayInput.Protect(bar);
            _barRoot = bar;
            PlaceBar();
        }

        private GComponent BuildTextPill(string text, float h, int faceRgb, int innerRingRgb, int textRgb, Action onClick, bool isAction)
        {
            int fs = SFont(Application.isMobilePlatform ? 15f : 13.5f);
            float w = EstimateTextWidth(text, fs) + S(24f);
            var comp = new GComponent { opaque = true, touchable = onClick != null };
            comp.SetSize(w, h);

            ComicChrome.AddPlate(comp, 0f, 0f, w, h,
                faceRgb: faceRgb,
                corner: S(9f),
                rim: 2.4f,
                borderRgb: ComicChrome.Ink,
                dieCut: false,
                halftone: true,
                innerRingRgb: isAction ? -1 : innerRingRgb,
                innerRingW: 1.6f);

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = text,
            };
            ComicChrome.ApplyLabelStyle(lbl, fs, textRgb, bold: true, stroke: 1.5f);
            lbl.SetSize(w - S(8f), h);
            lbl.SetXY(S(4f), 0f);
            comp.AddChild(lbl);

            if (onClick != null)
            {
                comp.onClick.Add(ctx =>
                {
                    ctx?.StopPropagation();
                    try { onClick(); } catch { }
                });
            }
            return comp;
        }

        private GComponent BuildDestinationButton(
            string label,
            string iconUrl,
            float h,
            bool selected,
            bool autoMoving,
            bool hasMonster,
            bool hasHazard,
            bool isSelfBorn,
            Action onClick)
        {
            int fs = SFont(Application.isMobilePlatform ? 15f : 13.5f);
            float iconSz = S(Application.isMobilePlatform ? 30f : 26f);
            bool hasIcon = !string.IsNullOrEmpty(iconUrl);
            float leftPad = S(8f);
            float textX = hasIcon ? leftPad + iconSz + S(6f) : leftPad;
            float textW = EstimateTextWidth(label, fs) + S(8f);
            float w = textX + textW + S(8f);

            int faceRgb = autoMoving
                ? ComicChrome.MintDeep
                : selected
                    ? ComicChrome.SkyDeep
                    : ComicChrome.Card;
            int ringRgb = autoMoving
                ? ComicChrome.Mint
                : selected
                    ? ComicChrome.Sky
                    : isSelfBorn
                        ? ComicChrome.Lit
                        : -1;

            var comp = new GComponent { opaque = true, touchable = true };
            comp.SetSize(w, h);

            ComicChrome.AddPlate(comp, 0f, 0f, w, h,
                faceRgb: faceRgb,
                corner: S(9f),
                rim: 2.3f,
                borderRgb: ComicChrome.Ink,
                dieCut: false,
                halftone: true,
                innerRingRgb: ringRgb,
                innerRingW: selected || autoMoving ? 2.0f : 1.5f);

            if (hasIcon)
            {
                GLoader loader = new global::UI.TextureLoader
                {
                    touchable = false,
                    autoSize = false,
                    fill = FillType.Scale,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                    url = iconUrl,
                };
                loader.SetSize(iconSz, iconSz);
                loader.SetXY(leftPad, (h - iconSz) * 0.5f);
                comp.AddChild(loader);
            }

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Left,
                verticalAlign = VertAlignType.Middle,
                text = label,
            };
            ComicChrome.ApplyLabelStyle(lbl, fs, ComicChrome.Text, bold: selected || autoMoving, stroke: 1.4f);
            lbl.SetSize(textW, h);
            lbl.SetXY(textX, 0f);
            comp.AddChild(lbl);

            // Crisp comic risk dot indicator for monster (red) or hazard (amber)
            if (hasMonster || hasHazard)
            {
                float dot = S(10f);
                ComicChrome.AddRingCircle(comp, w - dot * 0.5f - S(3f), S(3f) + dot * 0.5f, dot,
                    faceRgb: hasMonster ? ComicChrome.Crimson : ComicChrome.Amber,
                    ringRgb: ComicChrome.Edge,
                    ringWidth: 1.4f,
                    outerInk: true);
            }

            comp.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                try { onClick?.Invoke(); } catch { }
            });
            return comp;
        }

        private void ToggleGroupDropdown(RouteNavGroup grp, GComponent anchorBtn, int curRound, int standLandId, Character selfChar)
        {
            if (_openDropdownLandType == grp.LandType && _dropdownRoot != null && !_dropdownRoot.isDisposed)
            {
                CloseDropdown();
                return;
            }
            CloseDropdown();
            if (GRoot.inst == null || anchorBtn == null || anchorBtn.isDisposed) return;

            _openDropdownLandType = grp.LandType;
            bool mobile = Application.isMobilePlatform;
            float rowH = S(mobile ? 46f : 38f);
            float pad = S(8f);
            float gap = S(5f);
            int fs = SFont(mobile ? 15f : 13.5f);
            float iconSz = S(mobile ? 26f : 22f);

            float maxW = S(180f);
            var rowTexts = new string[grp.Options.Count];
            for (int i = 0; i < grp.Options.Count; i++)
            {
                var opt = grp.Options[i];
                string tag = string.Empty;
                if (opt.HasMonster) tag += " [怪]";
                if (opt.HasHazard) tag += " [障]";
                if (_lockedLandId == opt.LandId)
                {
                    tag += _isAutoMoving ? " · 前往中" : (_autoGoEnabled ? " · 再点前往" : " · 预览中");
                }
                rowTexts[i] = opt.DisplayLabel + tag;
                float need = iconSz + S(34f) + EstimateTextWidth(rowTexts[i], fs);
                if (need > maxW) maxW = need;
            }
            maxW = Mathf.Min(maxW, S(340f));

            float dropW = maxW + pad * 2f;
            float dropH = pad * 2f + grp.Options.Count * rowH + Mathf.Max(0, grp.Options.Count - 1) * gap;

            var dropLayer = new GComponent
            {
                name = "__xs_action_nav_dropdown_layer__",
                opaque = false,
                touchable = true,
                sortingOrder = 515,
            };
            dropLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(dropLayer);

            var drop = new GComponent
            {
                name = "__xs_action_nav_dropdown__",
                opaque = true,
                touchable = true,
            };

            ComicChrome.AddPlate(drop, 0f, 0f, dropW, dropH,
                faceRgb: ComicChrome.Face, corner: S(10f), rim: 2.6f, dieCut: false, halftone: true,
                innerRingRgb: ComicChrome.Sky, innerRingW: 1.6f);

            for (int i = 0; i < grp.Options.Count; i++)
            {
                RouteNavOption opt = grp.Options[i];
                bool sel = _lockedLandId == opt.LandId;
                var row = BuildDestinationButton(
                    rowTexts[i],
                    opt.IconUrl,
                    rowH,
                    selected: sel,
                    autoMoving: sel && _isAutoMoving,
                    hasMonster: opt.HasMonster,
                    hasHazard: opt.HasHazard,
                    isSelfBorn: opt.IsSelfBorn,
                    () => OnOptionClicked(opt, curRound, standLandId, selfChar));
                row.SetSize(maxW, rowH);
                row.SetXY(pad, pad + i * (rowH + gap));
                drop.AddChild(row);
            }

            LockSize(drop, dropW, dropH);
            dropLayer.AddChild(drop);
            XingShuOverlayInput.Protect(drop);

            Vector2 globalPos = anchorBtn.LocalToGlobal(Vector2.zero);
            Vector2 rootPos = GRoot.inst.GlobalToLocal(globalPos);
            float x = Mathf.Clamp(rootPos.x, 12f, Mathf.Max(12f, GRoot.inst.width - dropW - 12f));
            float y = Mathf.Clamp(rootPos.y + anchorBtn.height + S(6f), 12f, Mathf.Max(12f, GRoot.inst.height - dropH - 12f));
            drop.SetXY(x, y);
            _dropdownLayer = dropLayer;
            _dropdownRoot = drop;
        }

        private void CloseDropdown()
        {
            _openDropdownLandType = int.MinValue;
            if (_dropdownRoot != null)
            {
                try { if (!_dropdownRoot.isDisposed) _dropdownRoot.Dispose(); } catch { }
                _dropdownRoot = null;
            }
            if (_dropdownLayer != null)
            {
                try { if (!_dropdownLayer.isDisposed) _dropdownLayer.Dispose(); } catch { }
                _dropdownLayer = null;
            }
        }

        private void PlaceBar()
        {
            if (_barRoot == null || _barRoot.isDisposed || GRoot.inst == null) return;
            _lastRootW = GRoot.inst.width;
            _lastRootH = GRoot.inst.height;
            float anchorY = ComputeTopAnchorY() + _offsetY;
            float x = Mathf.Clamp((GRoot.inst.width - _barWidth) * 0.5f, 12f, Mathf.Max(12f, GRoot.inst.width - _barWidth - 12f));
            float y = Mathf.Clamp(anchorY, 16f, Mathf.Max(16f, GRoot.inst.height - _barHeight - 24f));
            _barRoot.SetXY(x, y);
        }

        private void GuardHudPosition()
        {
            if (GRoot.inst != null && _dropdownLayer != null && !_dropdownLayer.isDisposed)
            {
                _dropdownLayer.SetXY(0f, 0f);
                if (_dropdownLayer.width != GRoot.inst.width || _dropdownLayer.height != GRoot.inst.height)
                {
                    _dropdownLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                }
            }
            if (_barRoot == null || _barRoot.isDisposed || !_barRoot.visible) return;
            bool rootChanged = GRoot.inst != null
                && (Mathf.Abs(GRoot.inst.width - _lastRootW) > 1f || Mathf.Abs(GRoot.inst.height - _lastRootH) > 1f);
            if (rootChanged || Mathf.Abs(_barRoot.width - _barWidth) > 1.5f || Mathf.Abs(_barRoot.height - _barHeight) > 1.5f)
            {
                LockSize(_barRoot, _barWidth, _barHeight);
                PlaceBar();
            }
        }

        private static float ComputeTopAnchorY()
        {
            float fallback = 112f;
            try
            {
                var ui = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.battleInfo?.UIObject;
                var modeComp = ui?.com_GameModeComponent;
                if (modeComp == null || modeComp.isDisposed || GRoot.inst == null) return fallback;
                float maxBottom = 0f;
                for (int i = 0; i < modeComp.numChildren; i++)
                {
                    var ch = modeComp.GetChildAt(i);
                    if (ch == null || ch.isDisposed || !ch.visible || ch.height <= 10f) continue;
                    Vector2 gBottom = ch.LocalToGlobal(new Vector2(0f, ch.height));
                    Vector2 local = GRoot.inst.GlobalToLocal(gBottom);
                    if (local.y > maxBottom) maxBottom = local.y;
                }
                if (maxBottom > 20f)
                {
                    return Mathf.Clamp(maxBottom + 12f, 96f, 260f);
                }
            }
            catch { }
            return fallback;
        }

        private static void LockSize(GObject obj, float w, float h)
        {
            if (obj == null || obj.isDisposed) return;
            int iw = Mathf.RoundToInt(w);
            int ih = Mathf.RoundToInt(h);
            obj.minWidth = iw;
            obj.maxWidth = iw;
            obj.minHeight = ih;
            obj.maxHeight = ih;
            obj.SetSize(w, h);
        }

        private static float EstimateTextWidth(string text, int fontSize)
        {
            if (string.IsNullOrEmpty(text)) return fontSize * 2f;
            float units = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                units += text[i] > 127 ? 1.05f : 0.62f;
            }
            return units * fontSize;
        }

        private void SetHudVisible(bool visible)
        {
            if (_barRoot != null && !_barRoot.isDisposed) _barRoot.visible = visible;
            if (!visible) CloseDropdown();
        }

        private void HideHud()
        {
            CloseDropdown();
            if (_barRoot != null)
            {
                try { if (!_barRoot.isDisposed) _barRoot.Dispose(); } catch { }
                _barRoot = null;
            }
            _lastHudSig = string.Empty;
        }
    }
}
