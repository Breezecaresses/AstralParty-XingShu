using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Core.Camera;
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
    /// - The pixel figure of the monster stands faintly on its tile, a small plate tells when it comes and who it is.
    /// - A bar under the round counter lists the next waves. Its eye turns the whole forecast off and on.
    /// - Follows the progress of the match, however it changes: a round, a fallen player, an event or a mission.
    /// - Automatically records live MonsterRefreshS2C spawns right after MapEventS2C so server-side
    ///   LandUnits maps can display observed candidates without guessing the tile type.
    /// </summary>
    [DefaultExecutionOrder(120)] // Project after the hero panels (110) have reserved this frame's HUD.
    public sealed class EventMonsterSpawnRuntime : MonoBehaviour
    {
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
        private readonly List<SpawnTileMark> _marks = new List<SpawnTileMark>();
        private readonly SpawnArrivals _arrivals = new SpawnArrivals();
        private readonly Dictionary<int, int> _extraDelayEvents = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _triggeredEventProgress = new Dictionary<int, int>();
        private bool _awaitsVote;

        // The marks and the bar fail on their own: one of them must not take the other with it.
        private readonly PanelGuard _guard = new PanelGuard("spawn"), _boardGuard = new PanelGuard("spawn marks"),
            _barGuard = new PanelGuard("spawn bar");
        private SpawnBarView _bar;
        private List<SpawnWave> _waves = new List<SpawnWave>();
        // For somebody else, who looks this many steps ahead. 0 as long as nobody has asked.
        private List<SpawnWave> _ahead;
        private int _farther, _limit;
        private bool _enabled;
        private bool _showBar;
        private bool _uiLocked = XingShuConfigKeys.EventSpawnUiLockedDefault;
        private SpawnLook _look;
        // Where somebody has put the bar. Without it, it is at its own place under the rounds.
        private Vector2? _barPlace;
        // What there is to see at the moment. A fight or a window hides it.
        private bool _shown;
        private int _progress = -1;
        private double _nextGlance;
        private int _visits;
        private string _visited = "";
        private object _room;
        private double _nextTick;
        private bool _covered;
        private bool _markTouchPressed;
        private bool _markTouchDragged;
        private Vector2 _markTouchPressedAt;
        private string _statusSummary = "等待进入 PVE 对局";
        private ActiveEventCapture _capture;

        internal static bool HasBoardHints => _instance != null && _instance.isActiveAndEnabled &&
            (_instance._enabled || _instance._showBar);

        internal static bool IsEnabled => _instance != null
            ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, XingShuConfigKeys.EventSpawnPreviewEnabledDefault);

        internal static bool ShowBar => _instance != null ? _instance._showBar : ReadShowBar();

        internal static bool UiLocked => _instance != null
            ? _instance._uiLocked
            : XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnUiLocked, XingShuConfigKeys.EventSpawnUiLockedDefault);

        internal static SpawnLook Look => _instance != null ? _instance._look : ReadLook();

        internal static string Summary => _instance == null
            ? "等待刷怪预警初始化"
            : _instance._statusSummary;

        internal static int LearnedEventCount => _instance == null ? 0 : _instance._memory.BucketCount;

        private static bool Loaded => LauncherModules.CanLoad(nameof(EventMonsterSpawnRuntime));

        internal static void Install(GameObject host)
        {
            if (!Loaded) return;
            // It may be there already, and has only been working for somebody else.
            if (_instance != null)
            {
                MonsterHeadBadgeHost.Install(host);
                _instance.ReadSwitches();
                _instance._nextTick = 0;
            }
            else Follow(host);
        }

        // Without the module it shows nothing by itself, but it still knows what is coming.
        internal static void Follow(GameObject host)
        {
            if (host == null || _instance != null) return;
            _instance = host.GetComponent<EventMonsterSpawnRuntime>() ?? host.AddComponent<EventMonsterSpawnRuntime>();
        }

        // What comes within so many steps of the progress. Null when that is not known, or not yet.
        internal static List<SpawnWave> Ahead(int steps, out int progress, out int limit)
        {
            progress = limit = 0;
            if (_instance == null) return null;
            if (_instance._farther != steps)
            {
                _instance._farther = steps;
                _instance._ahead = null;
                _instance._nextTick = 0;
            }
            progress = _instance._progress;
            limit = _instance._limit;
            return _instance._room == null ? null : _instance._ahead;
        }

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._enabled = value;
            _instance._nextTick = 0;
        }

        // There used to be a button and a banner, each with a switch of its own. Both keys are kept
        // for whoever goes back to an older version.
        private static bool ReadShowBar() =>
            XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowToggle, XingShuConfigKeys.EventSpawnShowToggleDefault) ||
            XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnShowBanner, XingShuConfigKeys.EventSpawnShowBannerDefault);

        internal static void SetShowBar(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowToggle, value);
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnShowBanner, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._showBar = value;
            _instance._nextTick = 0;
        }

        internal static void SetUiLocked(bool locked)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.EventSpawnUiLocked, locked);
            XingShuConfigService.Save();
            if (_instance != null) _instance._uiLocked = locked;
        }

        private static SpawnLook ReadLook() => new SpawnLook
        {
            Scale = Read(XingShuConfigKeys.EventSpawnUiScale, XingShuConfigKeys.EventSpawnUiScaleDefault,
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax),
            Figure = Read(XingShuConfigKeys.EventSpawnFigureSolid, XingShuConfigKeys.EventSpawnFigureSolidDefault, 0f, 1f),
            Tag = Read(XingShuConfigKeys.EventSpawnTagSolid, XingShuConfigKeys.EventSpawnTagSolidDefault, 0f, 1f)
        };

        private static float Read(string key, float standard, float least, float most) =>
            FloatingHintLayoutMath.FiniteClamp(XingShuConfigService.GetFloat(key, standard), least, most, standard);

        internal static void SetLook(SpawnLook look)
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnUiScale, FloatingHintLayoutMath.FiniteClamp(look.Scale,
                XingShuConfigKeys.EventSpawnUiScaleMin, XingShuConfigKeys.EventSpawnUiScaleMax, XingShuConfigKeys.EventSpawnUiScaleDefault));
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnFigureSolid,
                FloatingHintLayoutMath.FiniteClamp(look.Figure, 0f, 1f, XingShuConfigKeys.EventSpawnFigureSolidDefault));
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnTagSolid,
                FloatingHintLayoutMath.FiniteClamp(look.Tag, 0f, 1f, XingShuConfigKeys.EventSpawnTagSolidDefault));
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._look = ReadLook();
            _instance._nextTick = 0;
        }

        // Where the old banner had been put says nothing about this one, which has a place of its own.
        private static Vector2? ReadBarPlace()
        {
            float x = XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBarX, XingShuConfigKeys.EventSpawnBarUnmoved);
            float y = XingShuConfigService.GetFloat(XingShuConfigKeys.EventSpawnBarY, XingShuConfigKeys.EventSpawnBarUnmoved);
            return x >= 0f && x <= 1f && y >= 0f && y <= 1f ? new Vector2(x, y) : (Vector2?)null;
        }

        // Where its foot is, in shares of the screen. In the middle at the top as long as it has not been moved.
        internal static Vector2 BarPlace => (_instance != null ? _instance._barPlace ?? _instance._bar?.Share : ReadBarPlace()) ?? new Vector2(.4f, .03f);

        // Null as long as it has not been moved.
        internal static Vector2? KeptBarPlace => _instance != null ? _instance._barPlace : ReadBarPlace();

        internal static void SetBarPlace(Vector2? place)
        {
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBarX, place?.x ?? XingShuConfigKeys.EventSpawnBarUnmoved);
            XingShuConfigService.SetFloat(XingShuConfigKeys.EventSpawnBarY, place?.y ?? XingShuConfigKeys.EventSpawnBarUnmoved);
            XingShuConfigService.Save();
            if (_instance != null) _instance._barPlace = place;
        }

        internal static void ResetUiLayout()
        {
            SetShowBar(true);
            SetUiLocked(XingShuConfigKeys.EventSpawnUiLockedDefault);
            SetBarPlace(null);
            SetLook(new SpawnLook
            {
                Scale = XingShuConfigKeys.EventSpawnUiScaleDefault,
                Figure = XingShuConfigKeys.EventSpawnFigureSolidDefault,
                Tag = XingShuConfigKeys.EventSpawnTagSolidDefault
            });
        }

        internal static void ClearLearnedMemory()
        {
            if (_instance == null) return;
            _instance._memory.ClearAll();
            _instance._nextTick = 0;
        }

        private void LoadUiConfig()
        {
            ReadSwitches();
            _uiLocked = XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnUiLocked, XingShuConfigKeys.EventSpawnUiLockedDefault);
            _look = ReadLook();
            _barPlace = ReadBarPlace();
        }

        private void ReadSwitches()
        {
            _enabled = Loaded && XingShuConfigService.GetBool(XingShuConfigKeys.EventSpawnPreviewEnabled, XingShuConfigKeys.EventSpawnPreviewEnabledDefault);
            _showBar = Loaded && ReadShowBar();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
            // The forecast may be the only installed monster module; headless Follow() for Hiro does not need monster plates.
            if (Loaded) MonsterHeadBadgeHost.Install(gameObject);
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
                double now = ThinkingClock.RealSeconds();
                FlushExpiredCapture(now);
                bool covered = _room != null && (MonsterHeadBadgeHost.HintsCollapsed || MonsterHeadBadgeHost.BadgesCovered());
                if (covered != _covered)
                {
                    _covered = covered;
                    _nextTick = 0;
                }
                // Not only the rounds move it. It also jumps when a player falls or an event says so,
                // and some events and missions turn it back.
                if (_room is RoomInfo room && room.GameProgress != _progress) _nextTick = 0;
                if (!_guard.Ready) return;
                if (now >= _nextTick)
                {
                    _nextTick = now + 0.25;
                    RefreshForecast(now);
                }
                if (_room == null) return;
                PresentBar();
                PresentMarks(now);
                if (_shown) PanelTip.Tick();
            }
            catch (Exception ex)
            {
                HideAll();
                _guard.Report(ex);
            }
        }

        private void HideAll()
        {
            _shown = false;
            _bar?.Hide();
            foreach (SpawnTileMark mark in _marks) mark.Hide();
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
            _arrivals.Clear();
            _progress = -1;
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
            if (errId != 0 || model?.Monster == null) return;
            var hero = model.Monster.Hero;
            if (hero == null || hero.HeroId <= 0) return;
            int spawnNodeId = hero.NodeId >= 0 ? hero.NodeId : hero.BeBornNodeId;
            if (spawnNodeId < 0) return;

            double now = ThinkingClock.RealSeconds();
            // Here it is, so nobody has to be told any more.
            if (_arrivals.Land(spawnNodeId, HasBegun, now)) _nextTick = 0;
            if (_capture == null || hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster) return;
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

        private void RefreshForecast(double now)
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

            if (!Loaded && _farther <= 0)
            {
                _shown = false;
                _progress = room.GameProgress;
                ClearMarks();
                return;
            }

            var ui = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            var fight = logic.fight?.battleFightData;
            bool inCombat = (fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(ui) != null;

            if (enteringRoom) _covered = MonsterHeadBadgeHost.HintsCollapsed || MonsterHeadBadgeHost.BadgesCovered();
            _progress = room.GameProgress;
            _shown = !inCombat && !_covered;

            var landMgr = SimpleSingletonProvider<LandManager>.hasInstance ? SimpleSingletonProvider<LandManager>.inst : null;
            var nodeDict = landMgr != null ? landMgr.NodeDict : null;
            if (nodeDict == null || nodeDict.Count == 0)
            {
                _shown = false;
                ClearMarks();
                _statusSummary = _enabled ? "等待地图格点加载" : "已停用。点击上方开关或顶部提示条上的眼睛可以启用。";
                return;
            }

            var validNodeIds = new HashSet<int>();
            foreach (var kv in nodeDict)
                if (kv.Value != null) validNodeIds.Add(kv.Key);

            int progressLimit;
            var elected = new List<EventSpawnSpec>();
            List<EventSpawnSpec> specs = CollectScheduledEvents(room, elected, out progressLimit);
            int curProgress = room.GameProgress;
            int maxProgress = logic.battle != null ? logic.battle.CurMaxGameProgress : curProgress;
            string sceneName = room.SceneConfig != null ? (room.SceneConfig.AssetName ?? "") : "";
            int mapId = room.MapId;

            List<UpcomingEventSpawnPlan> Within(int steps) => EventMonsterSpawnMath.BuildUpcomingPlans(
                curProgress,
                maxProgress,
                progressLimit,
                steps,
                specs,
                validNodeIds,
                eventId => EventMonsterSpawnCatalog.LookupWithFallback(mapId, eventId, _memory.Lookup(mapId, sceneName, eventId), validNodeIds),
                ResolveMonsterName,
                IsKnownMonsterId,
                _triggeredEventProgress);

            if (_enabled || _showBar)
            {
                // The vote is held in the first scene of the map, and the boss waits in the next one.
                _awaitsVote = room.MapIndex == 0 && EventMonsterSpawnMath.AwaitsElectedBoss(elected, specs, _triggeredEventProgress);
                List<UpcomingEventSpawnPlan> plans = Within(EventMonsterSpawnMath.DefaultLookaheadRounds);
                BuildStatusSummary(curProgress, plans);
                _waves = SpawnNotice.Waves(plans);
                List<SpawnTile> tiles = SpawnNotice.Tiles(plans);
                _arrivals.Follow(tiles, HasBegun, now);
                if (_enabled) UpdateMarks(tiles, nodeDict);
                else ClearMarks();
            }
            else
            {
                _awaitsVote = false;
                if (_waves.Count > 0) _waves = new List<SpawnWave>();
                ClearMarks();
                _statusSummary = "已停用。点击上方开关或顶部提示条上的眼睛可以启用。";
            }

            _ahead = _farther > 0 ? SpawnNotice.Waves(Within(_farther)) : null;
            _limit = progressLimit;
        }

        private bool HasBegun(SpawnTile tile) => _triggeredEventProgress.ContainsKey(tile.EventId) || _progress >= tile.Progress;

        // elected: receives the events that wait for the result of a vote.
        private List<EventSpawnSpec> CollectScheduledEvents(RoomInfo room, List<EventSpawnSpec> elected, out int progressLimit)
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
                        else if (EventMonsterSpawnMath.IsLikelyMonsterUnitId(trig))
                        {
                            EventSpawnSpec spec = BuildEventSpec(cfg, 0, false);
                            if (EventMonsterSpawnMath.IsElectedBossEvent(cfg.Triggerparams, spec, progressLimit)) elected.Add(spec);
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
                AfterEventId = cfg.Triggerparams != null && cfg.Triggerparams.Count >= 2 && cfg.Triggerparams[0] >= 30000 ? cfg.Triggerparams[0] : 0,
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
            sb.Append(_enabled ? "状态：已启用" : "状态：已停用");
            sb.Append(" · 当前进度 ").Append(curProgress).Append(" · 内置 ")
              .Append(EventMonsterSpawnCatalog.BuiltInEventCount).Append(" 组落点记录 / 本机记录 ")
              .Append(_memory.BucketCount).Append(" 组\n");
            if (plans.Count == 0)
            {
                sb.Append(SpawnNotice.Nothing(_awaitsVote)).Append('。');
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

        // The nearest wave comes first, so it is also the first one to get its place.
        private void UpdateMarks(List<SpawnTile> tiles, Dictionary<int, UnitLand> nodeDict)
        {
            int count = 0;
            foreach (SpawnTile tile in _arrivals.Tiles) count = UpdateMark(count, tile, nodeDict);
            foreach (SpawnTile tile in tiles) count = UpdateMark(count, tile, nodeDict);
            // Retire excess marks when a wave shrinks, even if the next wave is nonempty.
            ClearMarks(count);
        }

        private int UpdateMark(int count, SpawnTile tile, Dictionary<int, UnitLand> nodeDict)
        {
            if (!nodeDict.TryGetValue(tile.NodeId, out UnitLand land) || land == null) return count;
            // Whoever is still there keeps the mark it had, so that nothing blinks.
            int at = _marks.FindIndex(count, mark => mark.Tile.NodeId == tile.NodeId);
            SpawnTileMark found = at >= 0 ? _marks[at] : new SpawnTileMark(Say);
            // A tile is a flat block: its upper side is above its origin.
            float size = land.transform.localScale.y;
            found.At = land.transform.position + Vector3.up * (1.85f * size);
            found.Radius = 7.1f * size;
            if (at < 0) found.Taken = IsTaken(found.At);
            found.Tell(tile, _look);
            if (at >= 0) _marks.RemoveAt(at);
            _marks.Insert(count, found);
            return count + 1;
        }

        private Func<PanelBox, bool> _free;
        private readonly List<PanelBox> _reserved = new List<PanelBox>();

        // Neither over a part of the interface nor over what has been placed before.
        private bool IsFree(PanelBox box)
        {
            if (box.X < 0f || box.Y < 0f || box.Right > GRoot.inst.width || box.Bottom > GRoot.inst.height ||
                MonsterHeadBadgeHost.IntersectsHud(box.X, box.Y, box.W, box.H)) return false;
            foreach (PanelBox other in _reserved)
                if (box.Meets(other)) return false;
            return true;
        }

        private void PresentMarks(double now)
        {
            if (!_shown || !_boardGuard.Ready || _marks.Count == 0 || GRoot.inst == null || GRoot.inst.isDisposed)
            {
                foreach (SpawnTileMark mark in _marks) mark.Hide();
                return;
            }
            try
            {
                Camera camera = BattleSceneController.inst != null && BattleSceneController.inst.mainCamera != null
                    ? BattleSceneController.inst.mainCamera
                    : Camera.main;
                if (now >= _nextGlance)
                {
                    _nextGlance = now + .1;
                    foreach (SpawnTileMark mark in _marks) mark.Taken = IsTaken(mark.At);
                }
                // Drawing one takes a while, so there are never many of them in one frame.
                int work = 2;
                foreach (SpawnTileMark mark in _marks) mark.Project(camera, ref work);
                _reserved.Clear();
                if (_bar != null && _bar.Visible) _reserved.Add(_bar.Box);
                _free ??= IsFree;
                foreach (SpawnTileMark mark in _marks)
                {
                    mark.PlaceTag(_free);
                    if (mark.HasTag) _reserved.Add(mark.Tag);
                }
                SpawnTileMark pointed = Pointed(out PanelBox box);
                foreach (SpawnTileMark mark in _marks) mark.Show(now, mark == pointed);
                if (pointed != null) pointed.Rest(box);
            }
            catch (Exception ex)
            {
                ClearMarks();
                _boardGuard.Report(ex);
            }
        }

        // The board takes every click, so the marks only look where the pointer is.
        private SpawnTileMark Pointed(out PanelBox box)
        {
            box = default;
            Stage stage = Stage.inst;
            if (stage == null || GRoot.inst == null) return null;
            if (Stage.touchScreen)
            {
                Vector2 at = stage.touchPosition;
                bool one = stage.touchCount == 1;
                if (one && !_markTouchPressed)
                {
                    _markTouchPressedAt = at;
                    _markTouchDragged = false;
                }
                _markTouchPressed = one;
                _markTouchDragged |= (at - _markTouchPressedAt).magnitude * PlayerPanelRows.Pixel > 6f;
                if (!one || _markTouchDragged) return null;
            }
            else if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return null;
            if (GRoot.inst.touchTarget != null) return null;
            foreach (SpawnTileMark mark in _marks)
                if (mark.Under(out box)) return PanelTip.Free(mark) ? mark : null;
            return null;
        }

        // The bar alone. It does not move with the board.
        internal static void BarOccupied(List<PanelBox> boxes)
        {
            if (_instance != null && _instance._bar != null && _instance._bar.Visible) boxes.Add(_instance._bar.Box);
        }

        // For other plates on the board: where the bar, the figures and their plates are.
        internal static void Occupied(List<PanelBox> boxes)
        {
            if (_instance == null) return;
            if (_instance._bar != null && _instance._bar.Visible) boxes.Add(_instance._bar.Box);
            if (!_instance._shown) return;
            foreach (SpawnTileMark mark in _instance._marks)
            {
                if (!mark.Seen) continue;
                if (!mark.Taken && _instance._look.Figure > 0f) boxes.Add(mark.Figure);
                if (mark.HasTag) boxes.Add(mark.Tag);
            }
        }

        // Somebody stands there, or walks over it right now.
        internal static bool IsTaken(Vector3 at)
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
            var players = SimpleSingletonProvider<GameLogicManager>.inst?.battle?.PlayerDatas;
            if (players == null) return false;
            for (int i = 0; i < players.Count; i++)
            {
                BattlePlayerData player = players[i];
                if (player == null || player.CharacterInst == null || player.CharacterInst.characterAnimator == null ||
                    player.characterType == CharacterType.Monster && player.Property?.HP != null && player.Property.HP.Value <= 0 ||
                    player.CharacterInst.characterAnimator.IsHide()) continue;
                Vector3 to = player.CharacterInst.transform.position - at;
                if (to.x * to.x + to.z * to.z < 100f) return true;
            }
            return false;
        }

        private void PresentBar()
        {
            if (!_shown || !_showBar || !_barGuard.Ready || GRoot.inst == null || GRoot.inst.isDisposed)
            {
                _bar?.Hide();
                return;
            }
            try
            {
                if (_bar == null)
                {
                    _bar = new SpawnBarView { OnEye = () => SetEnabled(!_enabled), OnFace = Visit, OnMoved = SetBarPlace, Say = Say };
                }
                SpawnBarState state = !_enabled ? SpawnBarState.Off : _waves.Count > 0 ? SpawnBarState.Waves : _awaitsVote ? SpawnBarState.Vote : SpawnBarState.Calm;
                var panel = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    ? SimpleSingletonProvider<GameLogicManager>.inst.battle?.battleInfo?.UIObject
                    : null;
                if (panel != null && panel.isDisposed) panel = null;
                // The game folds all of it away as soon as a fight begins, a little before we know of that.
                if (panel != null && Math.Abs(panel.scaleX) < .01f)
                {
                    _bar.Hide();
                    return;
                }
                float left = Math.Max(Right(panel?.btn_VictoryCondition), Right(panel?.btn_RoundCondition));
                _bar.Show(_waves, state, _barPlace, MapButton(panel?.com_MapInfo), left + 10f,
                    _look.Scale * (XingShuMobileUIHelper.IsMobile ? 1.2f : 1f), _uiLocked);
                _bar.StepAside(SomethingOpenOver(_bar.Box));
                _bar.Point();
            }
            catch (Exception ex)
            {
                _bar?.Dispose();
                _barGuard.Report(ex);
            }
        }

        // What the game opens below the rounds, the list of tasks or the card of an event, would lie
        // under the bar.
        private static bool SomethingOpenOver(PanelBox bar)
        {
            PlayerPanelRows.Look();
            GObject tasks = PlayerPanelRows.OpenTasks;
            if (tasks != null && InRoot(tasks).Meets(bar)) return true;
            GRoot root = GRoot.inst;
            if (!root.hasAnyPopup) return false;
            for (int i = root.numChildren - 1; i >= 0; i--)
            {
                GObject part = Opened(root.GetChildAt(i));
                if (part != null && MonsterHeadBadgeHost.OnScreen(part) && InRoot(part).Meets(bar)) return true;
            }
            return false;
        }

        // For panels that make room for these: where they are.
        internal static void OpenedByGame(List<PanelBox> boxes)
        {
            GRoot root = GRoot.inst;
            if (root == null || !root.hasAnyPopup) return;
            for (int i = root.numChildren - 1; i >= 0; i--)
            {
                GObject part = Opened(root.GetChildAt(i));
                if (part != null && MonsterHeadBadgeHost.OnScreen(part)) boxes.Add(InRoot(part));
            }
        }

        // The root does not tell which of its parts are open. In a match the game has these: the card
        // of an event or a monster, what a round brings, and what a hand card or a buff does.
        private static GObject Opened(GObject part) =>
            part is UICom_BuffInfo buffs ? buffs.list_Buff
            : part is UICom_Card || part is UIBattleInfo_Com_RoundAwardTip || part is UIHandCard_Com_CardTip ? part : null;

        private static float Right(GObject part) => MonsterHeadBadgeHost.OnScreen(part) ? InRoot(part).Right : 0f;

        // The button under the rounds that opens the small map, or the small map while it is open.
        private static PanelBox MapButton(UIBattleInfo_Com_MapInfo info)
        {
            if (info == null || info.isDisposed || !MonsterHeadBadgeHost.OnScreen(info.btn_ShowMap)) return default;
            PanelBox box = InRoot(info.btn_ShowMap);
            if (info.showMap?.selectedIndex == 1 && MonsterHeadBadgeHost.OnScreen(info.com_Minimap))
                box.X = Math.Min(box.X, InRoot(info.com_Minimap).X);
            return box;
        }

        private static PanelBox InRoot(GObject part)
        {
            // The local origin is the pivot when that is the anchor.
            Vector2 size = new Vector2(part.width, part.height), corner = part.pivotAsAnchor ? -Vector2.Scale(part.pivot, size) : Vector2.zero;
            Vector2 from = part.TransformPoint(corner, GRoot.inst), to = part.TransformPoint(corner + size, GRoot.inst);
            return new PanelBox(from.x, from.y, to.x - from.x, to.y - from.y);
        }

        // Shows where it comes down. With several places every click goes to the next one.
        private void Visit(SpawnWave wave, SpawnFace face)
        {
            List<int> nodes = face.Nodes;
            if (nodes.Count == 0 || !SimpleSingletonProvider<CameraManager>.hasInstance || !SimpleSingletonProvider<LandManager>.hasInstance) return;
            string visited = wave.EventId + " " + face.MonsterId;
            _visits = visited == _visited ? _visits + 1 : 0;
            _visited = visited;
            var lands = SimpleSingletonProvider<LandManager>.inst?.NodeDict;
            if (lands == null || !lands.TryGetValue(nodes[_visits % nodes.Count], out UnitLand land) || land == null) return;
            MapCameraGUI.JumpToFreeCameraTarget(SimpleSingletonProvider<CameraManager>.inst, land.transform.position);
        }

        private static string Say(SpawnTile tile)
        {
            string text = SpawnNotice.About(tile);
            foreach (SpawnFace face in tile.Faces)
            {
                string skill = SkillOf(face.MonsterId);
                if (skill != null) text += "\n" + (tile.Faces.Count > 1 ? PanelTip.Plain(face.Name) + " " : "") + skill;
            }
            return PanelTip.Compose(PanelTip.Plain(tile.Caption), SpawnInk.Of(tile.Turns),
                PanelTip.Plain(SpawnNotice.Cause(tile.Turns, tile.Progress, tile.Event)), text, tile.Turns > 0 ? SpawnNotice.Hurry : null);
        }

        private string Say(SpawnBarZone zone)
        {
            if (zone.Wave < 0)
            {
                return PanelTip.Compose(_enabled ? "停用刷怪预警" : "启用刷怪预警", PanelInk.Text,
                    _uiLocked ? "位置已锁定" : "按住提示条可以拖动", "预告近 2 轮由地图事件出现的怪物，并在棋盘上标出固定的落点。");
            }
            if (zone.Wave >= _waves.Count) return null;
            SpawnWave wave = _waves[zone.Wave];
            string cause = PanelTip.Plain(SpawnNotice.Cause(wave.Turns, wave.Progress, wave.Event));
            if (zone.Face < 0 || zone.Face >= wave.Faces.Count)
                return PanelTip.Compose(PanelTip.Plain(wave.Event), SpawnInk.Of(wave.Turns), cause, PanelTip.Plain(SpawnNotice.About(wave, null)), SpawnNotice.Hurry);
            SpawnFace face = wave.Faces[zone.Face];
            string skill = SkillOf(face.MonsterId);
            return PanelTip.Compose(PanelTip.Plain(face.Caption), SpawnInk.Of(wave.Turns), cause,
                SpawnNotice.About(wave, face) + (skill == null ? "" : "\n" + skill), SpawnNotice.Hurry);
        }

        private static string SkillOf(int monsterId)
        {
            try
            {
                return MonsterBadgeView.Skill(CharacterHandle.GetBattleActiveSkillId(monsterId, CharacterType.Monster));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void ClearMarks(int keep = 0)
        {
            for (int i = _marks.Count - 1; i >= keep; i--)
            {
                SpawnTileMark mark = _marks[i];
                _marks.RemoveAt(i);
                mark.Dispose();
            }
        }

        private void ClearSession(string reason)
        {
            CommitActiveCapture();
            ClearMarks();
            _bar?.Dispose();
            _bar = null;
            _shown = false;
            _markTouchPressed = false;
            _markTouchDragged = false;
            SpawnFigures.Forget();
            if (!PlayerPanelRows.InMatch)
            {
                BadgeRuler.Forget();
                PlayerHeadFigure.Forget();
            }
            _room = null;
            _progress = -1;
            _waves = new List<SpawnWave>();
            _ahead = null;
            _farther = 0;
            _limit = 0;
            _awaitsVote = false;
            _visited = "";
            _arrivals.Clear();
            _extraDelayEvents.Clear();
            _triggeredEventProgress.Clear();
            _statusSummary = reason;
        }

        private void OnDisable()
        {
            ClearSession("刷怪预警已停用");
            RestoreRpcHooks();
        }

        private void OnDestroy()
        {
            ClearSession("刷怪预警已停用");
            RestoreRpcHooks();
            if (_instance == this) _instance = null;
        }
    }
}
