using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Core.Net;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.Engine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;
using party.model;
using party.protocol;

namespace XingShuRuntime.Targeting
{
    /// <summary>
    /// Displays upcoming PVE map-event monster spawn positions within the next 2 rounds.
    /// Read-only board overlay:
    /// - Toggleable from F1 -> 怪物行动可视 AND from an unobtrusive in-battle PVE quick toggle pill.
    /// - Renders color-coded world-space markers on board tiles (下回合 / 2回合后) with overlap separation.
    /// - Automatically records live MonsterRefreshS2C spawns right after MapEventS2C so server-side
    ///   LandUnits maps can display observed candidates without guessing the tile type.
    /// </summary>
    [DefaultExecutionOrder(120)] // Project after the hero panels (110) have reserved this frame's HUD.
    public sealed class EventMonsterSpawnRuntime : MonoBehaviour
    {
        private sealed class SpawnMarkerVisual
        {
            public GGraph Ring;
            public GGraph Back;
            public GTextField Text;
            public Vector3 WorldPos;
            public bool RingReserved;
            public bool LabelPlaced;
        }

        private sealed class ActiveEventCapture
        {
            public int MapId;
            public string SceneName = "";
            public int EventId;
            public double OpenedReal;
            public double LastRefreshReal;
            public readonly List<KeyValuePair<int, int>> Spawns = new List<KeyValuePair<int, int>>();
        }

        private const double CaptureQuietWindowSec = 1.6;
        private const double CaptureMaxWindowSec = 5.0;

        private static EventMonsterSpawnRuntime _instance;
        private static MapEventS2CRPC.OnMapEventS2CServerDelegate _origMapEvent;
        private static MonsterRefreshS2CRPC.OnMonsterRefreshS2CServerDelegate _origMonsterRefresh;
        private static DelayProgressMapEventS2CRPC.OnDelayProgressMapEventS2CServerDelegate _origDelayEvent;
        private static RPCMsgManager _hookedRpcMgr;

        private readonly EventMonsterSpawnMemory _memory = new EventMonsterSpawnMemory();
        private readonly List<SpawnMarkerVisual> _markers = new List<SpawnMarkerVisual>();
        private readonly Dictionary<int, int> _extraDelayEvents = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _triggeredEventProgress = new Dictionary<int, int>();

        private GComponent _toggleRoot;
        private GGraph _toggleBg;
        private GTextField _toggleTxt;
        private float _toggleW = 112f;
        private float _toggleH = 26f;
        private int _toggleTouchId = int.MinValue;
        private bool _toggleDragging;
        private Vector2 _toggleTouchStartLocal;
        private Vector2 _toggleOriginAtTouch;

        private GComponent _bannerRoot;
        private GGraph _bannerBg;
        private GTextField _bannerTxt;
        private float _bannerW = 240f;
        private float _bannerH = 30f;
        private int _bannerTouchId = int.MinValue;
        private bool _bannerDragging;
        private Vector2 _bannerTouchStartLocal;
        private Vector2 _bannerOriginAtTouch;

        private bool _enabled;
        private bool _showToggle = XingShuConfigKeys.EventSpawnShowToggleDefault;
        private bool _showBanner = XingShuConfigKeys.EventSpawnShowBannerDefault;
        private bool _uiLocked = XingShuConfigKeys.EventSpawnUiLockedDefault;
        private float _uiScale = XingShuConfigKeys.EventSpawnUiScaleDefault;
        private float _toggleX = XingShuConfigKeys.EventSpawnToggleXDefault;
        private float _toggleY = XingShuConfigKeys.EventSpawnToggleYDefault;
        private float _bannerX = XingShuConfigKeys.EventSpawnBannerXDefault;
        private float _bannerY = XingShuConfigKeys.EventSpawnBannerYDefault;
        private object _room;
        private double _nextTick;
        private bool _covered;
        private string _statusSummary = "等待进入 PVE 对局";
        private int _currentUpcomingCount;
        private int _currentMarkerTileCount;
        private ActiveEventCapture _capture;

        internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled &&
            (_instance._enabled || _instance._showToggle);

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, XingShuConfigKeys.EventSpawnPreviewEnabledDefault);

