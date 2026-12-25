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
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Standalone official module (<c>monster-fork-arrows</c>): renders crisp directional
    /// Red (1st) / Yellow (2nd) / Green (3rd) [and Sky Blue (4th) on 4-way junctions] arrows
    /// directly on every map fork intersection in battle.
    ///
    /// Strictly read-only &amp; non-intrusive:
    /// - Never modifies <c>UnitLand</c>, <c>CharacterMove._walkDirections</c>, or <c>EffectManager</c>.
    /// - Uses native FairyGUI vector <c>GGraph.DrawPolygon</c> projected from 3D tile coordinates,
    ///   guaranteeing 100% compatibility across PC DX11/12 &amp; Android PE Vulkan/GLES and smooth
    ///   free-camera pan/zoom alignment.
    /// - Automatically hides during combat (<c>FightWindow</c>) and cleans up 100% when disabled/unloaded.
    /// </summary>
    public sealed class MonsterForkArrowRuntime : MonoBehaviour
    {
        private sealed class ArrowVisual
        {
            public ForkArrowSpec Spec;
            public GGraph Arrow;
            public GGraph BadgeBg;
            public GTextField BadgeTxt;
            public Vector3 StartWorld;
            public Vector3 TipWorld;
            public bool HasWorldCoords;
        }

        // Clockwise 7-vertex sleek tactical dart arrow in FairyGUI Y-down space (42 x 26, center y = 13).
        // Zero collinear vertices -> 100% clean ear-clipping triangulation and sharp dark stroke outline.
        private static readonly List<Vector2> CanonicalArrowPolygon = new List<Vector2>
        {
            new Vector2(2f, 9f),
            new Vector2(23f, 9f),
            new Vector2(20f, 2f),
            new Vector2(40f, 13f),
            new Vector2(20f, 24f),
            new Vector2(23f, 17f),
            new Vector2(2f, 17f),
        };

        private static MonsterForkArrowRuntime _instance;

        private static bool _enabled = XingShuConfigKeys.MonsterForkArrowsEnabledDefault;
        private static bool _pveOnly = XingShuConfigKeys.MonsterForkArrowsPveOnlyDefault;
        private static bool _showRankNumber = XingShuConfigKeys.MonsterForkArrowsShowRankNumberDefault;
        private static bool _showToggle = XingShuConfigKeys.MonsterForkArrowsShowToggleDefault;
        private static bool _uiLocked = XingShuConfigKeys.MonsterForkArrowsUiLockedDefault;
        private static float _arrowScale = XingShuConfigKeys.MonsterForkArrowsScaleDefault;
        private static float _arrowAlpha = XingShuConfigKeys.MonsterForkArrowsAlphaDefault;
        private static float _toggleX = XingShuConfigKeys.MonsterForkArrowsToggleXDefault;
        private static float _toggleY = XingShuConfigKeys.MonsterForkArrowsToggleYDefault;
        private static bool _prefsLoaded;

        private readonly List<ArrowVisual> _visuals = new List<ArrowVisual>();
        private ulong _lastGraphFingerprint;
        private int _lastNodeCount = -1;
        private bool _visualStyleDirty = true;
        private object _room;
        private double _nextScanReal;
        private string _summary = "等待进入对局";

        // Draggable / lockable quick toggle pill
        private GComponent _toggleRoot;
        private PanelCanvas _togglePlate;
        private GTextField _toggleTxt;
        private float _toggleW = 138f;
        private float _toggleH = 30f;
        private int _toggleTouchId = int.MinValue;
        private bool _toggleDragging;
        private Vector2 _toggleTouchStartLocal;
        private Vector2 _toggleOriginAtTouch;

        public static bool IsEnabled { get { LoadPrefs(); return _enabled; } }
        public static bool PveOnly { get { LoadPrefs(); return _pveOnly; } }
        public static bool ShowRankNumber { get { LoadPrefs(); return _showRankNumber; } }
        public static bool ShowToggle { get { LoadPrefs(); return _showToggle; } }
        public static bool UiLocked { get { LoadPrefs(); return _uiLocked; } }
        public static float ArrowScale { get { LoadPrefs(); return _arrowScale; } }
        public static float ArrowAlpha { get { LoadPrefs(); return _arrowAlpha; } }
        public static float ToggleX { get { LoadPrefs(); return _toggleX; } }
        public static float ToggleY { get { LoadPrefs(); return _toggleY; } }
        public static string Summary => _instance != null ? _instance._summary : "等待进入对局";

        public static void Install(GameObject host)
        {
            if (host == null) return;
            if (!LauncherModules.CanLoad(nameof(MonsterForkArrowRuntime))) return;
            LoadPrefs();
            _instance = host.GetComponent<MonsterForkArrowRuntime>() ?? host.AddComponent<MonsterForkArrowRuntime>();
        }

        private static void LoadPrefs()
        {
            if (_prefsLoaded) return;
            _prefsLoaded = true;
            _enabled = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsEnabled, XingShuConfigKeys.MonsterForkArrowsEnabledDefault ? 1 : 0) != 0;
            _pveOnly = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsPveOnly, XingShuConfigKeys.MonsterForkArrowsPveOnlyDefault ? 1 : 0) != 0;
            _showRankNumber = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsShowRankNumber, XingShuConfigKeys.MonsterForkArrowsShowRankNumberDefault ? 1 : 0) != 0;
            _showToggle = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsShowToggle, XingShuConfigKeys.MonsterForkArrowsShowToggleDefault ? 1 : 0) != 0;
            _uiLocked = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsUiLocked, XingShuConfigKeys.MonsterForkArrowsUiLockedDefault ? 1 : 0) != 0;
            _arrowScale = Mathf.Clamp(
                PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsScale, XingShuConfigKeys.MonsterForkArrowsScaleDefault),
                XingShuConfigKeys.MonsterForkArrowsScaleMin, XingShuConfigKeys.MonsterForkArrowsScaleMax);
            _arrowAlpha = Mathf.Clamp(
                PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsAlpha, XingShuConfigKeys.MonsterForkArrowsAlphaDefault),
                XingShuConfigKeys.MonsterForkArrowsAlphaMin, XingShuConfigKeys.MonsterForkArrowsAlphaMax);
            _toggleX = Mathf.Clamp01(PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsToggleX, XingShuConfigKeys.MonsterForkArrowsToggleXDefault));
            _toggleY = Mathf.Clamp01(PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsToggleY, XingShuConfigKeys.MonsterForkArrowsToggleYDefault));
        }

        public static void SetEnabled(bool value)
        {
            LoadPrefs();
            if (_enabled == value) return;
            _enabled = value;
            PlayerPrefs.SetInt(XingShuConfigKeys.MonsterForkArrowsEnabled, value ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null)
            {
                _instance._nextScanReal = 0.0;
                if (!value) _instance.HideAllArrows();
                _instance.UpdateTogglePillVisual();
            }
        }

        public static void SetPveOnly(bool value)
        {
            LoadPrefs();
            if (_pveOnly == value) return;
            _pveOnly = value;
            PlayerPrefs.SetInt(XingShuConfigKeys.MonsterForkArrowsPveOnly, value ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null) _instance._nextScanReal = 0.0;
        }

        public static void SetShowRankNumber(bool value)
        {
            LoadPrefs();
            if (_showRankNumber == value) return;
            _showRankNumber = value;
            PlayerPrefs.SetInt(XingShuConfigKeys.MonsterForkArrowsShowRankNumber, value ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null) _instance._visualStyleDirty = true;
        }

        public static void SetShowToggle(bool value)
        {
            LoadPrefs();
            if (_showToggle == value) return;
            _showToggle = value;
            PlayerPrefs.SetInt(XingShuConfigKeys.MonsterForkArrowsShowToggle, value ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null) _instance._nextScanReal = 0.0;
        }

        public static void SetUiLocked(bool value)
        {
            LoadPrefs();
            if (_uiLocked == value) return;
            _uiLocked = value;
            PlayerPrefs.SetInt(XingShuConfigKeys.MonsterForkArrowsUiLocked, value ? 1 : 0);
            PlayerPrefs.Save();
            if (_instance != null) _instance.UpdateTogglePillVisual();
        }

        public static void SetArrowScale(float value)
        {
            LoadPrefs();
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.MonsterForkArrowsScaleMin, XingShuConfigKeys.MonsterForkArrowsScaleMax);
            if (Mathf.Approximately(_arrowScale, clamped)) return;
            _arrowScale = clamped;
            PlayerPrefs.SetFloat(XingShuConfigKeys.MonsterForkArrowsScale, clamped);
            PlayerPrefs.Save();
        }

        public static void SetArrowAlpha(float value)
        {
            LoadPrefs();
            float clamped = Mathf.Clamp(value, XingShuConfigKeys.MonsterForkArrowsAlphaMin, XingShuConfigKeys.MonsterForkArrowsAlphaMax);
            if (Mathf.Approximately(_arrowAlpha, clamped)) return;
            _arrowAlpha = clamped;
            PlayerPrefs.SetFloat(XingShuConfigKeys.MonsterForkArrowsAlpha, clamped);
            PlayerPrefs.Save();
            if (_instance != null) _instance._visualStyleDirty = true;
        }

        public static void SetTogglePosition(float nx, float ny)
        {
            LoadPrefs();
            _toggleX = Mathf.Clamp01(nx);
            _toggleY = Mathf.Clamp01(ny);
            PlayerPrefs.SetFloat(XingShuConfigKeys.MonsterForkArrowsToggleX, _toggleX);
            PlayerPrefs.SetFloat(XingShuConfigKeys.MonsterForkArrowsToggleY, _toggleY);
            PlayerPrefs.Save();
            if (_instance != null) _instance.ApplyToggleTransform();
        }

        public static void ResetLayout()
        {
            SetArrowScale(XingShuConfigKeys.MonsterForkArrowsScaleDefault);
            SetArrowAlpha(XingShuConfigKeys.MonsterForkArrowsAlphaDefault);
            SetTogglePosition(XingShuConfigKeys.MonsterForkArrowsToggleXDefault, XingShuConfigKeys.MonsterForkArrowsToggleYDefault);
            SetUiLocked(XingShuConfigKeys.MonsterForkArrowsUiLockedDefault);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadPrefs();
        }

        private void LateUpdate()
        {
            if (!LauncherModules.CanLoad(nameof(MonsterForkArrowRuntime)))
            {
                ClearAllVisuals();
                DisposeTogglePill();
                return;
            }

            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance)
            {
                ClearSession("等待进入对局");
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            if (!ReferenceEquals(_room, room))
            {
                ClearSession("等待进入对局");
                _room = room;
            }

            bool inBattle = room != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
            if (!inBattle)
            {
                ClearSession("等待进入对局");
                return;
            }

            if (_pveOnly && !HandCardDisplayManager.IsPVEMode())
            {
                HideAllArrows();
                if (_toggleRoot != null && !_toggleRoot.isDisposed) _toggleRoot.visible = false;
                _summary = "当前为非 PVE 对局（可在上方关闭「仅 PVE 模式显示」以全模式启用）";
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;

            EnsureTogglePill(inCombat);

            if (!_enabled || inCombat)
            {
                HideAllArrows();
                if (!_enabled) _summary = "分叉路口走向箭头已关闭（点击右上角胶囊或此处开关开启）";
                return;
            }

            double now = ThinkingClock.RealSeconds();
            if (now >= _nextScanReal || _visualStyleDirty)
            {
                _nextScanReal = now + 0.45;
                SyncBoardTopology();
            }

            UpdateArrowScreenTransforms();
        }

        private void SyncBoardTopology()
        {
            var landMgr = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst : null;
            var nodeDict = landMgr != null ? landMgr.NodeDict : null;
            if (nodeDict == null || nodeDict.Count == 0)
            {
                ClearAllVisuals();
                _lastGraphFingerprint = 0UL;
                _lastNodeCount = -1;
                _summary = "等待地图格点加载";
                return;
            }

            // Build current active graph snapshot
            var graph = new Dictionary<int, List<int>>(nodeDict.Count);
            foreach (var kv in nodeDict)
            {
                UnitLand land = kv.Value;
                if (land == null) continue;
                graph[kv.Key] = land.AdjacencyLandIds != null
                    ? new List<int>(land.AdjacencyLandIds)
                    : new List<int>();
            }

            ulong fp = MonsterBranchProfiles.Fingerprint(graph);
            bool topologyChanged = fp != _lastGraphFingerprint || graph.Count != _lastNodeCount || _visuals.Count == 0;

            if (topologyChanged)
            {
                _lastGraphFingerprint = fp;
                _lastNodeCount = graph.Count;

                string scName, dispName;
                bool usedFallback;
                int forkCount;
                var specs = MonsterForkArrowMath.BuildForkArrows(graph, out scName, out dispName, out usedFallback, out forkCount);
                _summary = MonsterForkArrowMath.FormatForkOverview(specs, dispName, usedFallback, forkCount);
                RebuildVisuals(specs, nodeDict);
                _visualStyleDirty = false;
            }
            else
            {
                // Refresh 3D tile endpoints (cheap O(arrows)) in case board transitioned/moved
                for (int i = 0; i < _visuals.Count; i++)
                {
                    RefreshWorldEndpoints(_visuals[i], nodeDict);
                }
                if (_visualStyleDirty)
                {
                    RedrawAllArrowStyles();
                    _visualStyleDirty = false;
                }
            }
        }

        private void RebuildVisuals(List<ForkArrowSpec> specs, Dictionary<int, UnitLand> nodeDict)
        {
            ClearAllVisuals();
            if (GRoot.inst == null || specs == null || specs.Count == 0) return;

            for (int i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                var arrow = new GGraph
                {
                    name = "XINGSHU_ForkArrow_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    sortingOrder = -20,
                };
                arrow.SetPivot(0f, 0.5f, true);

                var badgeBg = new GGraph
                {
                    name = "XINGSHU_ForkArrowBadgeBg_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    sortingOrder = -19,
                };
                badgeBg.SetPivot(0.5f, 0.5f, true);

                var badgeTxt = new GTextField
                {
                    name = "XINGSHU_ForkArrowBadgeTxt_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    sortingOrder = -18,
                    stroke = 1.2f,
                    strokeColor = new Color(0.04f, 0.05f, 0.08f, 0.96f),
                };

                // Add at bottom of GRoot (index 0) so board arrows NEVER sit above HUD cards/tooltips/dialogs
                GRoot.inst.AddChildAt(arrow, 0);
                GRoot.inst.AddChildAt(badgeBg, Math.Min(1, GRoot.inst.numChildren));
                GRoot.inst.AddChildAt(badgeTxt, Math.Min(2, GRoot.inst.numChildren));

                var vis = new ArrowVisual
                {
                    Spec = spec,
                    Arrow = arrow,
                    BadgeBg = badgeBg,
                    BadgeTxt = badgeTxt,
                };
                RefreshWorldEndpoints(vis, nodeDict);
                DrawArrowVisualStyle(vis);
                _visuals.Add(vis);
            }
        }

        private static void RefreshWorldEndpoints(ArrowVisual vis, Dictionary<int, UnitLand> nodeDict)
        {
            UnitLand forkLand;
            UnitLand exitLand;
            if (nodeDict != null &&
                nodeDict.TryGetValue(vis.Spec.ForkNodeId, out forkLand) && forkLand != null &&
                nodeDict.TryGetValue(vis.Spec.ExitNodeId, out exitLand) && exitLand != null)
            {
                Vector3 pFork = forkLand.transform.position;
                Vector3 pExit = exitLand.transform.position;
                Vector3 lift = Vector3.up * 0.16f;
                // Offset cleanly outside fork tile center so 3 arrows never overlap each other or cover characters
                vis.StartWorld = Vector3.Lerp(pFork, pExit, 0.24f) + lift;
                vis.TipWorld = Vector3.Lerp(pFork, pExit, 0.66f) + lift;
                vis.HasWorldCoords = true;
            }
            else
            {
                vis.HasWorldCoords = false;
            }
        }

        private void RedrawAllArrowStyles()
        {
            for (int i = 0; i < _visuals.Count; i++)
            {
                DrawArrowVisualStyle(_visuals[i]);
            }
        }

        private static void GetPriorityPalette(BranchColor color, float alpha, out Color fill, out Color stroke, out Color badgeFill, out Color textColor)
        {
            switch (color)
            {
                case BranchColor.Red:
                    fill = new Color(0.95f, 0.24f, 0.24f, alpha);          // 鲜红 #F23D3D · 第1优先
                    stroke = new Color(0.11f, 0.03f, 0.04f, Math.Min(1f, alpha + 0.06f));
                    badgeFill = new Color(0.68f, 0.10f, 0.12f, Math.Min(1f, alpha + 0.04f));
                    textColor = Color.white;
                    break;
                case BranchColor.Yellow:
                    fill = new Color(0.99f, 0.82f, 0.11f, alpha);          // 明黄 #FCD11C · 第2优先
                    stroke = new Color(0.13f, 0.09f, 0.02f, Math.Min(1f, alpha + 0.06f));
                    badgeFill = new Color(0.72f, 0.52f, 0.03f, Math.Min(1f, alpha + 0.04f));
                    textColor = Color.white;
                    break;
                case BranchColor.Green:
                    fill = new Color(0.16f, 0.82f, 0.40f, alpha);          // 翠绿 #29D166 · 第3优先
                    stroke = new Color(0.03f, 0.12f, 0.05f, Math.Min(1f, alpha + 0.06f));
                    badgeFill = new Color(0.08f, 0.52f, 0.22f, Math.Min(1f, alpha + 0.04f));
                    textColor = Color.white;
                    break;
                default:
                    fill = new Color(0.22f, 0.74f, 0.97f, alpha);          // 天蓝 #38BDF8 · 四岔口第4优先
                    stroke = new Color(0.03f, 0.09f, 0.14f, Math.Min(1f, alpha + 0.06f));
                    badgeFill = new Color(0.10f, 0.46f, 0.68f, Math.Min(1f, alpha + 0.04f));
                    textColor = Color.white;
                    break;
            }
        }

        private static void DrawArrowVisualStyle(ArrowVisual vis)
        {
            if (vis == null || vis.Arrow == null || vis.Arrow.isDisposed) return;

            Color fill, stroke, badgeFill, textColor;
            GetPriorityPalette(vis.Spec.Color, _arrowAlpha, out fill, out stroke, out badgeFill, out textColor);

            vis.Arrow.DrawPolygon(
                MonsterForkArrowMath.CanonicalArrowWidth,
                MonsterForkArrowMath.CanonicalArrowHeight,
                CanonicalArrowPolygon,
                fill,
                2.2f,
                stroke);

            if (vis.BadgeBg != null && !vis.BadgeBg.isDisposed)
            {
                vis.BadgeBg.DrawEllipse(16f, 16f, badgeFill);
            }

            if (vis.BadgeTxt != null && !vis.BadgeTxt.isDisposed)
            {
                var tf = vis.BadgeTxt.textFormat;
                tf.size = XingShuMobileUIHelper.IsMobile ? 14 : 12;
                tf.bold = true;
                tf.color = textColor;
                vis.BadgeTxt.textFormat = tf;
                if (vis.BadgeTxt.text != vis.Spec.RankLabel) vis.BadgeTxt.text = vis.Spec.RankLabel;
            }
        }

        private void UpdateArrowScreenTransforms()
        {
            if (_visuals.Count == 0 || GRoot.inst == null) return;

            Camera cam = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                ? BattleSceneController.inst.mainCamera
                : Camera.main;

            float mobileBoost = XingShuMobileUIHelper.IsMobile ? 1.15f : 1.0f;
            float effectiveScale = _arrowScale * mobileBoost;

            for (int i = 0; i < _visuals.Count; i++)
            {
                var vis = _visuals[i];
                if (vis.Arrow == null || vis.Arrow.isDisposed) continue;

                if (cam == null || !vis.HasWorldCoords)
                {
                    SetVisualVisible(vis, false);
                    continue;
                }

                Vector3 sScr = cam.WorldToScreenPoint(vis.StartWorld);
                Vector3 tScr = cam.WorldToScreenPoint(vis.TipWorld);
                if (sScr.z <= 0.1f || tScr.z <= 0.1f)
                {
                    SetVisualVisible(vis, false);
                    continue;
                }

                Vector2 sLocal = GRoot.inst.GlobalToLocal(new Vector2(sScr.x, Screen.height - sScr.y));
                Vector2 tLocal = GRoot.inst.GlobalToLocal(new Vector2(tScr.x, Screen.height - tScr.y));

                float angleDeg, scaleX, scaleY, badgeX, badgeY;
                if (!MonsterForkArrowMath.ComputeScreenArrowTransform(
                        sLocal.x, sLocal.y, tLocal.x, tLocal.y, effectiveScale,
                        out angleDeg, out scaleX, out scaleY, out badgeX, out badgeY))
                {
                    SetVisualVisible(vis, false);
                    continue;
                }

                vis.Arrow.SetXY(sLocal.x, sLocal.y);
                vis.Arrow.rotation = angleDeg;
                vis.Arrow.SetScale(scaleX, scaleY);
                vis.Arrow.visible = true;

                bool showBadge = _showRankNumber && vis.BadgeBg != null && !vis.BadgeBg.isDisposed && vis.BadgeTxt != null && !vis.BadgeTxt.isDisposed;
                if (showBadge)
                {
                    float badgeScale = Mathf.Clamp(scaleY * 0.92f, 0.72f, 1.35f);
                    vis.BadgeBg.SetScale(badgeScale, badgeScale);
                    vis.BadgeBg.SetXY(badgeX, badgeY);
                    vis.BadgeBg.visible = true;

                    vis.BadgeTxt.SetScale(badgeScale, badgeScale);
                    vis.BadgeTxt.SetXY(
                        badgeX - vis.BadgeTxt.width * badgeScale * 0.5f,
                        badgeY - vis.BadgeTxt.height * badgeScale * 0.5f);
                    vis.BadgeTxt.visible = true;
                }
                else
                {
                    if (vis.BadgeBg != null && !vis.BadgeBg.isDisposed) vis.BadgeBg.visible = false;
                    if (vis.BadgeTxt != null && !vis.BadgeTxt.isDisposed) vis.BadgeTxt.visible = false;
                }
            }
        }

        private static void SetVisualVisible(ArrowVisual vis, bool visible)
        {
            if (vis.Arrow != null && !vis.Arrow.isDisposed) vis.Arrow.visible = visible;
            if (vis.BadgeBg != null && !vis.BadgeBg.isDisposed) vis.BadgeBg.visible = visible;
            if (vis.BadgeTxt != null && !vis.BadgeTxt.isDisposed) vis.BadgeTxt.visible = visible;
        }

        private void HideAllArrows()
        {
            for (int i = 0; i < _visuals.Count; i++)
            {
                SetVisualVisible(_visuals[i], false);
            }
        }

        private void ClearAllVisuals()
        {
            for (int i = 0; i < _visuals.Count; i++)
            {
                var v = _visuals[i];
                if (v.Arrow != null && !v.Arrow.isDisposed) v.Arrow.Dispose();
                if (v.BadgeBg != null && !v.BadgeBg.isDisposed) v.BadgeBg.Dispose();
                if (v.BadgeTxt != null && !v.BadgeTxt.isDisposed) v.BadgeTxt.Dispose();
            }
            _visuals.Clear();
        }

        private void EnsureTogglePill(bool inCombat)
        {
            if (GRoot.inst == null) return;
            if (_toggleRoot == null || _toggleRoot.isDisposed || _togglePlate == null || _togglePlate.Graph.isDisposed || _toggleTxt == null || _toggleTxt.isDisposed)
            {
                DisposeTogglePill();
                _toggleRoot = new GComponent
                {
                    name = "XINGSHU_ForkArrowsToggleRoot",
                    touchable = true,
                    opaque = true,
                    sortingOrder = 518,
                };
                _toggleRoot.SetPivot(0f, 0f, false);
                XingShuOverlayInput.Protect(_toggleRoot);

                _togglePlate = new PanelCanvas(_toggleRoot);
                _toggleTxt = new GTextField
                {
                    name = "XINGSHU_ForkArrowsToggleTxt",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                };
                _toggleRoot.AddChild(_toggleTxt);

                _toggleRoot.onTouchBegin.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (ctx?.inputEvent == null || GRoot.inst == null) return;
                    _toggleTouchId = ctx.inputEvent.touchId;
                    _toggleDragging = false;
                    _toggleTouchStartLocal = GRoot.inst.GlobalToLocal(ctx.inputEvent.position);
                    _toggleOriginAtTouch = _toggleRoot.xy;
                    ctx.CaptureTouch();
                    ctx.StopPropagation();
                });
                _toggleRoot.onTouchMove.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (_uiLocked || ctx?.inputEvent == null || GRoot.inst == null) return;
                    if (ctx.inputEvent.touchId != _toggleTouchId) return;
                    Vector2 cur = GRoot.inst.GlobalToLocal(ctx.inputEvent.position);
                    Vector2 delta = cur - _toggleTouchStartLocal;
                    if (!_toggleDragging && delta.sqrMagnitude >= 36f) _toggleDragging = true;
                    if (_toggleDragging)
                    {
                        FloatingHintLayoutMath.ClampXYToBounds(
                            GRoot.inst.width, GRoot.inst.height,
                            _toggleW, _toggleH,
                            1f,
                            _toggleOriginAtTouch.x + delta.x,
                            _toggleOriginAtTouch.y + delta.y,
                            FloatingHintLayoutMath.DefaultScreenMargin,
                            out float cx, out float cy);
                        _toggleRoot.SetXY(cx, cy);
                        ctx.StopPropagation();
                    }
                });
                _toggleRoot.onTouchEnd.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (ctx?.inputEvent == null || ctx.inputEvent.touchId != _toggleTouchId) return;
                    bool wasDragging = _toggleDragging;
                    _toggleDragging = false;
                    _toggleTouchId = int.MinValue;
                    ctx.StopPropagation();
                    if (wasDragging)
                    {
                        if (GRoot.inst != null && _toggleRoot != null && !_toggleRoot.isDisposed)
                        {
                            FloatingHintLayoutMath.ComputeNormalizedFromXY(
                                GRoot.inst.width, GRoot.inst.height,
                                _toggleW, _toggleH,
                                1f, _toggleRoot.x, _toggleRoot.y,
                                FloatingHintLayoutMath.DefaultScreenMargin,
                                out float nx, out float ny);
                            SetTogglePosition(nx, ny);
                        }
                    }
                    else
                    {
                        SetEnabled(!_enabled);
                    }
                });

                GRoot.inst.AddChild(_toggleRoot);
            }

            bool visible = !inCombat && _showToggle && !XingShuUICenter.IsOpen;
            _toggleRoot.visible = visible;
            if (!visible) return;
            UpdateTogglePillVisual();
        }

        private void UpdateTogglePillVisual()
        {
            if (_toggleRoot == null || _toggleRoot.isDisposed || _togglePlate == null || _togglePlate.Graph.isDisposed || _toggleTxt == null || _toggleTxt.isDisposed || GRoot.inst == null) return;
            bool isMobile = XingShuMobileUIHelper.IsMobile;
            ComicChrome.ApplyLabelStyle(_toggleTxt, isMobile ? 19 : 14,
                _enabled ? ComicChrome.Text : ComicChrome.Soft, bold: true, stroke: 1.4f);

            string label = _enabled ? "分叉箭头：红黄绿" : "分叉箭头：已隐藏";
            if (_toggleTxt.text != label) _toggleTxt.text = label;

            float dotsLead = _enabled ? 24f : 0f;
            _toggleW = Mathf.Max(isMobile ? 164f : 134f, _toggleTxt.width + 26f + dotsLead);
            _toggleH = Mathf.Max(isMobile ? 40f : 32f, _toggleTxt.height + 12f);
            _toggleRoot.SetSize(_toggleW, _toggleH);

            // Matches PR #13 MonsterHudToggle comic button (opaque plate + thick ink rim + halftone dots + RGB traffic dots when active)
            ComicChrome.PaintPlate(_togglePlate, 0f, 0f, _toggleW, _toggleH,
                faceRgb: _enabled ? ComicChrome.Plate : ComicChrome.ButtonIdle,
                corner: 9f, rim: 2.6f, dieCut: false, halftone: true);
            if (_enabled)
            {
                float cy = _toggleH * 0.5f;
                float r = isMobile ? 4.2f : 3.4f;
                float x0 = 13f;
                int[] dotColors = { ComicChrome.Crimson, ComicChrome.Lit, ComicChrome.Up };
                for (int i = 0; i < dotColors.Length; i++)
                {
                    float cx = x0 + i * (r * 2.3f);
                    _togglePlate.Mesh.Disc(cx, cy, r + 1.2f, ComicChrome.Ink);
                    _togglePlate.Mesh.Disc(cx, cy, r, dotColors[i]);
                }
                _togglePlate.Paint(new PanelBox(0f, 0f, _toggleW, _toggleH).Grow(PlayerPanelRows.Pixel));
                _toggleTxt.SetXY(x0 + 3f * (r * 2.3f) + 3f, (_toggleH - _toggleTxt.height) * 0.5f);
            }
            else
            {
                _toggleTxt.SetXY((_toggleW - _toggleTxt.width) * 0.5f, (_toggleH - _toggleTxt.height) * 0.5f);
            }
            ApplyToggleTransform();
        }

        private void ApplyToggleTransform()
        {
            if (_toggleRoot == null || _toggleRoot.isDisposed || GRoot.inst == null || _toggleDragging) return;
            FloatingHintLayoutMath.ComputeClampedXY(
                GRoot.inst.width, GRoot.inst.height,
                _toggleW, _toggleH,
                1f, _toggleX, _toggleY,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out float px, out float py);
            _toggleRoot.SetXY(px, py);
        }

        private void DisposeTogglePill()
        {
            if (_toggleRoot != null && !_toggleRoot.isDisposed) _toggleRoot.Dispose();
            _toggleRoot = null;
            _togglePlate = null;
            _toggleTxt = null;
            _toggleDragging = false;
            _toggleTouchId = int.MinValue;
        }

        private void ClearSession(string status)
        {
            ClearAllVisuals();
            DisposeTogglePill();
            _lastGraphFingerprint = 0UL;
            _lastNodeCount = -1;
            _summary = status;
        }

        private void OnDisable()
        {
            ClearSession("分叉路口走向箭头已停用");
        }

        private void OnDestroy()
        {
            ClearSession("分叉路口走向箭头已卸载");
            if (_instance == this) _instance = null;
        }
    }
}
