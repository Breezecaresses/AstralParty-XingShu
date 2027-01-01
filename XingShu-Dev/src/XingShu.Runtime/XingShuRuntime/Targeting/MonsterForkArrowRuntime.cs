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
using XingShuRuntime.Engine;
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
    /// - Put away together with the other hints on the board by <c>MonsterHudToggle</c>, for one match.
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
        private static float _arrowScale = XingShuConfigKeys.MonsterForkArrowsScaleDefault;
        private static float _arrowAlpha = XingShuConfigKeys.MonsterForkArrowsAlphaDefault;
        private static bool _prefsLoaded;

        private readonly List<ArrowVisual> _visuals = new List<ArrowVisual>();
        private GComponent _layer;
        private ulong _lastGraphFingerprint;
        private int _lastNodeCount = -1;
        private bool _visualStyleDirty = true;
        private object _room;
        private double _nextScanReal;
        private string _summary = "等待进入对局";

        public static bool IsEnabled { get { LoadPrefs(); return _enabled; } }
        public static bool PveOnly { get { LoadPrefs(); return _pveOnly; } }
        public static bool ShowRankNumber { get { LoadPrefs(); return _showRankNumber; } }
        public static float ArrowScale { get { LoadPrefs(); return _arrowScale; } }
        public static float ArrowAlpha { get { LoadPrefs(); return _arrowAlpha; } }
        internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled &&
            IsEnabled && (!_pveOnly || HandCardDisplayManager.IsPVEMode());
        public static string Summary => _instance != null ? _instance._summary : "等待进入对局";

        public static void Install(GameObject host)
        {
            if (host == null) return;
            if (!LauncherModules.CanLoad(nameof(MonsterForkArrowRuntime))) return;
            LoadPrefs();
            _instance = host.GetComponent<MonsterForkArrowRuntime>() ?? host.AddComponent<MonsterForkArrowRuntime>();
            // It has the button that puts them away.
            MonsterHeadBadgeHost.Install(host);
        }

        private static void LoadPrefs()
        {
            if (_prefsLoaded) return;
            _prefsLoaded = true;
            _enabled = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsEnabled, XingShuConfigKeys.MonsterForkArrowsEnabledDefault ? 1 : 0) != 0;
            _pveOnly = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsPveOnly, XingShuConfigKeys.MonsterForkArrowsPveOnlyDefault ? 1 : 0) != 0;
            _showRankNumber = PlayerPrefs.GetInt(XingShuConfigKeys.MonsterForkArrowsShowRankNumber, XingShuConfigKeys.MonsterForkArrowsShowRankNumberDefault ? 1 : 0) != 0;
            _arrowScale = Mathf.Clamp(
                PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsScale, XingShuConfigKeys.MonsterForkArrowsScaleDefault),
                XingShuConfigKeys.MonsterForkArrowsScaleMin, XingShuConfigKeys.MonsterForkArrowsScaleMax);
            _arrowAlpha = Mathf.Clamp(
                PlayerPrefs.GetFloat(XingShuConfigKeys.MonsterForkArrowsAlpha, XingShuConfigKeys.MonsterForkArrowsAlphaDefault),
                XingShuConfigKeys.MonsterForkArrowsAlphaMin, XingShuConfigKeys.MonsterForkArrowsAlphaMax);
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

        public static void ResetLayout()
        {
            SetArrowScale(XingShuConfigKeys.MonsterForkArrowsScaleDefault);
            SetArrowAlpha(XingShuConfigKeys.MonsterForkArrowsAlphaDefault);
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
                _summary = "当前为非 PVE 对局（可在上方关闭「仅 PVE 模式显示」以全模式启用）";
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;

            if (!_enabled || inCombat || MonsterHeadBadgeHost.HintsCollapsed)
            {
                HideAllArrows();
                if (!_enabled) _summary = "箭头已停用，打开上方的“启用地图箭头”后显示";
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
            bool layerMissing = _layer == null || _layer.isDisposed || _layer.parent != GRoot.inst;
            bool topologyChanged = fp != _lastGraphFingerprint || graph.Count != _lastNodeCount || _visuals.Count == 0 || layerMissing;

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

            // Wrap all arrow/badge shapes inside one fullscreen transparent layer so native
            // UI.SettingWindow.ChangeScreen()'s GRoot.inst.children MakeFullScreen() sweep
            // only resizes this container instead of stretching 16x16 ellipses to 1920x1080.
            _layer = new GComponent
            {
                name = "XINGSHU_ForkArrowsLayer",
                touchable = false,
                opaque = false,
                sortingOrder = -20,
            };
            _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChildAt(_layer, 0);

            for (int i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                var arrow = new GGraph
                {
                    name = "XINGSHU_ForkArrow_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    sortingOrder = 0,
                };
                arrow.SetPivot(0f, 0.5f, true);

                var badgeBg = new GGraph
                {
                    name = "XINGSHU_ForkArrowBadgeBg_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    sortingOrder = 1,
                };
                badgeBg.SetPivot(0.5f, 0.5f, true);

                var badgeTxt = new GTextField
                {
                    name = "XINGSHU_ForkArrowBadgeTxt_" + spec.ForkNodeId + "_" + spec.ExitNodeId,
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    sortingOrder = 2,
                    stroke = 1.2f,
                    strokeColor = new Color(0.04f, 0.05f, 0.08f, 0.96f),
                };

                _layer.AddChild(arrow);
                _layer.AddChild(badgeBg);
                _layer.AddChild(badgeTxt);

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
            if (_visuals.Count == 0 || GRoot.inst == null || _layer == null || _layer.isDisposed) return;
            _layer.SetXY(0f, 0f);
            if (_layer.width != GRoot.inst.width || _layer.height != GRoot.inst.height)
            {
                _layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            }
            _layer.visible = true;

            Camera cam = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                ? BattleSceneController.inst.mainCamera
                : Camera.main;

            float mobileBoost = XingShuMobileUIHelper.IsMobile ? 1.15f : 1.0f;
            float effectiveScale = _arrowScale * mobileBoost;

            for (int i = 0; i < _visuals.Count; i++)
            {
                var vis = _visuals[i];
                if (vis.Arrow == null || vis.Arrow.isDisposed) continue;

                // The way of a monster is being shown between these two tiles.
                int shown = MonsterWayRuntime.Tile;
                if (cam == null || !vis.HasWorldCoords || shown >= 0 && (shown == vis.Spec.ForkNodeId || shown == vis.Spec.ExitNodeId))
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
            if (_layer != null && !_layer.isDisposed) _layer.visible = false;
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
            if (_layer != null && !_layer.isDisposed) _layer.Dispose();
            _layer = null;
        }

        private void ClearSession(string status)
        {
            ClearAllVisuals();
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