        internal static bool ShowToggle => _instance != null
            ? _instance._showToggle
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowToggle, XingShuConfigKeys.EventSpawnShowToggleDefault);

        internal static bool ShowBannerEnabled => _instance != null
            ? _instance._showBanner
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowBanner, XingShuConfigKeys.EventSpawnShowBannerDefault);

        internal static bool UiLocked => _instance != null
            ? _instance._uiLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnUiLocked, XingShuConfigKeys.EventSpawnUiLockedDefault);

        internal static float UiScale => _instance != null
            ? _instance._uiScale
            : FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnUiScale, XingShuConfigKeys.EventSpawnUiScaleDefault),
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax, XingShuConfigKeys.EventSpawnUiScaleDefault);

        internal static float ToggleX => _instance != null
            ? _instance._toggleX
            : FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnToggleX, XingShuConfigKeys.EventSpawnToggleXDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnToggleXDefault);

        internal static float ToggleY => _instance != null
            ? _instance._toggleY
            : FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnToggleY, XingShuConfigKeys.EventSpawnToggleYDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnToggleYDefault);

        internal static float BannerX => _instance != null
            ? _instance._bannerX
            : FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBannerX, XingShuConfigKeys.EventSpawnBannerXDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnBannerXDefault);

        internal static float BannerY => _instance != null
            ? _instance._bannerY
            : FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBannerY, XingShuConfigKeys.EventSpawnBannerYDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnBannerYDefault);

        internal static string Summary => _instance == null
            ? "等待事件刷怪预警初始化"
            : _instance._statusSummary;

        internal static int LearnedEventCount => _instance == null ? 0 : _instance._memory.BucketCount;

        internal static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(EventMonsterSpawnRuntime))) return;
            if (host == null || _instance != null) return;
            _instance = host.GetComponent<EventMonsterSpawnRuntime>() ?? host.AddComponent<EventMonsterSpawnRuntime>();
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._enabled = value;
            _instance._nextTick = 0;
            if (!value)
            {
                _instance.ClearMarkers();
                _instance.HideBanner();
            }
            _instance.UpdateTogglePillVisual();
        }

        internal static void SetShowToggle(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowToggle, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._showToggle = value;
            if (!value && _instance._toggleRoot != null && !_instance._toggleRoot.isDisposed)
                _instance._toggleRoot.visible = false;
            _instance._nextTick = 0;
        }

        internal static void SetShowBanner(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowBanner, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._showBanner = value;
            if (!value) _instance.HideBanner();
            _instance._nextTick = 0;
        }

        internal static void SetUiLocked(bool locked)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnUiLocked, locked);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._uiLocked = locked;
            _instance._toggleDragging = false;
            _instance._bannerDragging = false;
            _instance.RefreshUiInteraction();
        }

        internal static void SetUiScale(float scale)
        {
            float clamped = FloatingHintLayoutMath.FiniteClamp(
                scale, XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax, XingShuConfigKeys.EventSpawnUiScaleDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnUiScale, clamped);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._uiScale = clamped;
            _instance.ApplyToggleTransform();
            _instance.ApplyBannerTransform();
        }

        internal static void SetTogglePosition(float normX, float normY)
        {
            float cx = FloatingHintLayoutMath.FiniteClamp(normX, 0f, 1f, XingShuConfigKeys.EventSpawnToggleXDefault);
            float cy = FloatingHintLayoutMath.FiniteClamp(normY, 0f, 1f, XingShuConfigKeys.EventSpawnToggleYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnToggleX, cx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnToggleY, cy);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._toggleX = cx;
            _instance._toggleY = cy;
            _instance.ApplyToggleTransform();
        }

        internal static void SetBannerPosition(float normX, float normY)
        {
            float cx = FloatingHintLayoutMath.FiniteClamp(normX, 0f, 1f, XingShuConfigKeys.EventSpawnBannerXDefault);
            float cy = FloatingHintLayoutMath.FiniteClamp(normY, 0f, 1f, XingShuConfigKeys.EventSpawnBannerYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBannerX, cx);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBannerY, cy);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._bannerX = cx;
            _instance._bannerY = cy;
            _instance.ApplyBannerTransform();
        }

        internal static void ResetUiLayout()
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowToggle, XingShuConfigKeys.EventSpawnShowToggleDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowBanner, XingShuConfigKeys.EventSpawnShowBannerDefault);
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnUiLocked, XingShuConfigKeys.EventSpawnUiLockedDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnUiScale, XingShuConfigKeys.EventSpawnUiScaleDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnToggleX, XingShuConfigKeys.EventSpawnToggleXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnToggleY, XingShuConfigKeys.EventSpawnToggleYDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBannerX, XingShuConfigKeys.EventSpawnBannerXDefault);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBannerY, XingShuConfigKeys.EventSpawnBannerYDefault);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._showToggle = XingShuConfigKeys.EventSpawnShowToggleDefault;
            _instance._showBanner = XingShuConfigKeys.EventSpawnShowBannerDefault;
            _instance._uiLocked = XingShuConfigKeys.EventSpawnUiLockedDefault;
            _instance._uiScale = XingShuConfigKeys.EventSpawnUiScaleDefault;
            _instance._toggleX = XingShuConfigKeys.EventSpawnToggleXDefault;
            _instance._toggleY = XingShuConfigKeys.EventSpawnToggleYDefault;
            _instance._bannerX = XingShuConfigKeys.EventSpawnBannerXDefault;
            _instance._bannerY = XingShuConfigKeys.EventSpawnBannerYDefault;
            _instance._toggleDragging = false;
            _instance._bannerDragging = false;
            _instance.RefreshUiInteraction();
            _instance.ApplyToggleTransform();
            _instance.ApplyBannerTransform();
            _instance._nextTick = 0;
        }

        internal static void ClearLearnedMemory()
        {
            if (_instance == null) return;
            _instance._memory.ClearAll();
            _instance._nextTick = 0;
        }

        private void LoadUiConfig()
        {
            _showToggle = XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowToggle, XingShuConfigKeys.EventSpawnShowToggleDefault);
            _showBanner = XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowBanner, XingShuConfigKeys.EventSpawnShowBannerDefault);
            _uiLocked = XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnUiLocked, XingShuConfigKeys.EventSpawnUiLockedDefault);
            _uiScale = FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnUiScale, XingShuConfigKeys.EventSpawnUiScaleDefault),
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax, XingShuConfigKeys.EventSpawnUiScaleDefault);
            _toggleX = FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnToggleX, XingShuConfigKeys.EventSpawnToggleXDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnToggleXDefault);
            _toggleY = FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnToggleY, XingShuConfigKeys.EventSpawnToggleYDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnToggleYDefault);
            _bannerX = FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBannerX, XingShuConfigKeys.EventSpawnBannerXDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnBannerXDefault);
            _bannerY = FloatingHintLayoutMath.FiniteClamp(
                XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBannerY, XingShuConfigKeys.EventSpawnBannerYDefault),
                0f, 1f, XingShuConfigKeys.EventSpawnBannerYDefault);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
            // The forecast may be the only installed monster module.
            MonsterHeadBadgeHost.Install(gameObject);
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, XingShuConfigKeys.EventSpawnPreviewEnabledDefault);
            LoadUiConfig();
            try
            {
                string dataRoot = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(dataRoot))
                {
                    _memory.AttachPath(Path.Combine(dataRoot, "xingshu", "event_spawn_memory.txt"));
                }
            }
            catch
            {
            }
        }

        private void LateUpdate()
        {
            try
            {
                EnsureRpcHooks();
                FlushExpiredCapture(ThinkingClock.RealSeconds());
                double now = ThinkingClock.RealSeconds();
                bool covered = _room != null && (MonsterHeadBadgeHost.HintsCollapsed || MonsterHeadBadgeHost.BadgesCovered());
                if (covered != _covered)
                {
                    _covered = covered;
                    _nextTick = 0;
                }
                if (now >= _nextTick)
                {
                    _nextTick = now + 0.25;
                    RefreshForecast();
                }
                else if (!_covered && _enabled && _markers.Count > 0)
                {
                    PlaceAllMarkers();
                }
            }
            catch
            {
                ClearMarkers();
                HideBanner();
                if (_toggleRoot != null && !_toggleRoot.isDisposed) _toggleRoot.visible = false;
            }
        }

        private void EnsureRpcHooks()
        {
            if (!MonoSingletonProvider<NetManager>.hasInstance) return;
            var rpc = MonoSingletonProvider<NetManager>.inst?.RPC;
            if (rpc == null) return;
            if (_hookedRpcMgr != null && !ReferenceEquals(_hookedRpcMgr, rpc))
            {
                RestoreRpcHooks();
            }
            _hookedRpcMgr = rpc;

            if (rpc.MapEventS2C != null && rpc.MapEventS2C.OnMapEventS2CServerCallBackAsync != InterceptMapEvent)
            {
                _origMapEvent = rpc.MapEventS2C.OnMapEventS2CServerCallBackAsync;
                rpc.MapEventS2C.OnMapEventS2CServerCallBackAsync = InterceptMapEvent;
            }
            if (rpc.MonsterRefreshS2C != null && rpc.MonsterRefreshS2C.OnMonsterRefreshS2CServerCallBackAsync != InterceptMonsterRefresh)
            {
                _origMonsterRefresh = rpc.MonsterRefreshS2C.OnMonsterRefreshS2CServerCallBackAsync;
                rpc.MonsterRefreshS2C.OnMonsterRefreshS2CServerCallBackAsync = InterceptMonsterRefresh;
            }
            if (rpc.DelayProgressMapEventS2C != null && rpc.DelayProgressMapEventS2C.OnDelayProgressMapEventS2CServerCallBackAsync != InterceptDelayEvent)
            {
                _origDelayEvent = rpc.DelayProgressMapEventS2C.OnDelayProgressMapEventS2CServerCallBackAsync;
                rpc.DelayProgressMapEventS2C.OnDelayProgressMapEventS2CServerCallBackAsync = InterceptDelayEvent;
            }
        }

        private static void RestoreRpcHooks()
        {
            var rpc = _hookedRpcMgr;
            if (rpc == null) return;
            try
            {
                if (rpc.MapEventS2C != null && rpc.MapEventS2C.OnMapEventS2CServerCallBackAsync == InterceptMapEvent)
                    rpc.MapEventS2C.OnMapEventS2CServerCallBackAsync = _origMapEvent;
                if (rpc.MonsterRefreshS2C != null && rpc.MonsterRefreshS2C.OnMonsterRefreshS2CServerCallBackAsync == InterceptMonsterRefresh)
                    rpc.MonsterRefreshS2C.OnMonsterRefreshS2CServerCallBackAsync = _origMonsterRefresh;
                if (rpc.DelayProgressMapEventS2C != null && rpc.DelayProgressMapEventS2C.OnDelayProgressMapEventS2CServerCallBackAsync == InterceptDelayEvent)
                    rpc.DelayProgressMapEventS2C.OnDelayProgressMapEventS2CServerCallBackAsync = _origDelayEvent;
            }
            catch
            {
            }
            _origMapEvent = null;
            _origMonsterRefresh = null;
            _origDelayEvent = null;
            _hookedRpcMgr = null;
        }

        private static async UniTask InterceptMapEvent(MapEventS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnMapEventObserved(model, errId); } catch { }
            if (_origMapEvent != null) await _origMapEvent(model, errId, isDispatch);
        }

        private static async UniTask InterceptMonsterRefresh(MonsterRefreshS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnMonsterRefreshObserved(model, errId); } catch { }
            if (_origMonsterRefresh != null) await _origMonsterRefresh(model, errId, isDispatch);
        }

        private static async UniTask InterceptDelayEvent(DelayProgressMapEventS2C model, int errId, bool isDispatch)
        {
            try { _instance?.OnDelayProgressEventObserved(model, errId); } catch { }
            if (_origDelayEvent != null) await _origDelayEvent(model, errId, isDispatch);
        }

        // The first event can arrive before the first forecast tick in this room.
        private void BindRoom(RoomInfo room)
        {
            if (ReferenceEquals(_room, room)) return;
            CommitActiveCapture();
            _extraDelayEvents.Clear();
            _triggeredEventProgress.Clear();
            _room = room;
        }

        private void OnDelayProgressEventObserved(DelayProgressMapEventS2C model, int errId)
        {
            if (errId != 0 || model?.DelayProgressMapEvent == null) return;
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            var room = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
            if (room == null) return;
            BindRoom(room);
            foreach (var kv in model.DelayProgressMapEvent)
            {
                if (kv.Key > 0 && kv.Value > 0) _extraDelayEvents[kv.Key] = kv.Value;
            }
            _nextTick = 0;
        }

        private void OnMapEventObserved(MapEventS2C model, int errId)
        {
            if (errId != 0 || model == null || model.EventId <= 0) return;
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !HandCardDisplayManager.IsPVEMode()) return;
            var room = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
            if (room == null) return;

            double now = ThinkingClock.RealSeconds();
            BindRoom(room);
            CommitActiveCapture();
            _triggeredEventProgress[model.EventId] = room.GameProgress;

            // Skip recording random-tile spawn events so local memory never turns random rolls into false fixed points.
            MapEventInfoConfigure evCfg = null;
            if (StaticConfigure.MapEvent != null && StaticConfigure.MapEvent.InfoDict != null)
            {
                StaticConfigure.MapEvent.InfoDict.TryGetValue(model.EventId, out evCfg);
            }
            if (evCfg != null)
            {
                var spec = BuildEventSpec(evCfg, room.GameProgress, false);
                if (EventMonsterSpawnMath.IsRandomTileSpawnEvent(spec, null, IsKnownMonsterId))
                {
                    _nextTick = 0;
                    return;
                }
            }

            _capture = new ActiveEventCapture
            {
                MapId = room.MapId,
                SceneName = room.SceneConfig != null ? (room.SceneConfig.AssetName ?? "") : "",
                EventId = model.EventId,
                OpenedReal = now,
                LastRefreshReal = now,
            };
            _nextTick = 0;
        }

        private void OnMonsterRefreshObserved(MonsterRefreshS2C model, int errId)
        {
            if (errId != 0 || model?.Monster == null || _capture == null) return;
            var hero = model.Monster.Hero;
            if (hero == null || hero.HeroId <= 0) return;
            if (hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster) return;
            int spawnNodeId = hero.NodeId >= 0 ? hero.NodeId : hero.BeBornNodeId;
            if (spawnNodeId < 0) return;

            double now = ThinkingClock.RealSeconds();
            if (now - _capture.OpenedReal > CaptureMaxWindowSec)
            {
                CommitActiveCapture();
                return;
            }
            _capture.Spawns.Add(new KeyValuePair<int, int>(hero.HeroId, spawnNodeId));
            _capture.LastRefreshReal = now;
        }

        private void FlushExpiredCapture(double now)
        {
            if (_capture == null) return;
            if (now - _capture.OpenedReal >= CaptureMaxWindowSec ||
                (_capture.Spawns.Count > 0 && now - _capture.LastRefreshReal >= CaptureQuietWindowSec))
            {
                CommitActiveCapture();
            }
        }

        private void CommitActiveCapture()
        {
            var cap = _capture;
            _capture = null;
            if (cap == null || cap.Spawns.Count == 0) return;
            if (_memory.RecordRun(cap.MapId, cap.SceneName, cap.EventId, cap.Spawns))
            {
                _nextTick = 0;
            }
        }

        private void RefreshForecast()
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || !SimpleSingletonProvider<SceneManager>.hasInstance)
            {
                ClearSession("等待进入 PVE 对局");
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = logic?.room?.curRoomInfo;
            bool enteringRoom = !ReferenceEquals(_room, room);
            BindRoom(room);

            bool inPveBattle = room != null
                && HandCardDisplayManager.IsPVEMode()
                && logic.battle?.PlayerDatas != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;

            if (!inPveBattle)
            {
                ClearSession("等待进入 PVE 对局");
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;

            if (enteringRoom) _covered = MonsterHeadBadgeHost.HintsCollapsed || MonsterHeadBadgeHost.BadgesCovered();
            EnsureTogglePill(inCombat || _covered);

            var landMgr = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst : null;
            var nodeDict = landMgr != null ? landMgr.NodeDict : null;
            if (nodeDict == null || nodeDict.Count == 0)
            {
                ClearMarkers();
                HideBanner();
                _statusSummary = _enabled ? "等待地图格点加载" : "事件刷怪预警已关闭（点击右上角或此处开关启用）";
                return;
            }

            var validNodeIds = new HashSet<int>();
            var monsterLandIds = new List<int>();
            foreach (var kv in nodeDict)
            {
                if (kv.Value == null) continue;
                validNodeIds.Add(kv.Key);
                if (kv.Value.LandType == LandType.Monster)
                {
                    monsterLandIds.Add(kv.Key);
                }
            }
            monsterLandIds.Sort();

            int progressLimit;
            List<EventSpawnSpec> specs = CollectScheduledEvents(room, out progressLimit);
            int curProgress = room.GameProgress;
            int maxProgress = logic.battle != null ? logic.battle.CurMaxGameProgress : curProgress;
            string sceneName = room.SceneConfig != null ? (room.SceneConfig.AssetName ?? "") : "";
            int mapId = room.MapId;

            List<UpcomingEventSpawnPlan> plans = EventMonsterSpawnMath.BuildUpcomingPlans(
                curProgress,
                maxProgress,
                progressLimit,
                EventMonsterSpawnMath.DefaultLookaheadRounds,
                specs,
                validNodeIds,
                monsterLandIds,
                eventId => EventMonsterSpawnCatalog.LookupWithFallback(mapId, eventId, _memory.Lookup(mapId, sceneName, eventId), validNodeIds),
                ResolveMonsterName,
                IsKnownMonsterId,
                _triggeredEventProgress);

            _currentUpcomingCount = plans.Count;
            List<TileSpawnBadgeGroup> groups = EventMonsterSpawnMath.GroupByTile(plans);
            _currentMarkerTileCount = groups.Count;

            BuildStatusSummary(curProgress, plans);
            UpdateTogglePillVisual();

            if (!_enabled || inCombat || _covered)
            {
                ClearMarkers();
                HideBanner();
                return;
            }

            if (plans.Count == 0)
            {
                ClearMarkers();
                ShowBanner("2回合内暂无事件刷怪", false);
                return;
            }

            ShowBanner(BuildCompactBannerText(plans), HasAnyNextTurn(plans));
            if (groups.Count > 0)
            {
                RenderMarkers(groups, nodeDict);
            }
            else
            {
                ClearMarkers();
            }
        }

        private List<EventSpawnSpec> CollectScheduledEvents(RoomInfo room, out int progressLimit)
        {
            progressLimit = 0;
            var specs = new List<EventSpawnSpec>();

            var diffItems = room.MapDifficultyId.GetMapGameDifficultyItems();
            MapGameDifficultyConfigureItem diffCfg = null;
            if (diffItems != null && room.Difficulty >= 0 && room.Difficulty < diffItems.Count)
            {
                diffCfg = diffItems[room.Difficulty];
            }
            if (diffCfg != null)
            {
                progressLimit = diffCfg.ProgressLimit;
                var cfgs = diffCfg.MapEventInfoConfigures;
                if (cfgs != null)
                {
                    for (int i = 0; i < cfgs.Count; i++)
                    {
                        var cfg = cfgs[i];
                        if (cfg == null || cfg.Triggerparams == null || cfg.Triggerparams.Count == 0) continue;
                        int trig = cfg.Triggerparams[0];
                        if (trig > 0 && (progressLimit <= 0 || trig <= progressLimit))
                        {
                            specs.Add(BuildEventSpec(cfg, trig, false));
                            continue;
                        }
                        // Chained delayed map event: Triggerparams = [prereqEventId (>= 30000), offsetRounds (1..20)]
                        // Examples: 82015 Ev 32089 [32088, 4], 32090 [32088, 7]; 82012 diff4 Ev 32152..32154, 32162..32164
                        if (cfg.Triggerparams.Count >= 2 && trig >= 30000)
                        {
                            int offset = cfg.Triggerparams[1];
                            int baseProg;
                            if (offset > 0 && offset <= 20 && _triggeredEventProgress.TryGetValue(trig, out baseProg) && baseProg > 0)
                            {
                                int inferredTrig = baseProg + offset;
                                if (progressLimit <= 0 || inferredTrig <= progressLimit)
                                {
                                    specs.Add(BuildEventSpec(cfg, inferredTrig, true));
                                }
                            }
                        }
                    }
                }
            }

            // Include dynamically scheduled delayed map events (e.g. Boss/mission triggers)
            MergeDelayedEvents(room.info?.DelayProgressMapEvent, specs, EventSpawnScheduleSource.RoomSnapshot);
            MergeDelayedEvents(_extraDelayEvents, specs, EventSpawnScheduleSource.ServerUpdate);
            return specs;
        }

        private static void MergeDelayedEvents(
            IEnumerable<KeyValuePair<int, int>> delayed,
            List<EventSpawnSpec> specs,
            EventSpawnScheduleSource source)
        {
            if (delayed == null) return;
            foreach (var kv in delayed)
            {
                int eventId = kv.Key;
                int trig = kv.Value;
                if (eventId <= 0 || trig <= 0) continue;
                MapEventInfoConfigure cfg;
                if (StaticConfigure.MapEvent != null && StaticConfigure.MapEvent.InfoDict != null &&
                    StaticConfigure.MapEvent.InfoDict.TryGetValue(eventId, out cfg) && cfg != null)
                {
                    var spec = BuildEventSpec(cfg, trig, true);
                    spec.ScheduleSource = source;
                    specs.Add(spec);
                }
            }
        }

        private static EventSpawnSpec BuildEventSpec(MapEventInfoConfigure cfg, int triggerProgress, bool isDelayed)
        {
            var spec = new EventSpawnSpec
            {
                EventId = cfg.Id,
                TriggerProgress = triggerProgress,
                IsDelayedSchedule = isDelayed,
            };

            try
            {
                var card = cfg.MapEventCardConfigure;
                if (card != null)
                {
                    if (card.NameID > 0) spec.EventName = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(card.NameID, UIStringType.MapEvent));
                    if (card.DescId > 0) spec.EventDesc = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(card.DescId, UIStringType.MapEvent));
                }
            }
            catch
            {
            }

            if (cfg.Params1 != null) for (int i = 0; i < cfg.Params1.Count; i++) spec.Params1.Add(cfg.Params1[i]);
            if (cfg.Params2 != null) for (int i = 0; i < cfg.Params2.Count; i++) spec.Params2.Add(cfg.Params2[i]);
            if (cfg.TriggerLandUnits != null) for (int i = 0; i < cfg.TriggerLandUnits.Count; i++) spec.TriggerLandUnits.Add(cfg.TriggerLandUnits[i]);

            if (cfg.MapEventEffectConfigs != null)
            {
                foreach (var kv in cfg.MapEventEffectConfigs)
                {
                    var vals = kv.Value?.Values;
                    switch ((MapEventEffectType)kv.Key)
                    {
                        case MapEventEffectType.CreateMonster:
                        case MapEventEffectType.CreateMonsterOneKind:
                            spec.HasCreateMonsterEffect = true;
                            if (vals != null) for (int i = 0; i < vals.Count; i++) spec.RandomMonsterIds.Add(vals[i]);
                            break;
                        case MapEventEffectType.LandUnitsGroupIdTrigger:
                            if (vals != null) for (int i = 0; i < vals.Count; i++) spec.LandUnitGroupIds.Add(vals[i]);
                            break;
                        case MapEventEffectType.ActiveBoss:
                            if (vals != null) for (int i = 0; i < vals.Count; i++) spec.ActiveBossIds.Add(vals[i]);
                            break;
                    }
                }
            }

            return spec;
        }

        private static bool IsKnownMonsterId(int id)
        {
            if (id <= 0) return false;
            try
            {
                if (StaticConfigure.Monster != null && StaticConfigure.Monster.InfoDict != null &&
                    StaticConfigure.Monster.InfoDict.ContainsKey(id))
                {
                    return true;
                }
            }
            catch
            {
            }
            return id >= 1000 && id < 2000;
        }

        private static string ResolveMonsterName(int monsterId)
        {
            if (monsterId <= 0) return "";
            try
            {
                MonsterInfoConfigure cfg;
                if (StaticConfigure.Monster != null && StaticConfigure.Monster.InfoDict != null &&
                    StaticConfigure.Monster.InfoDict.TryGetValue(monsterId, out cfg) && cfg != null && cfg.NameID > 0)
                {
                    string local = GameTextResolver.StripRichTags(GameTextResolver.SafeGetLocal(cfg.NameID, UIStringType.Monster));
                    if (!string.IsNullOrEmpty(local)) return local;
                }
            }
            catch
            {
            }
            return "怪物" + monsterId;
        }

        private void BuildStatusSummary(int curProgress, List<UpcomingEventSpawnPlan> plans)
        {
            var sb = new StringBuilder();
            sb.Append(_enabled ? "状态：已开启" : "状态：已关闭");
            sb.Append(" · 当前进度第 ").Append(curProgress).Append(" 轮 · 内置 ")
              .Append(EventMonsterSpawnCatalog.BuiltInEventCount).Append(" 组实测记录 / 本地记忆 ")
              .Append(_memory.BucketCount).Append(" 组\n");
            if (plans.Count == 0)
            {
                sb.Append("未来 2 回合内无事件刷怪计划。");
            }
            else
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    if (i > 0) sb.Append('\n');
                    sb.Append(EventMonsterSpawnMath.FormatPlanSummaryLine(plans[i]));
                }
            }
            _statusSummary = sb.ToString();
        }

        private static bool HasAnyNextTurn(List<UpcomingEventSpawnPlan> plans)
        {
            for (int i = 0; i < plans.Count; i++)
            {
                if (plans[i].TurnsAhead <= 1) return true;
            }
            return false;
        }

        private static string BuildCompactBannerText(List<UpcomingEventSpawnPlan> plans)
        {
            var sb = new StringBuilder();
            sb.Append("刷怪预警(2回合内)：");
            int shown = Math.Min(plans.Count, 2);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append("  |  ");
                var p = plans[i];
                string turn = p.TurnsAhead <= 1 ? "下回合" : (p.TurnsAhead + "回合后");
                sb.Append(turn).Append("·").Append(p.EventName);
                if (p.UsesMonsterTileFallback)
                {
                    if (p.RandomRoster.Count > 0)
                    {
                        sb.Append("(随机:");
                        int rShown = Math.Min(p.RandomRoster.Count, 2);
                        for (int r = 0; r < rShown; r++)
                        {
                            if (r > 0) sb.Append("/");
                            sb.Append(p.RandomRoster[r].Key).Append("×").Append(p.RandomRoster[r].Value);
                        }
                        if (p.RandomRoster.Count > rShown) sb.Append("等");
                        sb.Append(")");
                    }
                    else
                    {
                        sb.Append("(怪物格候选").Append(p.Points.Count).Append("处)");
                    }
                }
                else
                {
                    sb.Append("(").Append(EventMonsterSpawnMath.PositionSummary(p)).Append(")");
                }
            }
            if (plans.Count > shown) sb.Append(" 等").Append(plans.Count).Append("项");
            return sb.ToString();
        }

        private void RenderMarkers(List<TileSpawnBadgeGroup> groups, Dictionary<int, UnitLand> nodeDict)
        {
            if (GRoot.inst == null) return;
            var desired = new List<KeyValuePair<TileSpawnBadgeGroup, Vector3>>();
            for (int i = 0; i < groups.Count; i++)
            {
                UnitLand land;
                if (nodeDict.TryGetValue(groups[i].NodeId, out land) && land != null)
                {
                    desired.Add(new KeyValuePair<TileSpawnBadgeGroup, Vector3>(groups[i], land.transform.position + Vector3.up * 0.45f));
                }
            }

            while (_markers.Count < desired.Count)
            {
                var ring = new GGraph { name = "XINGSHU_EventSpawnRing", touchable = false };
                var bg = new GGraph { name = "XINGSHU_EventSpawnBg", touchable = false };
                var txt = new GTextField
                {
                    name = "XINGSHU_EventSpawnTxt",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    stroke = 1.2f,
                    strokeColor = new Color(0.05f, 0.06f, 0.09f, 0.94f),
                };
                int idx = Math.Max(0, GRoot.inst.numChildren);
                GRoot.inst.AddChildAt(ring, idx);
                GRoot.inst.AddChildAt(bg, idx + 1);
                GRoot.inst.AddChildAt(txt, idx + 2);
                _markers.Add(new SpawnMarkerVisual { Ring = ring, Back = bg, Text = txt });
            }

            // PlaceAllMarkers restores visibility every frame when a tile is on camera.
            // Retire excess markers when a wave shrinks, even if the next wave is nonempty.
            ClearMarkers(desired.Count);

            bool isMobile = XingShuMobileUIHelper.IsMobile;
            for (int i = 0; i < desired.Count; i++)
            {
                var group = desired[i].Key;
                var vis = _markers[i];
                vis.WorldPos = desired[i].Value;

                string label = EventMonsterSpawnMath.FormatTileBadgeText(group);
                var tf = vis.Text.textFormat;
                tf.size = isMobile ? 20 : 16;
                tf.bold = true;
                tf.color = Color.white;
                vis.Text.textFormat = tf;
                if (vis.Text.text != label) vis.Text.text = label;

                Color fill;
                Color border;
                if (group.PrimarySourceKind == EventSpawnSourceKind.MonsterTileCandidate ||
                    group.PrimarySourceKind == EventSpawnSourceKind.RecordedCandidate)
                {
                    fill = group.MinTurnsAhead <= 1
                        ? new Color(0.14f, 0.48f, 0.62f, 0.88f)
                        : new Color(0.16f, 0.36f, 0.48f, 0.80f);
                    border = new Color(0.55f, 0.92f, 1f, 0.92f);
                }
                else if (group.MinTurnsAhead <= 1)
                {
                    fill = new Color(0.84f, 0.20f, 0.22f, 0.94f);
                    border = new Color(1f, 0.86f, 0.42f, 0.96f);
                }
                else
                {
                    fill = new Color(0.82f, 0.52f, 0.08f, 0.92f);
                    border = new Color(1f, 0.94f, 0.72f, 0.92f);
                }

                float w = Mathf.Max(56f, vis.Text.width + 16f);
                float h = Mathf.Max(24f, vis.Text.height + 8f);
                vis.Back.DrawRoundRect(w, h, fill, new[] { 8f, 8f, 8f, 8f });
                vis.Ring.DrawEllipse(22f, 12f, border);
            }

            PlaceAllMarkers();
        }

        private Func<float, float, float, float, bool> _occupied;

        private static bool Overlaps(float x, float y, float w, float h,
            float left, float top, float width, float height)
        {
            return x < left + width + 2f && x + w + 2f > left &&
                y < top + height + 2f && y + h + 2f > top;
        }

        private bool OverlapsHud(float x, float y, float w, float h)
        {
            return MonsterHeadBadgeHost.IntersectsHud(x, y, w, h) ||
                (_toggleRoot != null && !_toggleRoot.isDisposed && _toggleRoot.visible &&
                    Overlaps(x, y, w, h, _toggleRoot.x, _toggleRoot.y, _toggleW * _uiScale, _toggleH * _uiScale)) ||
                (_bannerRoot != null && !_bannerRoot.isDisposed && _bannerRoot.visible &&
                    Overlaps(x, y, w, h, _bannerRoot.x, _bannerRoot.y, _bannerW * _uiScale, _bannerH * _uiScale));
        }

        private bool LabelOccupied(float x, float y, float w, float h)
        {
            if (OverlapsHud(x, y, w, h)) return true;
            foreach (var other in _markers)
            {
                if (other.RingReserved && Overlaps(x, y, w, h, other.Ring.x - 12f, other.Ring.y - 7f, 24f, 14f))
                    return true;
                var back = other.Back;
                if (other.LabelPlaced && Overlaps(x, y, w, h, back.x, back.y, back.width, back.height)) return true;
            }
            return false;
        }

        private void PlaceAllMarkers()
        {
            if (_markers.Count == 0 || GRoot.inst == null) return;
            Camera cam = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                ? BattleSceneController.inst.mainCamera
                : Camera.main;

            if (_occupied == null) _occupied = LabelOccupied;
            float pulse = 1f + 0.08f * Mathf.Sin((float)(ThinkingClock.RealSeconds() * 5.0));
            float width = GRoot.inst.width, height = GRoot.inst.height;

            // Reserve every on-screen ring first. Projection must not reactivate
            // an off-screen marker or use last frame's text bounds.
            foreach (var vis in _markers)
            {
                if (vis.Back.isDisposed || vis.Text.isDisposed || vis.Ring.isDisposed)
                {
                    ClearMarkers();
                    _nextTick = 0;
                    return;
                }
                vis.RingReserved = vis.LabelPlaced = false;
                if (cam == null) continue;
                Vector3 scr = cam.WorldToScreenPoint(vis.WorldPos);
                if (scr.z <= 0.1f) continue;
                Vector2 local = GRoot.inst.GlobalToLocal(new Vector2(scr.x, Screen.height - scr.y));
                if (local.x < 12f || local.x > width - 12f || local.y < 0f || local.y > height - 15f ||
                    OverlapsHud(local.x - 12f, local.y + 1f, 24f, 14f)) continue;
                vis.Ring.SetPivot(0.5f, 0.5f, true);
                vis.Ring.SetScale(pulse, pulse);
                vis.Ring.SetXY(local.x, local.y + 8f);
                vis.RingReserved = true;
            }

            // Nearest waves have placement priority. Omit a label for this frame
            // if none of its adjacent positions are free. The ring still marks the tile.
            foreach (var vis in _markers)
            {
                vis.Ring.visible = vis.RingReserved;
                if (!vis.RingReserved || !EventMonsterSpawnMath.TryPlaceLabel(vis.Ring.x, vis.Ring.y - 8f,
                    vis.Back.width, vis.Back.height, width, height, _occupied, out float bx, out float by))
                {
                    vis.Back.visible = vis.Text.visible = false;
                    continue;
                }
                vis.Back.SetXY(bx, by);
                vis.Text.SetXY(bx + (vis.Back.width - vis.Text.width) * .5f,
                    by + (vis.Back.height - vis.Text.height) * .5f);
                vis.LabelPlaced = true;
                vis.Back.visible = vis.Text.visible = true;
            }
        }

        private void RefreshUiInteraction()
        {
            if (_bannerRoot != null && !_bannerRoot.isDisposed)
            {
                _bannerRoot.touchable = !_uiLocked;
                _bannerRoot.opaque = !_uiLocked;
            }
        }

        private void ApplyToggleTransform()
        {
            if (_toggleRoot == null || _toggleRoot.isDisposed || GRoot.inst == null) return;
            _toggleRoot.SetScale(_uiScale, _uiScale);
            if (_toggleDragging) return;
            FloatingHintLayoutMath.ComputeClampedXY(
                GRoot.inst.width, GRoot.inst.height,
                _toggleW, _toggleH,
                _uiScale, _toggleX, _toggleY,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out float px, out float py);
            _toggleRoot.SetXY(px, py);
        }

        private void ApplyBannerTransform()
        {
            if (_bannerRoot == null || _bannerRoot.isDisposed || GRoot.inst == null) return;
            _bannerRoot.SetScale(_uiScale, _uiScale);
            if (_bannerDragging) return;
            FloatingHintLayoutMath.ComputeClampedXY(
                GRoot.inst.width, GRoot.inst.height,
                _bannerW, _bannerH,
                _uiScale, _bannerX, _bannerY,
                FloatingHintLayoutMath.DefaultScreenMargin,
                out float bx, out float by);
            _bannerRoot.SetXY(bx, by);
        }

        private void EnsureTogglePill(bool inCombat)
        {
            if (GRoot.inst == null) return;
            if (_toggleRoot == null || _toggleRoot.isDisposed || _toggleBg == null || _toggleBg.isDisposed || _toggleTxt == null || _toggleTxt.isDisposed)
            {
                DisposeTogglePill();
                _toggleRoot = new GComponent
                {
                    name = "XINGSHU_EventSpawnToggleRoot",
                    touchable = true,
                    opaque = true,
                    sortingOrder = 520,
                };
                _toggleRoot.SetPivot(0f, 0f, false);
                XingShuOverlayInput.Protect(_toggleRoot);

                _toggleBg = new GGraph { name = "XINGSHU_EventSpawnToggleBg", touchable = false };
                _toggleTxt = new GTextField
                {
                    name = "XINGSHU_EventSpawnToggleTxt",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    stroke = 1f,
                    strokeColor = new Color(0.05f, 0.06f, 0.1f, 0.9f),
                };
                _toggleRoot.AddChild(_toggleBg);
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
                    if (!_toggleDragging && delta.sqrMagnitude >= 36f)
                    {
                        _toggleDragging = true;
                    }
                    if (_toggleDragging)
                    {
                        FloatingHintLayoutMath.ClampXYToBounds(
                            GRoot.inst.width, GRoot.inst.height,
                            _toggleW, _toggleH,
                            _uiScale,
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
                                _uiScale, _toggleRoot.x, _toggleRoot.y,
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
            if (_toggleRoot == null || _toggleRoot.isDisposed || _toggleBg == null || _toggleBg.isDisposed || _toggleTxt == null || _toggleTxt.isDisposed || GRoot.inst == null) return;
            bool isMobile = XingShuMobileUIHelper.IsMobile;
            var tf = _toggleTxt.textFormat;
            tf.size = isMobile ? 20 : 15;
            tf.bold = true;
            tf.color = _enabled ? new Color(1f, 0.96f, 0.85f, 1f) : new Color(0.84f, 0.88f, 0.94f, 0.92f);
            _toggleTxt.textFormat = tf;

            string label = _enabled
                ? (_currentUpcomingCount > 0 ? $"刷怪预警:开({_currentUpcomingCount})" : "刷怪预警:开")
                : (_currentUpcomingCount > 0 ? $"刷怪预警({_currentUpcomingCount})" : "刷怪预警:关");
            if (_toggleTxt.text != label) _toggleTxt.text = label;

            float w = Mathf.Max(isMobile ? 128f : 104f, _toggleTxt.width + 18f);
            float h = isMobile ? 34f : 26f;
            _toggleW = w;
            _toggleH = h;
            Color bg = _enabled
                ? new Color(0.78f, 0.24f, 0.20f, 0.90f)
                : new Color(0.08f, 0.11f, 0.16f, 0.78f);
            _toggleRoot.SetSize(w, h);
            _toggleBg.SetSize(w, h);
            _toggleBg.DrawRoundRect(w, h, bg, new[] { 12f, 12f, 12f, 12f });
            _toggleTxt.SetXY((w - _toggleTxt.width) * 0.5f, (h - _toggleTxt.height) * 0.5f);

            if (!isMobile)
            {
                _toggleRoot.tooltips = _uiLocked
                    ? "点击开关刷怪预警（位置已锁定，可在 F1 -> 怪物行动可视 解锁或微调）"
                    : "点击开关刷怪预警 · 按住拖动可自由调整位置";
            }
            ApplyToggleTransform();
        }

        private void ShowBanner(string text, bool urgent)
        {
            if (GRoot.inst == null) return;
            if (!_showBanner || XingShuUICenter.IsOpen)
            {
                HideBanner();
                return;
            }
            if (_bannerRoot == null || _bannerRoot.isDisposed || _bannerBg == null || _bannerBg.isDisposed || _bannerTxt == null || _bannerTxt.isDisposed)
            {
                DisposeBanner();
                _bannerRoot = new GComponent
                {
                    name = "XINGSHU_EventSpawnBannerRoot",
                    touchable = !_uiLocked,
                    opaque = !_uiLocked,
                    sortingOrder = 515,
                };
                _bannerRoot.SetPivot(0f, 0f, false);
                XingShuOverlayInput.Protect(_bannerRoot);

                _bannerBg = new GGraph { name = "XINGSHU_EventSpawnBannerBg", touchable = false };
                _bannerTxt = new GTextField
                {
                    name = "XINGSHU_EventSpawnBannerTxt",
                    touchable = false,
                    singleLine = true,
                    autoSize = AutoSizeType.Both,
                    stroke = 1f,
                    strokeColor = new Color(0.05f, 0.06f, 0.09f, 0.92f),
                };
                _bannerRoot.AddChild(_bannerBg);
                _bannerRoot.AddChild(_bannerTxt);

                _bannerRoot.onTouchBegin.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (_uiLocked || ctx?.inputEvent == null || GRoot.inst == null) return;
                    _bannerTouchId = ctx.inputEvent.touchId;
                    _bannerDragging = false;
                    _bannerTouchStartLocal = GRoot.inst.GlobalToLocal(ctx.inputEvent.position);
                    _bannerOriginAtTouch = _bannerRoot.xy;
                    ctx.CaptureTouch();
                    ctx.StopPropagation();
                });
                _bannerRoot.onTouchMove.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (_uiLocked || ctx?.inputEvent == null || GRoot.inst == null) return;
                    if (ctx.inputEvent.touchId != _bannerTouchId) return;
                    Vector2 cur = GRoot.inst.GlobalToLocal(ctx.inputEvent.position);
                    Vector2 delta = cur - _bannerTouchStartLocal;
                    if (!_bannerDragging && delta.sqrMagnitude >= 16f)
                    {
                        _bannerDragging = true;
                    }
                    if (_bannerDragging)
                    {
                        FloatingHintLayoutMath.ClampXYToBounds(
                            GRoot.inst.width, GRoot.inst.height,
                            _bannerW, _bannerH,
                            _uiScale,
                            _bannerOriginAtTouch.x + delta.x,
                            _bannerOriginAtTouch.y + delta.y,
                            FloatingHintLayoutMath.DefaultScreenMargin,
                            out float cx, out float cy);
                        _bannerRoot.SetXY(cx, cy);
                        ctx.StopPropagation();
                    }
                });
                _bannerRoot.onTouchEnd.Set((EventCallback1)delegate(EventContext ctx)
                {
                    if (ctx?.inputEvent == null || ctx.inputEvent.touchId != _bannerTouchId) return;
                    bool wasDragging = _bannerDragging;
                    _bannerDragging = false;
                    _bannerTouchId = int.MinValue;
                    ctx.StopPropagation();
                    if (wasDragging && GRoot.inst != null && _bannerRoot != null && !_bannerRoot.isDisposed)
                    {
                        FloatingHintLayoutMath.ComputeNormalizedFromXY(
                            GRoot.inst.width, GRoot.inst.height,
                            _bannerW, _bannerH,
                            _uiScale, _bannerRoot.x, _bannerRoot.y,
                            FloatingHintLayoutMath.DefaultScreenMargin,
                            out float nx, out float ny);
                        SetBannerPosition(nx, ny);
                    }
                });

                GRoot.inst.AddChild(_bannerRoot);
            }

            bool isMobile = XingShuMobileUIHelper.IsMobile;
            var tf = _bannerTxt.textFormat;
            tf.size = isMobile ? 19 : 15;
            tf.bold = true;
            tf.color = urgent ? new Color(1f, 0.95f, 0.78f, 1f) : new Color(0.86f, 0.94f, 1f, 1f);
            _bannerTxt.textFormat = tf;
            if (_bannerTxt.text != text) _bannerTxt.text = text;

            float w = _bannerTxt.width + 24f;
            float h = _bannerTxt.height + 10f;
            _bannerW = w;
            _bannerH = h;
            Color fill = urgent
                ? new Color(0.45f, 0.12f, 0.12f, 0.88f)
                : new Color(0.08f, 0.14f, 0.22f, 0.84f);
            _bannerRoot.SetSize(w, h);
            _bannerBg.SetSize(w, h);
            _bannerBg.DrawRoundRect(w, h, fill, new[] { 10f, 10f, 10f, 10f });
            _bannerTxt.SetXY(12f, 5f);
            RefreshUiInteraction();
            if (!isMobile && !_uiLocked)
            {
                _bannerRoot.tooltips = "按住拖动可调整预警横幅位置（可在 F1 -> 怪物行动可视 锁定或隐藏）";
            }
            ApplyBannerTransform();
            _bannerRoot.visible = true;
        }

        private void HideBanner()
        {
            if (_bannerRoot != null && !_bannerRoot.isDisposed) _bannerRoot.visible = false;
        }

        private void ClearMarkers(int keep = 0)
        {
            for (int i = _markers.Count - 1; i >= keep; i--)
            {
                var vis = _markers[i];
                _markers.RemoveAt(i);
                if (vis.Ring != null && !vis.Ring.isDisposed) vis.Ring.Dispose();
                if (vis.Back != null && !vis.Back.isDisposed) vis.Back.Dispose();
                if (vis.Text != null && !vis.Text.isDisposed) vis.Text.Dispose();
            }
        }

        private void DisposeTogglePill()
        {
            _toggleDragging = false;
            _toggleTouchId = int.MinValue;
            if (_toggleRoot != null && !_toggleRoot.isDisposed) _toggleRoot.Dispose();
            _toggleRoot = null;
            _toggleTxt = null;
            _toggleBg = null;
        }

        private void DisposeBanner()
        {
            _bannerDragging = false;
            _bannerTouchId = int.MinValue;
            if (_bannerRoot != null && !_bannerRoot.isDisposed) _bannerRoot.Dispose();
            _bannerRoot = null;
            _bannerTxt = null;
            _bannerBg = null;
        }

        private void ClearSession(string reason)
        {
            CommitActiveCapture();
            ClearMarkers();
            DisposeBanner();
            DisposeTogglePill();
            _room = null;
            _extraDelayEvents.Clear();
            _triggeredEventProgress.Clear();
            _currentUpcomingCount = 0;
            _currentMarkerTileCount = 0;
            _statusSummary = reason;
        }

        private void OnDisable()
        {
            ClearSession("事件刷怪预警已停用");
            RestoreRpcHooks();
        }

        private void OnDestroy()
        {
            ClearSession("事件刷怪预警已销毁");
            RestoreRpcHooks();
            if (_instance == this) _instance = null;
        }
    }
}
