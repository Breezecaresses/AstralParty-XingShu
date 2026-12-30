using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Net;
using FairyGUI;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Standalone official module <c>room-record-helper</c> (房间记录助手):
    /// 1) Persists room creation &amp; lobby preferences across restarts and pre-hydrates r232
    ///    <c>RoomController.roomDefaultSetting</c> via cached reflection for zero-flicker restore.
    /// 2) One-click Quick Create presets (mode, map, difficulty, password, think time, speed,
    ///    skip story, no-bot) rendered with PR #13 <see cref="ComicChrome"/> on RoomListPanel
    ///    and manageable in the F1 Function Center.
    /// 3) Optional smart helpers (difficulty, think time, skip story, password) that never
    ///    clobber manual edits/clears in the current visit.
    /// 4) Built-in No-Bot Start toggle (<c>缺人不补人机直接开局</c>): zero-Harmony subclass of
    ///    <see cref="StartGameC2SRPC"/> + native <see cref="UIRoomSetting_Com_SetItem"/> row
    ///    mounted directly on <c>RoomWaitPanel.UIObject.com_SetRoom</c> for custom room masters.
    /// </summary>
    internal sealed class RoomRecordRuntime : MonoBehaviour
    {
        private sealed class XingShuStartGameC2SRPC : StartGameC2SRPC
        {
            private readonly RoomRecordRuntime _owner;

            internal XingShuStartGameC2SRPC(RoomRecordRuntime owner)
            {
                _owner = owner;
            }

            public override RPCAsyncResult StartGameC2SCall(StartGameC2S req)
            {
                try
                {
                    if (req != null && _owner != null)
                    {
                        bool isMatchRoom = false;
                        if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                        {
                            RoomInfo cur = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
                            if (cur != null) isMatchRoom = cur.IsMatchRoom;
                        }
                        if (RoomRecordPolicy.ShouldOverrideStartGameIsAddBot(
                            _owner._enabled,
                            _owner._noBotEnabled,
                            isMatchRoom,
                            NativeRoomController.SuppressNoBotOverride))
                        {
                            req.IsAddBot = false;
                        }
                    }
                }
                catch { }
                return base.StartGameC2SCall(req);
            }
        }

        private const string NoBotRowName = "XingShuNoBotRow";
        // What becomes of the seats nobody has taken. The label of the row has room for four characters.
        private static readonly string[] NoBotChoices = { "开局补人机", "不补，直接开" };
        private const string QuickBarName = "XingShuRoomQuickBar";
        private const float PollIntervalSeconds = 0.20f;
        private const float RpcGuardIntervalSeconds = 1.0f;

        private static RoomRecordRuntime _instance;

        // Cached reflection for UICom_RoomSetting (compatible with both old ref and r232)
        private const BindingFlags AnyInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo FieldRoomSettingDifficultyIndex = typeof(UICom_RoomSetting).GetField("DifficultyIndex", AnyInst);
        private static readonly FieldInfo FieldRoomSettingMaps = typeof(UICom_RoomSetting).GetField("Maps", AnyInst);
        private static readonly FieldInfo FieldRoomSettingPopup = typeof(UICom_RoomSetting).GetField("_roomSetting_ComboBox_popup", AnyInst);
        private static readonly FieldInfo FieldRoomSettingMapItem = typeof(UICom_RoomSetting).GetField("_setItem_Map", AnyInst);
        private static readonly FieldInfo FieldRoomSettingThinkItem = typeof(UICom_RoomSetting).GetField("_setItem_ThinkTime", AnyInst);
        private static readonly FieldInfo FieldRoomSettingUpgradeItem = typeof(UICom_RoomSetting).GetField("_setItem_Upgrade", AnyInst);
        private static readonly FieldInfo FieldRoomSettingSpeedItem = typeof(UICom_RoomSetting).GetField("_setItem_GameSpeed", AnyInst);
        private static readonly FieldInfo FieldRoomSettingLabelItem = typeof(UICom_RoomSetting).GetField("_setItem_RoomLabel", AnyInst);
        private static readonly MethodInfo MethodRefreshDifficulty2 = typeof(UICom_RoomSetting).GetMethod("RefreshDifficulty", AnyInst, null, new[] { typeof(int), typeof(bool) }, null);
        private static readonly MethodInfo MethodRefreshDifficulty1 = typeof(UICom_RoomSetting).GetMethod("RefreshDifficulty", AnyInst, null, new[] { typeof(int) }, null);
        private static readonly MethodInfo MethodThinkTimeChange = typeof(UICom_RoomSetting).GetMethod("ThinkTimeChange", AnyInst);
        private static readonly MethodInfo MethodUpgradeChange = typeof(UICom_RoomSetting).GetMethod("UpgradeChange", AnyInst);
        private static readonly MethodInfo MethodGameSpeedChange = typeof(UICom_RoomSetting).GetMethod("GameSpeedChange", AnyInst);
        private static readonly MethodInfo MethodRoomLabelChange = typeof(UICom_RoomSetting).GetMethod("RoomLabelChange", AnyInst);
        private static readonly MethodInfo MethodMapInfoChange = typeof(UICom_RoomSetting).GetMethod("MapInfoChange", AnyInst);
        private static readonly MethodInfo MethodRefreshSetStory = typeof(UICom_RoomSetting).GetMethod("RefreshSetItem_SetStory", AnyInst);
        private static readonly MethodInfo MethodModifyRoomSetting = typeof(UICom_RoomSetting).GetMethod("ModifyRoomSetting", AnyInst);
        private static readonly MethodInfo MethodShowSettingPopup = typeof(UICom_RoomSetting).GetMethod("ShowRoomSetting_ComboBox_popup", AnyInst, null,
            new[] { typeof(GGraph), typeof(int), typeof(List<string>), typeof(Action<UIRoomSetting_Button_Info, int>) }, null);
        private static readonly MethodInfo MethodSwitchGameMode = typeof(RoomListPanel).GetMethod("SwitchGameMode", AnyInst);
        // IsVailDifficulty moved from MatchLogic (old ref) to RoomLogic (r232) — resolve via reflection for dual-version safety.
        private static readonly MethodInfo MethodRoomIsVailDifficulty = typeof(RoomLogic).GetMethod("IsVailDifficulty", AnyInst, null, new[] { typeof(int) }, null);
        private static readonly MethodInfo MethodMatchIsVailDifficulty = typeof(MatchLogic).GetMethod("IsVailDifficulty", AnyInst, null, new[] { typeof(int) }, null);

        // Cached reflection for r232 RoomController.roomDefaultSetting (absent in old compile ref)
        private static readonly FieldInfo FieldRoomDefaultSetting = typeof(RoomController).GetField("roomDefaultSetting", AnyInst);
        private static bool _defaultSettingMethodsProbed;
        private static MethodInfo _mdsUpdateRoomMapId;
        private static MethodInfo _mdsUpdateRoomPassword;
        private static MethodInfo _mdsUpdateRoomThinkTimeIndex;
        private static MethodInfo _mdsUpdateRoomGameSpeedIndex;
        private static MethodInfo _mdsUpdateRoomLabelIndex;
        private static MethodInfo _mdsUpdateRoomUpgradeIndex;
        private static MethodInfo _mdsUpdateRoomDifficulty;
        private static MethodInfo _mdsUpdateMatchDifficulty;

        // Config state
        private bool _enabled = XingShuConfigKeys.RoomRecordEnabledDefault;
        private bool _rememberMode = XingShuConfigKeys.RoomRecordRememberModeDefault;
        private bool _showQuickBar = XingShuConfigKeys.RoomRecordShowQuickBarDefault;
        private bool _noBotEnabled = XingShuConfigKeys.RoomRecordNoBotDefault;
        private RoomDifficultyStrategy _difficultyStrategy = (RoomDifficultyStrategy)XingShuConfigKeys.RoomRecordDifficultyStrategyDefault;
        private RoomThinkTimeStrategy _thinkTimeStrategy = (RoomThinkTimeStrategy)XingShuConfigKeys.RoomRecordThinkTimeStrategyDefault;
        private RoomSkipStoryStrategy _skipStoryStrategy = (RoomSkipStoryStrategy)XingShuConfigKeys.RoomRecordSkipStoryStrategyDefault;
        private RoomPasswordStrategy _passwordStrategy = (RoomPasswordStrategy)XingShuConfigKeys.RoomRecordPasswordStrategyDefault;
        private string _fixedPassword = XingShuConfigKeys.RoomRecordFixedPasswordDefault;
        private int _lastRoomListMode = XingShuConfigKeys.RoomRecordLastModeDefault;
        private int _activePresetIndex = XingShuConfigKeys.RoomRecordActivePresetDefault;
        private int _lastMatchDifficulty = XingShuConfigKeys.RoomRecordMatchDifficultyDefault;

        private readonly List<RoomQuickPreset> _presets = new List<RoomQuickPreset>();
        private readonly Dictionary<int, RoomModeMemory> _modeMemories = new Dictionary<int, RoomModeMemory>();
        private RoomQuickPreset _lastCreated;
        private int _stateRevision;

        // Runtime hooks & UI handles
        private StartGameC2SRPC _originalStartRpc;
        private XingShuStartGameC2SRPC _wrappedStartRpc;
        private RPCMsgManager _hookedRpcMgr;
        private bool _defaultSettingHydrated;
        private bool _signalsBound;

        // RoomList / CreateRoom tracking
        private RoomListPanel _attachedRoomList;
        private UICom_CreateRoom _attachedCreateRoom;
        private UICom_RoomSetting _attachedCreateSetting;
        private GList _attachedCreatePopupList;
        private bool _restoredListModeThisOpen;
        private string _createVisitKey = "";
        private bool _passwordEditedThisVisit;
        private bool _suppressPasswordEditFlag;
        private EventCallback0 _onTabChangedCb;
        private EventCallback0 _onListModeChangedCb;
        private EventCallback1 _onCreateClickCaptureCb;
        private EventCallback0 _onPasswordChangedCb;
        private EventCallback1 _onCreatePopupClickCb;

        // RoomWait tracking
        private RoomWaitPanel _attachedWaitPanel;
        private UICom_RoomSetting _attachedWaitSetting;
        private GList _attachedWaitPopupList;
        private UIRoomSetting_Com_SetItem _noBotRow;
        private long _waitRoomId;
        private int _waitLastMapId;
        private EventCallback1 _onWaitPopupClickCb;

        // MatchPanel tracking
        private string _matchVisitKey = "";

        // Comic Quick-Create Bar on RoomListPanel
        private GComponent _quickBar;
        private PanelCanvas _quickBarPlate;
        private GComponent _quickCreateBtn;
        private PanelCanvas _quickCreatePlate;
        private GTextField _quickCreateLabel;
        private GComponent _quickCycleBtn;
        private PanelCanvas _quickCyclePlate;
        private GTextField _quickCycleLabel;
        private GComponent _quickSaveBtn;
        private PanelCanvas _quickSavePlate;
        private GTextField _quickSaveLabel;
        private GComponent _quickNoBotBtn;
        private PanelCanvas _quickNoBotPlate;
        private GTextField _quickNoBotLabel;
        private string _lastQuickBarKey = "";

        private float _nextPollAt;
        private float _nextRpcGuardAt;
        private bool _workQueued;
        private string _statusMessage = "就绪 · 打开房间列表或创建房间即可自动记录与一键建房";

        internal static RoomRecordRuntime Instance => _instance;
        internal static bool IsEnabled => _instance != null ? _instance._enabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordEnabled, XingShuConfigKeys.RoomRecordEnabledDefault);
        internal static bool RememberMode => _instance != null ? _instance._rememberMode
            : XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordRememberMode, XingShuConfigKeys.RoomRecordRememberModeDefault);
        internal static bool ShowQuickBar => _instance != null ? _instance._showQuickBar
            : XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordShowQuickBar, XingShuConfigKeys.RoomRecordShowQuickBarDefault);
        internal static bool NoBotEnabled => _instance != null ? _instance._noBotEnabled
            : XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordNoBot, XingShuConfigKeys.RoomRecordNoBotDefault);
        internal static RoomDifficultyStrategy DifficultyStrategy => _instance != null ? _instance._difficultyStrategy
            : (RoomDifficultyStrategy)XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordDifficultyStrategy, XingShuConfigKeys.RoomRecordDifficultyStrategyDefault);
        internal static RoomThinkTimeStrategy ThinkTimeStrategy => _instance != null ? _instance._thinkTimeStrategy
            : (RoomThinkTimeStrategy)XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordThinkTimeStrategy, XingShuConfigKeys.RoomRecordThinkTimeStrategyDefault);
        internal static RoomSkipStoryStrategy SkipStoryStrategy => _instance != null ? _instance._skipStoryStrategy
            : (RoomSkipStoryStrategy)XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordSkipStoryStrategy, XingShuConfigKeys.RoomRecordSkipStoryStrategyDefault);
        internal static RoomPasswordStrategy PasswordStrategy => _instance != null ? _instance._passwordStrategy
            : (RoomPasswordStrategy)XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordPasswordStrategy, XingShuConfigKeys.RoomRecordPasswordStrategyDefault);
        internal static string FixedPassword => _instance != null ? _instance._fixedPassword
            : XingShuConfigService.GetString(XingShuConfigKeys.RoomRecordFixedPassword, XingShuConfigKeys.RoomRecordFixedPasswordDefault);
        internal static int ActivePresetIndex => _instance != null ? _instance._activePresetIndex : 0;
        internal static int StateRevision => _instance != null ? _instance._stateRevision : 0;
        internal static string StatusMessage => _instance != null ? _instance._statusMessage : "房间记录助手未启用";

        internal static void Install(GameObject host)
        {
            if (!LauncherModules.CanLoad(nameof(RoomRecordRuntime))) return;
            if (host == null || _instance != null) return;
            _instance = host.GetComponent<RoomRecordRuntime>() ?? host.AddComponent<RoomRecordRuntime>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            LoadConfig();
            _onTabChangedCb = OnRoomListTabChanged;
            _onListModeChangedCb = OnRoomListModeChanged;
            _onCreateClickCaptureCb = OnCreateRoomButtonCapture;
            _onPasswordChangedCb = OnPasswordFieldChanged;
            _onCreatePopupClickCb = OnCreatePopupItemClick;
            _onWaitPopupClickCb = OnWaitPopupItemClick;

            try
            {
                AssistBall.RegisterAction(
                    "room_record_nobot",
                    "缺人不补人机",
                    () => SetNoBotEnabled(!NoBotEnabled, showToast: true),
                    68,
                    "切换自定义房间缺人时是否不补人机直接开局",
                    "房",
                    () => IsEnabled && NoBotEnabled);
            }
            catch { }
        }

        private void OnEnable()
        {
            EnsureNoBotRpcHook();
            TryBindSignals();
            _nextPollAt = 0f;
        }

        private void OnDisable()
        {
            UnbindSignals();
            DetachRoomListPanel();
            DetachWaitPanel();
            RestoreNoBotRpcHook();
        }

        private void OnDestroy()
        {
            UnbindSignals();
            DetachRoomListPanel();
            DetachWaitPanel();
            RestoreNoBotRpcHook();
            if (_instance == this) _instance = null;
        }

        private void LoadConfig()
        {
            _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordEnabled, XingShuConfigKeys.RoomRecordEnabledDefault);
            _rememberMode = XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordRememberMode, XingShuConfigKeys.RoomRecordRememberModeDefault);
            _showQuickBar = XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordShowQuickBar, XingShuConfigKeys.RoomRecordShowQuickBarDefault);
            _noBotEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.RoomRecordNoBot, XingShuConfigKeys.RoomRecordNoBotDefault);
            _difficultyStrategy = ClampStrategy(XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordDifficultyStrategy, XingShuConfigKeys.RoomRecordDifficultyStrategyDefault), RoomDifficultyStrategy.Remember);
            _thinkTimeStrategy = ClampStrategy(XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordThinkTimeStrategy, XingShuConfigKeys.RoomRecordThinkTimeStrategyDefault), RoomThinkTimeStrategy.Remember);
            _skipStoryStrategy = ClampStrategy(XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordSkipStoryStrategy, XingShuConfigKeys.RoomRecordSkipStoryStrategyDefault), RoomSkipStoryStrategy.AutoSkip);
            _passwordStrategy = ClampStrategy(XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordPasswordStrategy, XingShuConfigKeys.RoomRecordPasswordStrategyDefault), RoomPasswordStrategy.Remember);
            _fixedPassword = RoomRecordPolicy.SanitizePassword(XingShuConfigService.GetString(XingShuConfigKeys.RoomRecordFixedPassword, XingShuConfigKeys.RoomRecordFixedPasswordDefault));
            _lastRoomListMode = XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordLastMode, XingShuConfigKeys.RoomRecordLastModeDefault);
            _activePresetIndex = XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordActivePreset, XingShuConfigKeys.RoomRecordActivePresetDefault);
            _lastMatchDifficulty = XingShuConfigService.GetInt(XingShuConfigKeys.RoomRecordMatchDifficulty, XingShuConfigKeys.RoomRecordMatchDifficultyDefault);

            _presets.Clear();
            _presets.AddRange(RoomRecordPolicy.DeserializePresets(XingShuConfigService.GetString(XingShuConfigKeys.RoomRecordPresets, "")));
            _modeMemories.Clear();
            foreach (var kv in RoomRecordPolicy.DeserializeModeMemories(XingShuConfigService.GetString(XingShuConfigKeys.RoomRecordModeMemory, "")))
            {
                _modeMemories[kv.Key] = kv.Value;
            }
            _lastCreated = RoomRecordPolicy.DeserializePreset(XingShuConfigService.GetString(XingShuConfigKeys.RoomRecordLastCreate, ""));
            ClampActivePresetIndex();
            _stateRevision++;
        }

        private static T ClampStrategy<T>(int raw, T fallback) where T : struct
        {
            if (raw < 0 || raw > 2) return fallback;
            return (T)(object)raw;
        }

        private void SavePresetsAndMemories()
        {
            XingShuConfigService.SetString(XingShuConfigKeys.RoomRecordPresets, RoomRecordPolicy.SerializePresets(_presets));
            XingShuConfigService.SetString(XingShuConfigKeys.RoomRecordModeMemory, RoomRecordPolicy.SerializeModeMemories(_modeMemories));
            XingShuConfigService.SetString(XingShuConfigKeys.RoomRecordLastCreate, _lastCreated != null ? RoomRecordPolicy.SerializePreset(_lastCreated) : "");
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordActivePreset, _activePresetIndex);
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordLastMode, _lastRoomListMode);
            XingShuConfigService.Save();
            _stateRevision++;
            _lastQuickBarKey = "";
        }

        private void ClampActivePresetIndex()
        {
            if (_presets.Count == 0)
            {
                _activePresetIndex = 0;
            }
            else if (_activePresetIndex < 0 || _activePresetIndex >= _presets.Count)
            {
                _activePresetIndex = 0;
            }
        }

        // ============================================================
        // Public Static Controls (F1 Settings View + AssistBall)
        // ============================================================

        internal static void SetEnabled(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.RoomRecordEnabled, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._enabled = value;
            _instance._stateRevision++;
            _instance._lastQuickBarKey = "";
            if (!value)
            {
                _instance.DisposeQuickBar();
                _instance.DisposeNoBotRow();
                _instance.RestoreNoBotRpcHook();
            }
            else
            {
                _instance.EnsureNoBotRpcHook();
                _instance._nextPollAt = 0f;
            }
        }

        internal static void SetRememberMode(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.RoomRecordRememberMode, value);
            XingShuConfigService.Save();
            if (_instance != null) { _instance._rememberMode = value; _instance._stateRevision++; }
        }

        internal static void SetShowQuickBar(bool value)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.RoomRecordShowQuickBar, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._showQuickBar = value;
            _instance._stateRevision++;
            if (!value) _instance.DisposeQuickBar();
            else _instance._lastQuickBarKey = "";
        }

        internal static void SetNoBotEnabled(bool value, bool showToast = false)
        {
            XingShuConfigService.SetBool(XingShuConfigKeys.RoomRecordNoBot, value);
            XingShuConfigService.Save();
            if (_instance == null) return;
            _instance._noBotEnabled = value;
            _instance._stateRevision++;
            _instance._lastQuickBarKey = "";
            _instance.EnsureNoBotRpcHook();
            _instance.RefreshNoBotRowVisual();
            if (showToast)
            {
                ShowToast(value ? "空位不补人机，人不满也能直接开局" : "开局时，空位会补上人机");
            }
        }

        internal static void SetDifficultyStrategy(RoomDifficultyStrategy strategy)
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordDifficultyStrategy, (int)strategy);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._difficultyStrategy = strategy;
                _instance._createVisitKey = "";
                _instance._matchVisitKey = "";
                _instance._stateRevision++;
                _instance.QueueWork();
            }
        }

        internal static void SetThinkTimeStrategy(RoomThinkTimeStrategy strategy)
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordThinkTimeStrategy, (int)strategy);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._thinkTimeStrategy = strategy;
                _instance._createVisitKey = "";
                _instance._stateRevision++;
                _instance.QueueWork();
            }
        }

        internal static void SetSkipStoryStrategy(RoomSkipStoryStrategy strategy)
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordSkipStoryStrategy, (int)strategy);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._skipStoryStrategy = strategy;
                _instance._createVisitKey = "";
                _instance._stateRevision++;
                _instance.QueueWork();
            }
        }

        internal static void SetPasswordStrategy(RoomPasswordStrategy strategy)
        {
            XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordPasswordStrategy, (int)strategy);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._passwordStrategy = strategy;
                _instance._passwordEditedThisVisit = false;
                _instance._createVisitKey = "";
                _instance._stateRevision++;
                _instance.QueueWork();
            }
        }

        internal static bool SetFixedPassword(string raw, out string message)
        {
            string trimmed = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                XingShuConfigService.SetString(XingShuConfigKeys.RoomRecordFixedPassword, "");
                XingShuConfigService.Save();
                if (_instance != null)
                {
                    _instance._fixedPassword = "";
                    _instance._stateRevision++;
                    _instance._lastQuickBarKey = "";
                }
                message = "已清空固定房间密码";
                return true;
            }
            if (!RoomRecordPolicy.IsValidPassword(trimmed))
            {
                message = "密码仅支持 1–6 位纯数字（可包含前导 0）";
                return false;
            }
            XingShuConfigService.SetString(XingShuConfigKeys.RoomRecordFixedPassword, trimmed);
            XingShuConfigService.Save();
            if (_instance != null)
            {
                _instance._fixedPassword = trimmed;
                _instance._passwordEditedThisVisit = false;
                _instance._stateRevision++;
                _instance._lastQuickBarKey = "";
                if (_instance._passwordStrategy == RoomPasswordStrategy.Fixed) _instance.QueueWork();
            }
            message = "固定密码已保存：" + trimmed;
            return true;
        }

        internal static List<RoomQuickPreset> GetPresetsSnapshot()
        {
            var copy = new List<RoomQuickPreset>();
            if (_instance == null) return copy;
            for (int i = 0; i < _instance._presets.Count; i++)
            {
                copy.Add(_instance._presets[i].Clone());
            }
            return copy;
        }

        internal static RoomQuickPreset GetLastCreatedSnapshot()
        {
            return _instance?._lastCreated?.Clone();
        }

        internal static void SelectActivePreset(int index)
        {
            if (_instance == null || index < 0 || index >= _instance._presets.Count) return;
            _instance._activePresetIndex = index;
            _instance.SavePresetsAndMemories();
        }

        internal static void DeletePreset(int index)
        {
            if (_instance == null || index < 0 || index >= _instance._presets.Count) return;
            _instance._presets.RemoveAt(index);
            _instance.ClampActivePresetIndex();
            _instance.SavePresetsAndMemories();
            ShowToast("已删除该快捷建房预设");
        }

        internal static void ClearAllPresets()
        {
            if (_instance == null) return;
            _instance._presets.Clear();
            _instance._activePresetIndex = 0;
            _instance.SavePresetsAndMemories();
            ShowToast("已清空全部快捷建房预设");
        }

        internal static bool SaveCurrentAsPreset(string customName = null)
        {
            if (_instance == null) return false;
            RoomQuickPreset captured = _instance.TryCaptureCurrentFormOrRoom(customName);
            if (captured == null)
            {
                ShowToast("请先打开「创建房间」页面或进入自定义等待房后再保存预设");
                return false;
            }
            RoomRecordPolicy.UpsertPreset(_instance._presets, captured);
            _instance._activePresetIndex = 0;
            _instance.SavePresetsAndMemories();
            _instance._statusMessage = "已保存快捷预设：" + FormatPresetDisplay(captured);
            ShowToast("已保存快捷建房预设：" + FormatPresetShort(captured));
            return true;
        }

        internal static bool QuickCreateFromPreset(RoomQuickPreset preset)
        {
            if (_instance == null || preset == null)
            {
                ShowToast("暂无可用的快捷建房预设，请先建房或保存预设");
                return false;
            }
            return _instance.ExecuteQuickCreate(preset);
        }

        internal static void ResetDefaults()
        {
            SetEnabled(XingShuConfigKeys.RoomRecordEnabledDefault);
            SetRememberMode(XingShuConfigKeys.RoomRecordRememberModeDefault);
            SetShowQuickBar(XingShuConfigKeys.RoomRecordShowQuickBarDefault);
            SetNoBotEnabled(XingShuConfigKeys.RoomRecordNoBotDefault);
            SetDifficultyStrategy((RoomDifficultyStrategy)XingShuConfigKeys.RoomRecordDifficultyStrategyDefault);
            SetThinkTimeStrategy((RoomThinkTimeStrategy)XingShuConfigKeys.RoomRecordThinkTimeStrategyDefault);
            SetSkipStoryStrategy((RoomSkipStoryStrategy)XingShuConfigKeys.RoomRecordSkipStoryStrategyDefault);
            SetPasswordStrategy((RoomPasswordStrategy)XingShuConfigKeys.RoomRecordPasswordStrategyDefault);
            SetFixedPassword("", out _);
            ShowToast("房间记录助手设置已恢复默认");
        }

        // ============================================================
        // Main Update Loop & Signal Lifecycle
        // ============================================================

        private void Update()
        {
            if (!_enabled) return;

            float now = Time.unscaledTime;
            if (now >= _nextRpcGuardAt)
            {
                _nextRpcGuardAt = now + RpcGuardIntervalSeconds;
                EnsureNoBotRpcHook();
                TryBindSignals();
                TryHydrateDefaultSettingOnce();
            }

            if (now >= _nextPollAt)
            {
                _nextPollAt = now + PollIntervalSeconds;
                TickPanels();
            }
        }

        private void TryBindSignals()
        {
            if (_signalsBound) return;
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr?.signal?.showPanel == null) return;
                uiMgr.signal.showPanel.AddListener(OnShowPanelSignal);
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                    logic?.roomList?.signal?.roomChange?.AddListener(OnRoomListChangedSignal);
                    logic?.room?.signal?.roomSettingRefresh?.AddListener(OnRoomSettingRefreshSignal);
                    logic?.match?.signal?.TeamChange?.AddListener(OnMatchSignal);
                }
                _signalsBound = true;
            }
            catch { }
        }

        private void UnbindSignals()
        {
            if (!_signalsBound) return;
            _signalsBound = false;
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    SimpleSingletonProvider<UIManager>.inst?.signal?.showPanel?.RemoveListener(OnShowPanelSignal);
                }
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                    logic?.roomList?.signal?.roomChange?.RemoveListener(OnRoomListChangedSignal);
                    logic?.room?.signal?.roomSettingRefresh?.RemoveListener(OnRoomSettingRefreshSignal);
                    logic?.match?.signal?.TeamChange?.RemoveListener(OnMatchSignal);
                }
            }
            catch { }
        }

        private void OnShowPanelSignal(UIPanelType panelType)
        {
            if (!_enabled) return;
            if (panelType == UIPanelType.RoomList)
            {
                _restoredListModeThisOpen = false;
                _createVisitKey = "";
                _passwordEditedThisVisit = false;
                TryHydrateDefaultSettingForMode(_lastRoomListMode);
                QueueWork();
            }
            else if (panelType == UIPanelType.RoomWait)
            {
                QueueWork();
            }
            else if (panelType == UIPanelType.Match)
            {
                _matchVisitKey = "";
                QueueWork();
            }
        }

        private void OnRoomListChangedSignal()
        {
            if (_enabled) QueueWork();
        }

        private void OnRoomSettingRefreshSignal()
        {
            if (_enabled) QueueWork();
        }

        private void OnMatchSignal()
        {
            if (_enabled) QueueWork();
        }

        private void QueueWork()
        {
            if (_workQueued) return;
            _workQueued = true;
            try
            {
                if (Timers.inst != null)
                {
                    Timers.inst.CallLater(RunQueuedWork);
                    return;
                }
            }
            catch { }
            _workQueued = false;
            _nextPollAt = 0f;
        }

        private void RunQueuedWork(object param)
        {
            _workQueued = false;
            if (!_enabled || this == null || !isActiveAndEnabled) return;
            TickPanels();
        }

        private void TickPanels()
        {
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
                IBasePanel current = uiMgr?.currentPanel;

                if (current is RoomListPanel roomListPanel)
                {
                    DetachWaitPanel();
                    HandleRoomListPanel(roomListPanel);
                    return;
                }
                DetachRoomListPanel();

                if (current is RoomWaitPanel waitPanel)
                {
                    HandleRoomWaitPanel(waitPanel);
                    return;
                }
                DetachWaitPanel();

                if (current is MatchPanel matchPanel)
                {
                    HandleMatchPanel(matchPanel);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[XingShu RoomRecord] 面板同步异常: " + ex.Message);
            }
        }

        // ============================================================
        // No-Bot RPC Override (Zero Harmony, PC + Android IL2CPP)
        // ============================================================

        private void EnsureNoBotRpcHook()
        {
            try
            {
                if (!MonoSingletonProvider<NetManager>.hasInstance) return;
                RPCMsgManager rpc = MonoSingletonProvider<NetManager>.inst?.RPC;
                if (rpc == null) return;

                if (!_enabled || !_noBotEnabled)
                {
                    RestoreNoBotRpcHook();
                    return;
                }

                if (_hookedRpcMgr == rpc && rpc.StartGameC2S == _wrappedStartRpc && _wrappedStartRpc != null)
                {
                    return;
                }

                // If RPCMsgManager was recreated on reconnect, keep track of the fresh original instance.
                if (_hookedRpcMgr != rpc)
                {
                    _originalStartRpc = rpc.StartGameC2S;
                    _hookedRpcMgr = rpc;
                }
                else if (rpc.StartGameC2S != null && !(rpc.StartGameC2S is XingShuStartGameC2SRPC))
                {
                    _originalStartRpc = rpc.StartGameC2S;
                }

                _wrappedStartRpc = new XingShuStartGameC2SRPC(this);
                rpc.StartGameC2S = _wrappedStartRpc;
            }
            catch { }
        }

        private void RestoreNoBotRpcHook()
        {
            try
            {
                if (_hookedRpcMgr != null && _wrappedStartRpc != null && _hookedRpcMgr.StartGameC2S == _wrappedStartRpc)
                {
                    _hookedRpcMgr.StartGameC2S = _originalStartRpc ?? new StartGameC2SRPC();
                }
            }
            catch { }
            _wrappedStartRpc = null;
            _originalStartRpc = null;
            _hookedRpcMgr = null;
        }

        // ============================================================
        // R232 RoomDefaultSetting Pre-Hydration (Cached Reflection)
        // ============================================================

        private static void EnsureDefaultSettingMethods(Type type)
        {
            if (_defaultSettingMethodsProbed || type == null) return;
            _defaultSettingMethodsProbed = true;
            _mdsUpdateRoomMapId = type.GetMethod("UpdateRoomMapId", AnyInst);
            _mdsUpdateRoomPassword = type.GetMethod("UpdateRoomPassword", AnyInst);
            _mdsUpdateRoomThinkTimeIndex = type.GetMethod("UpdateRoomThinkTimeIndex", AnyInst);
            _mdsUpdateRoomGameSpeedIndex = type.GetMethod("UpdateRoomGameSpeedIndex", AnyInst);
            _mdsUpdateRoomLabelIndex = type.GetMethod("UpdateRoomLabelIndex", AnyInst);
            _mdsUpdateRoomUpgradeIndex = type.GetMethod("UpdateRoomUpgradeIndex", AnyInst);
            _mdsUpdateRoomDifficulty = type.GetMethod("UpdateRoomDifficulty", AnyInst);
            _mdsUpdateMatchDifficulty = type.GetMethod("UpdateMatchDifficulty", AnyInst);
        }

        private void TryHydrateDefaultSettingOnce()
        {
            if (_defaultSettingHydrated) return;
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            if (logic?.room?.roomController == null) return;
            _defaultSettingHydrated = true;
            int mode = _lastRoomListMode > 0 ? _lastRoomListMode : (_lastCreated != null ? _lastCreated.Mode : 4);
            TryHydrateDefaultSettingForMode(mode);
        }

        private void TryHydrateDefaultSettingForMode(int mode)
        {
            try
            {
                if (FieldRoomDefaultSetting == null || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                RoomController ctrl = SimpleSingletonProvider<GameLogicManager>.inst?.room?.roomController;
                if (ctrl == null) return;
                object rds = FieldRoomDefaultSetting.GetValue(ctrl);
                if (rds == null) return;
                EnsureDefaultSettingMethods(rds.GetType());

                if (_lastMatchDifficulty >= 0 && _difficultyStrategy == RoomDifficultyStrategy.Remember)
                {
                    _mdsUpdateMatchDifficulty?.Invoke(rds, new object[] { _lastMatchDifficulty });
                }

                if (mode <= 0 || !_modeMemories.TryGetValue(mode, out RoomModeMemory mem) || mem == null) return;
                if (_rememberMode && mem.MapId > 0)
                {
                    _mdsUpdateRoomMapId?.Invoke(rds, new object[] { mem.MapId });
                }
                if (_difficultyStrategy == RoomDifficultyStrategy.Remember && mem.Difficulty >= 0)
                {
                    _mdsUpdateRoomDifficulty?.Invoke(rds, new object[] { mem.Difficulty });
                }
                if (_thinkTimeStrategy == RoomThinkTimeStrategy.Remember && mem.ThinkTimeIndex >= 0)
                {
                    _mdsUpdateRoomThinkTimeIndex?.Invoke(rds, new object[] { mem.ThinkTimeIndex });
                }
                if (_rememberMode && mem.UpgradeIndex >= 0)
                {
                    _mdsUpdateRoomUpgradeIndex?.Invoke(rds, new object[] { mem.UpgradeIndex });
                }
                if (_rememberMode && mem.GameSpeedIndex >= 0)
                {
                    _mdsUpdateRoomGameSpeedIndex?.Invoke(rds, new object[] { mem.GameSpeedIndex });
                }
                if (_rememberMode && mem.RoomLabelIndex >= 0)
                {
                    _mdsUpdateRoomLabelIndex?.Invoke(rds, new object[] { mem.RoomLabelIndex });
                }
                string pwd = RoomRecordPolicy.ResolveEffectivePassword(_passwordStrategy, _fixedPassword, mem.HasPassword ? mem.Password : "");
                if (!string.IsNullOrEmpty(pwd))
                {
                    _mdsUpdateRoomPassword?.Invoke(rds, new object[] { pwd });
                }
            }
            catch { }
        }

        // ============================================================
        // RoomListPanel & UICom_CreateRoom Integration
        // ============================================================

        private void HandleRoomListPanel(RoomListPanel panel)
        {
            UIRoomListPanel ui = panel?.UIObject;
            if (ui == null || ui.isDisposed) return;

            if (_attachedRoomList != panel)
            {
                DetachRoomListPanel();
                _attachedRoomList = panel;
                _restoredListModeThisOpen = false;
                _createVisitKey = "";
                _passwordEditedThisVisit = false;
                ui.tab?.onChanged?.Add(_onTabChangedCb);
                ui.list_GameMode?.onClickItem?.Add(_onListModeChangedCb);
            }

            // Restore last selected mode once on opening RoomListPanel
            if (_rememberMode && !_restoredListModeThisOpen && _lastRoomListMode > 0 && ui.tab != null && ui.tab.selectedIndex == 0)
            {
                _restoredListModeThisOpen = true;
                TryRestoreRoomListMode(panel, ui, _lastRoomListMode);
            }

            // Track mode changes
            RoomListLogic listLogic = SimpleSingletonProvider<GameLogicManager>.inst?.roomList;
            int currentMode = listLogic != null ? listLogic.mapModeType : 0;
            if (currentMode > 0 && currentMode != _lastRoomListMode && _restoredListModeThisOpen)
            {
                _lastRoomListMode = currentMode;
                XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordLastMode, currentMode);
                XingShuConfigService.Save();
                TryHydrateDefaultSettingForMode(currentMode);
            }

            // Handle CreateRoom sub-tab
            bool isCreateTab = ui.tab != null && ui.tab.selectedIndex == 1;
            if (isCreateTab)
            {
                UICom_CreateRoom createCom = ui.com_CreateRoom as UICom_CreateRoom;
                UICom_RoomSetting settings = createCom?.com_RoomSetting;
                if (createCom != null && !createCom.isDisposed && settings != null && !settings.isDisposed)
                {
                    AttachCreateRoomEvents(createCom, settings);
                    ApplyCreateRoomRules(settings, currentMode);
                }
            }
            else
            {
                _createVisitKey = "";
                _passwordEditedThisVisit = false;
            }

            // Render Comic Quick-Create Bar on RoomListPanel
            if (_showQuickBar)
            {
                RefreshQuickBar(ui, isCreateTab);
            }
            else
            {
                DisposeQuickBar();
            }
        }

        private void TryRestoreRoomListMode(RoomListPanel panel, UIRoomListPanel ui, int targetMode)
        {
            try
            {
                RoomListLogic listLogic = SimpleSingletonProvider<GameLogicManager>.inst?.roomList;
                if (listLogic == null || listLogic.mapModeType == targetMode) return;
                var infos = listLogic.gameModeInfos;
                if (infos == null || ui.list_GameMode == null) return;
                for (int i = 0; i < infos.Count; i++)
                {
                    var cfg = infos[i];
                    if (cfg != null && (int)cfg.MapModeType == targetMode)
                    {
                        if (i < ui.list_GameMode.numItems)
                        {
                            ui.list_GameMode.selectedIndex = i;
                            MethodSwitchGameMode?.Invoke(panel, null);
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private void AttachCreateRoomEvents(UICom_CreateRoom createCom, UICom_RoomSetting settings)
        {
            if (_attachedCreateRoom != createCom)
            {
                DetachCreateRoomEvents();
                _attachedCreateRoom = createCom;
                createCom.btn_CreateRoom?.onClick?.AddCapture(_onCreateClickCaptureCb);
            }
            if (_attachedCreateSetting != settings)
            {
                if (_attachedCreateSetting != null && !_attachedCreateSetting.isDisposed)
                {
                    _attachedCreateSetting.txtField_PSW?.onChanged?.Remove(_onPasswordChangedCb);
                }
                if (_attachedCreatePopupList != null && !_attachedCreatePopupList.isDisposed)
                {
                    _attachedCreatePopupList.onClick?.RemoveCapture(_onCreatePopupClickCb);
                }
                _attachedCreateSetting = settings;
                settings.txtField_PSW?.onChanged?.Add(_onPasswordChangedCb);
                var popup = FieldRoomSettingPopup?.GetValue(settings) as UIRoomSetting_ComboBox_popup;
                _attachedCreatePopupList = popup?.list;
                _attachedCreatePopupList?.onClick?.AddCapture(_onCreatePopupClickCb);
            }
        }

        private void DetachCreateRoomEvents()
        {
            try
            {
                if (_attachedCreateRoom != null && !_attachedCreateRoom.isDisposed)
                {
                    _attachedCreateRoom.btn_CreateRoom?.onClick?.RemoveCapture(_onCreateClickCaptureCb);
                }
                if (_attachedCreateSetting != null && !_attachedCreateSetting.isDisposed)
                {
                    _attachedCreateSetting.txtField_PSW?.onChanged?.Remove(_onPasswordChangedCb);
                }
                if (_attachedCreatePopupList != null && !_attachedCreatePopupList.isDisposed)
                {
                    _attachedCreatePopupList.onClick?.RemoveCapture(_onCreatePopupClickCb);
                }
            }
            catch { }
            _attachedCreateRoom = null;
            _attachedCreateSetting = null;
            _attachedCreatePopupList = null;
        }

        private void DetachRoomListPanel()
        {
            DetachCreateRoomEvents();
            DisposeQuickBar();
            try
            {
                if (_attachedRoomList?.UIObject != null && !_attachedRoomList.UIObject.isDisposed)
                {
                    _attachedRoomList.UIObject.tab?.onChanged?.Remove(_onTabChangedCb);
                    _attachedRoomList.UIObject.list_GameMode?.onClickItem?.Remove(_onListModeChangedCb);
                }
            }
            catch { }
            _attachedRoomList = null;
            _restoredListModeThisOpen = false;
            _createVisitKey = "";
            _passwordEditedThisVisit = false;
        }

        private void OnRoomListTabChanged()
        {
            _createVisitKey = "";
            _passwordEditedThisVisit = false;
            _lastQuickBarKey = "";
            QueueWork();
        }

        private void OnRoomListModeChanged()
        {
            _createVisitKey = "";
            _passwordEditedThisVisit = false;
            _lastQuickBarKey = "";
            QueueWork();
        }

        private void OnPasswordFieldChanged()
        {
            if (!_suppressPasswordEditFlag)
            {
                _passwordEditedThisVisit = true;
            }
        }

        private void OnCreatePopupItemClick(EventContext ctx)
        {
            try
            {
                if (IsMapPopupItemClick(ctx?.sender as GObject))
                {
                    _createVisitKey = "";
                    QueueWork();
                }
            }
            catch { }
        }

        private void OnCreateRoomButtonCapture(EventContext _)
        {
            // Read-only capture: NEVER overwrite user's edited/cleared password on Create click!
            try
            {
                if (!_enabled || _attachedCreateSetting == null || _attachedCreateSetting.isDisposed) return;
                RoomQuickPreset snapshot = CaptureFromRoomSetting(_attachedCreateSetting, GetCurrentRoomListMode(), null);
                if (snapshot == null) return;

                _lastCreated = snapshot.Clone();
                _modeMemories[snapshot.Mode] = new RoomModeMemory
                {
                    Mode = snapshot.Mode,
                    MapId = snapshot.MapId,
                    Difficulty = snapshot.Difficulty,
                    ThinkTimeIndex = snapshot.ThinkTimeIndex,
                    UpgradeIndex = snapshot.UpgradeIndex,
                    GameSpeedIndex = snapshot.GameSpeedIndex,
                    RoomLabelIndex = snapshot.RoomLabelIndex,
                    HasSkipStory = true,
                    SkipStory = snapshot.SkipStory,
                    HasPassword = true,
                    Password = snapshot.Password
                };
                if (snapshot.Mode > 0) _lastRoomListMode = snapshot.Mode;
                SavePresetsAndMemories();
                _statusMessage = "已记录最近建房：" + FormatPresetDisplay(snapshot);
            }
            catch { }
        }

        private void ApplyCreateRoomRules(UICom_RoomSetting settings, int mode)
        {
            if (settings == null || settings.isDisposed || mode <= 0) return;
            int currentMap = settings.GetCurrentMap();
            string visitKey = mode + ":" + currentMap;
            bool isNewVisit = _createVisitKey != visitKey;
            if (!isNewVisit) return;
            bool isModeChange = string.IsNullOrEmpty(_createVisitKey) || !_createVisitKey.StartsWith(mode + ":", StringComparison.Ordinal);
            _createVisitKey = visitKey;

            _modeMemories.TryGetValue(mode, out RoomModeMemory mem);
            bool changed = false;

            // 1. On entering create screen for this mode, restore remembered map if r232 RoomDefaultSetting didn't already
            if (isModeChange && _rememberMode && mem != null && mem.MapId > 0 && currentMap != mem.MapId)
            {
                if (TrySelectMap(settings, mem.MapId))
                {
                    currentMap = settings.GetCurrentMap();
                    _createVisitKey = mode + ":" + currentMap;
                    changed = true;
                }
            }

            // 2. Thinking time (PVE & PVP)
            if (isModeChange && _thinkTimeStrategy != RoomThinkTimeStrategy.Off)
            {
                int targetThinkIdx = -1;
                if (_thinkTimeStrategy == RoomThinkTimeStrategy.AutoLongest)
                {
                    targetThinkIdx = ResolveLongestThinkTimeIndex();
                }
                else if (mem != null && mem.ThinkTimeIndex >= 0)
                {
                    targetThinkIdx = mem.ThinkTimeIndex;
                }
                if (targetThinkIdx >= 0 && TryApplyThinkTimeIndex(settings, targetThinkIdx))
                {
                    changed = true;
                }
            }

            // 3. Remembered upgrade, game speed, room label (mode entry only)
            if (isModeChange && _rememberMode && mem != null)
            {
                if (!RoomRecordPolicy.IsPveLobbyMode(mode) && mem.UpgradeIndex >= 0)
                {
                    if (TryApplyIntIndexMethod(settings, FieldRoomSettingUpgradeItem, MethodUpgradeChange, mem.UpgradeIndex)) changed = true;
                }
                if (mem.GameSpeedIndex >= 0)
                {
                    if (TryApplyIntIndexMethod(settings, FieldRoomSettingSpeedItem, MethodGameSpeedChange, mem.GameSpeedIndex)) changed = true;
                }
                if (mem.RoomLabelIndex >= 0)
                {
                    if (TryApplyIntIndexMethod(settings, FieldRoomSettingLabelItem, MethodRoomLabelChange, mem.RoomLabelIndex)) changed = true;
                }
            }

            // 4. PVE Difficulty & Skip Story (mode entry & map switch)
            if (RoomRecordPolicy.IsPveLobbyMode(mode))
            {
                if (ApplyPveDifficultyAndStory(settings, mem))
                {
                    changed = true;
                }
            }

            // 5. Password fill (only on mode/page init, never overwriting manual edits in current visit!)
            if (RoomRecordPolicy.ShouldAutoFillPassword(_passwordStrategy, isModeChange, _passwordEditedThisVisit)
                && settings.txtField_PSW != null)
            {
                int maxLen = settings.txtField_PSW.maxLength > 0 ? settings.txtField_PSW.maxLength : RoomRecordPolicy.DefaultMaxPasswordLength;
                string pwd = RoomRecordPolicy.ResolveEffectivePassword(_passwordStrategy, _fixedPassword, mem != null && mem.HasPassword ? mem.Password : "", maxLen);
                if (!string.IsNullOrEmpty(pwd) && !string.Equals(settings.txtField_PSW.text ?? "", pwd, StringComparison.Ordinal))
                {
                    _suppressPasswordEditFlag = true;
                    try
                    {
                        settings.txtField_PSW.text = pwd;
                    }
                    finally
                    {
                        _suppressPasswordEditFlag = false;
                    }
                }
            }

            if (changed)
            {
                try
                {
                    SimpleSingletonProvider<GameLogicManager>.inst?.roomList?.signal?.roomChange?.Dispatch();
                }
                catch { }
            }
        }

        private static bool IsDifficultyUnlocked(GameLogicManager logic, int difficulty)
        {
            try
            {
                if (MethodRoomIsVailDifficulty != null && logic?.room != null)
                {
                    return (bool)MethodRoomIsVailDifficulty.Invoke(logic.room, new object[] { difficulty });
                }
                if (MethodMatchIsVailDifficulty != null && logic?.match != null)
                {
                    return (bool)MethodMatchIsVailDifficulty.Invoke(logic.match, new object[] { difficulty });
                }
            }
            catch { }
            return true;
        }

        private bool ApplyPveDifficultyAndStory(UICom_RoomSetting settings, RoomModeMemory mem)
        {
            bool changed = false;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            var diffs = FieldRoomSettingDifficultyIndex?.GetValue(settings) as List<int>;

            if (_difficultyStrategy != RoomDifficultyStrategy.Off && diffs != null && diffs.Count > 0)
            {
                Func<int, bool> validator = d => IsDifficultyUnlocked(logic, d);
                int targetListIdx = -1;
                int targetDiffVal = -1;
                if (_difficultyStrategy == RoomDifficultyStrategy.AutoHighest)
                {
                    RoomRecordPolicy.TryPickHighestValidDifficulty(diffs, validator, out targetListIdx, out targetDiffVal);
                }
                else if (mem != null && mem.Difficulty >= 0)
                {
                    if (RoomRecordPolicy.TryFindDifficultyListIndex(diffs, mem.Difficulty, validator, out targetListIdx))
                    {
                        targetDiffVal = mem.Difficulty;
                    }
                }
                if (targetListIdx >= 0 && settings.GetCurrentDifficultyIndex() != targetDiffVal)
                {
                    if (InvokeRefreshDifficulty(settings, targetListIdx))
                    {
                        changed = true;
                    }
                }
            }

            int mapId = settings.GetCurrentMap();
            if (_skipStoryStrategy != RoomSkipStoryStrategy.Off
                && BattleConfig.StoryMapIds != null
                && BattleConfig.StoryMapIds.Contains(mapId))
            {
                bool wantSkip = _skipStoryStrategy == RoomSkipStoryStrategy.AutoSkip
                    || (mem != null && mem.HasSkipStory && mem.SkipStory);
                if (settings.GetSkipStoryStatus() != wantSkip && MethodRefreshSetStory != null)
                {
                    MethodRefreshSetStory.Invoke(settings, new object[] { wantSkip ? 1 : 0 });
                    changed = true;
                }
            }

            return changed;
        }

        private static bool InvokeRefreshDifficulty(UICom_RoomSetting settings, int listIndex)
        {
            try
            {
                if (MethodRefreshDifficulty2 != null)
                {
                    MethodRefreshDifficulty2.Invoke(settings, new object[] { listIndex, false });
                    return true;
                }
                if (MethodRefreshDifficulty1 != null)
                {
                    MethodRefreshDifficulty1.Invoke(settings, new object[] { listIndex });
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TrySelectMap(UICom_RoomSetting settings, int targetMapId)
        {
            try
            {
                if (MethodMapInfoChange == null) return false;
                var maps = FieldRoomSettingMaps?.GetValue(settings) as List<MapInfoConfigure>;
                if (maps == null) return false;
                for (int i = 0; i < maps.Count; i++)
                {
                    if (maps[i] != null && maps[i].Id == targetMapId)
                    {
                        MethodMapInfoChange.Invoke(settings, new object[] { null, i });
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static int ResolveLongestThinkTimeIndex()
        {
            try
            {
                var infos = StaticConfigure.ChoosingTimeLimit?.Infos;
                if (infos == null || infos.Count == 0) return -1;
                var opts = new List<(int, int, int)>(infos.Count);
                for (int i = 0; i < infos.Count; i++)
                {
                    var item = infos[i];
                    opts.Add(item == null ? (0, 0, 0) : (item.ChoosingCardTimeLimit, item.OtherTimeLimit, item.ExtraTime));
                }
                return RoomRecordPolicy.PickLongestThinkTimeIndex(opts);
            }
            catch
            {
                return -1;
            }
        }

        private static bool TryApplyThinkTimeIndex(UICom_RoomSetting settings, int index)
        {
            try
            {
                if (MethodThinkTimeChange == null) return false;
                var item = FieldRoomSettingThinkItem?.GetValue(settings) as UIRoomSetting_Com_SetItem_ThinkTime;
                if (item == null || !item.visible || (item.image_Arrow != null && !item.image_Arrow.visible)) return false;
                int cur = item.data is int d ? d : -1;
                if (cur == index) return false;
                var infos = StaticConfigure.ChoosingTimeLimit?.Infos;
                if (infos == null || index < 0 || index >= infos.Count) return false;
                MethodThinkTimeChange.Invoke(settings, new object[] { null, index });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryApplyIntIndexMethod(UICom_RoomSetting settings, FieldInfo itemField, MethodInfo method, int targetIndex)
        {
            try
            {
                if (itemField == null || method == null || targetIndex < 0) return false;
                var item = itemField.GetValue(settings) as GComponent;
                if (item == null || !item.visible) return false;
                int cur = item.data is int d ? d : -1;
                if (cur == targetIndex) return false;
                method.Invoke(settings, new object[] { null, targetIndex });
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ============================================================
        // RoomWaitPanel: Native No-Bot Toggle Row + Host Map Change Helper
        // ============================================================

        private void HandleRoomWaitPanel(RoomWaitPanel waitPanel)
        {
            UIRoomWaitPanel ui = waitPanel?.UIObject;
            UICom_RoomSetting settings = ui?.com_SetRoom as UICom_RoomSetting;
            if (ui == null || ui.isDisposed || settings == null || settings.isDisposed)
            {
                DisposeNoBotRow();
                return;
            }

            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            RoomInfo roomInfo = logic?.room?.curRoomInfo;
            RoomStateType state = logic?.room?.roomController != null ? logic.room.roomController.roomStateType : RoomStateType.NONE;
            bool inWait = roomInfo != null && state == RoomStateType.WAIT;
            bool isMaster = inWait && logic.account != null && logic.account.IsSelf(roomInfo.MasterId);

            if (_attachedWaitPanel != waitPanel || _attachedWaitSetting != settings)
            {
                DetachWaitPanel();
                _attachedWaitPanel = waitPanel;
                _attachedWaitSetting = settings;
                var popup = FieldRoomSettingPopup?.GetValue(settings) as UIRoomSetting_ComboBox_popup;
                _attachedWaitPopupList = popup?.list;
                _attachedWaitPopupList?.onClick?.AddCapture(_onWaitPopupClickCb);
            }

            // 1. Mount / reposition native No-Bot toggle row cleanly for custom room masters
            bool showNoBot = inWait && RoomRecordPolicy.ShouldShowNoBotRow(
                _enabled,
                true,
                isMaster,
                roomInfo.IsMatchRoom,
                roomInfo.MapType);

            if (showNoBot)
            {
                EnsureNoBotRow(settings);
                RefreshNoBotRowVisual();
                RepositionNoBotRow(settings);
            }
            else
            {
                DisposeNoBotRow();
            }

            // 2. Host map-change auto-difficulty & skip-story sync in custom PVE wait room
            if (inWait && isMaster && !roomInfo.IsMatchRoom && RoomRecordPolicy.IsPveLobbyMode(roomInfo.MapType))
            {
                if (_waitRoomId != roomInfo.Id)
                {
                    _waitRoomId = roomInfo.Id;
                    _waitLastMapId = roomInfo.MapId;
                }
                else if (roomInfo.MapId != _waitLastMapId && roomInfo.MapId > 0)
                {
                    _waitLastMapId = roomInfo.MapId;
                    _modeMemories.TryGetValue(roomInfo.MapType, out RoomModeMemory mem);
                    if (ApplyPveDifficultyAndStory(settings, mem))
                    {
                        try { MethodModifyRoomSetting?.Invoke(settings, new object[] { null }); } catch { }
                    }
                }
            }
            else
            {
                _waitRoomId = 0;
                _waitLastMapId = 0;
            }
        }

        private void OnWaitPopupItemClick(EventContext ctx)
        {
            try
            {
                if (IsMapPopupItemClick(ctx?.sender as GObject))
                {
                    QueueWork();
                }
            }
            catch { }
        }

        private void EnsureNoBotRow(UICom_RoomSetting settings)
        {
            if (_noBotRow != null && !_noBotRow.isDisposed && _noBotRow.parent == settings) return;
            DisposeNoBotRow();

            UIRoomSetting_Com_SetItem row = UIRoomSetting_Com_SetItem.CreateInstance();
            if (row == null) return;
            row.name = NoBotRowName;
            if (row.txt_Type != null) row.txt_Type.text = "空位";
            if (row.image_Arrow != null) row.image_Arrow.visible = true;
            if (row.btn_Explain != null) row.btn_Explain.visible = false;
            if (row.com_MapTag != null) row.com_MapTag.visible = false;
            if (row.btn_Click != null)
            {
                row.btn_Click.onClick.Set(() => AskNoBot(settings, row.btn_Click));
            }
            settings.AddChild(row);
            _noBotRow = row;
        }

        private void RefreshNoBotRowVisual()
        {
            if (_noBotRow == null || _noBotRow.isDisposed || _noBotRow.txt_Content == null) return;
            _noBotRow.txt_Content.text = NoBotChoices[_noBotEnabled ? 1 : 0];
        }

        // Like every other row: the game opens its list with what there is to choose from.
        private void AskNoBot(UICom_RoomSetting settings, GGraph row)
        {
            try
            {
                if (MethodShowSettingPopup != null)
                {
                    Action<UIRoomSetting_Button_Info, int> chosen = (_, index) =>
                    {
                        if (index == 1 != _noBotEnabled) SetNoBotEnabled(index == 1, showToast: true);
                    };
                    MethodShowSettingPopup.Invoke(settings, new object[] { row, 0, new List<string>(NoBotChoices), chosen });
                    return;
                }
            }
            catch { }
            SetNoBotEnabled(!_noBotEnabled, showToast: true);
        }

        private void RepositionNoBotRow(UICom_RoomSetting settings)
        {
            if (_noBotRow == null || _noBotRow.isDisposed || settings == null || settings.isDisposed) return;
            GList list = settings.list_Setting;
            if (list == null || list.isDisposed || list.numChildren == 0)
            {
                _noBotRow.visible = false;
                return;
            }
            _noBotRow.visible = true;
            // Rows that have just been added are put in their places later in the frame.
            list.EnsureBoundsCorrect();
            GObject first = list.GetChildAt(0);
            GObject last = list.GetChildAt(list.numChildren - 1);
            float rowX = list.x + (first != null ? first.x : 0f);
            float rowW = first != null && first.width > 20f ? first.width : list.width;
            float listBottom = list.y + (last != null ? (last.y + last.height) : list.height);
            float rowY = RoomRecordPolicy.ComputeNoBotRowY(listBottom, settings.height, _noBotRow.height, list.lineGap);
            _noBotRow.SetSize(rowW, _noBotRow.height);
            _noBotRow.SetXY(rowX, rowY);
        }

        private void DisposeNoBotRow()
        {
            try
            {
                if (_noBotRow != null && !_noBotRow.isDisposed)
                {
                    _noBotRow.RemoveFromParent();
                    _noBotRow.Dispose();
                }
            }
            catch { }
            _noBotRow = null;
        }

        private void DetachWaitPanel()
        {
            DisposeNoBotRow();
            try
            {
                if (_attachedWaitPopupList != null && !_attachedWaitPopupList.isDisposed)
                {
                    _attachedWaitPopupList.onClick?.RemoveCapture(_onWaitPopupClickCb);
                }
            }
            catch { }
            _attachedWaitPanel = null;
            _attachedWaitSetting = null;
            _attachedWaitPopupList = null;
            _waitRoomId = 0;
            _waitLastMapId = 0;
        }

        // ============================================================
        // MatchPanel (PVE Match Difficulty Helper)
        // ============================================================

        private void HandleMatchPanel(MatchPanel matchPanel)
        {
            UIMatchPanel ui = matchPanel?.UIObject;
            var logic = SimpleSingletonProvider<GameLogicManager>.inst;
            MatchLogic matchLogic = logic?.match;
            MatchData data = matchLogic?.matchData;
            if (ui == null || ui.isDisposed || data == null || !data.InTeam) return;

            int mode = (int)data.GetCurMapMode();
            if (!RoomRecordPolicy.IsPveLobbyMode(mode)) return;
            if (logic.account == null || !logic.account.IsSelf(data.MatchLeaderId)) return;
            if ((int)data.MatchStatus != 1) return; // State.Idle == 1

            // Record manual match difficulty change
            if (data.MatchDifficulty >= 0 && data.MatchDifficulty != _lastMatchDifficulty)
            {
                _lastMatchDifficulty = data.MatchDifficulty;
                XingShuConfigService.SetInt(XingShuConfigKeys.RoomRecordMatchDifficulty, _lastMatchDifficulty);
                XingShuConfigService.Save();
            }

            if (_difficultyStrategy == RoomDifficultyStrategy.Off) return;
            string visit = data.TeamId + ":" + mode + ":" + data.MatchMapId;
            if (_matchVisitKey == visit) return;
            _matchVisitKey = visit;

            GList list = ui.list_Relation;
            if (list == null || list.isDisposed || list.numChildren == 0) return;

            UIMatch_Button_DifficultyItem targetBtn = null;
            int targetDiff = -1;

            for (int i = 0; i < list.numChildren; i++)
            {
                var item = list.GetChildAt(i) as UIMatch_Button_DifficultyItem;
                if (item == null || item.Info == null || !item.visible || !item.touchable || item.grayed) continue;
                int diff = (int)item.Info.GameDifficultyType;
                if (!IsDifficultyUnlocked(logic, diff)) continue;
                if (item.CurrentSelectedStatus && diff != data.MatchDifficulty) return; // UI syncing

                if (_difficultyStrategy == RoomDifficultyStrategy.AutoHighest)
                {
                    if (diff > targetDiff)
                    {
                        targetDiff = diff;
                        targetBtn = item;
                    }
                }
                else if (_difficultyStrategy == RoomDifficultyStrategy.Remember && diff == _lastMatchDifficulty)
                {
                    targetDiff = diff;
                    targetBtn = item;
                    break;
                }
            }

            if (targetBtn != null && targetDiff >= 0 && targetDiff != data.MatchDifficulty)
            {
                targetBtn.onClick.Call();
            }
        }

        // ============================================================
        // Comic-Sticker Quick-Create Bar on RoomListPanel (PR #13 Style)
        // ============================================================

        private RoomQuickPreset GetActiveOrLastPreset()
        {
            if (_presets.Count > 0)
            {
                ClampActivePresetIndex();
                return _presets[_activePresetIndex];
            }
            return _lastCreated;
        }

        private void RefreshQuickBar(UIRoomListPanel ui, bool isCreateTab)
        {
            RoomQuickPreset active = GetActiveOrLastPreset();
            bool hasPreset = active != null;
            int presetCount = _presets.Count;
            string mainText = hasPreset
                ? ("一键建房 · " + FormatPresetShort(active))
                : (isCreateTab ? "选好右侧参数点「存为预设」即可一键建房" : "先建一次房或进建房页保存快捷预设");
            string cycleText = presetCount > 1 ? $"切换 {_activePresetIndex + 1}/{presetCount}" : "";
            string noBotText = _noBotEnabled ? "空位：不补人机" : "空位：补人机";

            float scale = XingShuMobileUIHelper.IsMobile ? 1.08f : 1.0f;
            string key = $"{mainText}|{cycleText}|{noBotText}|{isCreateTab}|{hasPreset}|{Mathf.RoundToInt(ui.width)}x{Mathf.RoundToInt(ui.height)}";
            if (_quickBar != null && !_quickBar.isDisposed && _quickBar.parent == ui && _lastQuickBarKey == key)
            {
                return;
            }
            _lastQuickBarKey = key;

            EnsureQuickBar(ui);
            if (_quickBar == null || _quickBar.isDisposed) return;

            float pad = 8f * scale;
            float gap = 6f * scale;
            float btnH = 32f * scale;
            int fontSz = Mathf.RoundToInt(13f * scale);

            // Layout child comic pills left-to-right
            float curX = pad;

            // 1. Main Quick-Create Pill
            ComicChrome.ApplyLabelStyle(_quickCreateLabel, fontSz, hasPreset ? ComicChrome.InkText : ComicChrome.Soft, bold: true, stroke: hasPreset ? 0f : 1.2f);
            _quickCreateLabel.text = mainText;
            float mainW = Mathf.Clamp(_quickCreateLabel.textWidth + 24f * scale, 148f * scale, 350f * scale);
            _quickCreateBtn.SetSize(mainW, btnH);
            _quickCreateBtn.SetXY(curX, pad);
            _quickCreateBtn.touchable = hasPreset;
            _quickCreateLabel.SetSize(mainW - 12f * scale, btnH);
            _quickCreateLabel.SetXY(6f * scale, 0f);
            ComicChrome.PaintPill(
                _quickCreatePlate, 0f, 0f, mainW, btnH,
                faceRgb: hasPreset ? ComicChrome.Lit : ComicChrome.ButtonIdle,
                borderRgb: ComicChrome.Ink,
                rim: 2.2f,
                halftone: true);
            curX += mainW + gap;

            // 2. Cycle Preset Pill (only when >1 saved presets)
            if (presetCount > 1)
            {
                _quickCycleBtn.visible = true;
                ComicChrome.ApplyLabelStyle(_quickCycleLabel, fontSz, ComicChrome.SkySoft, bold: true, stroke: 1.2f);
                _quickCycleLabel.text = cycleText;
                float cycW = Mathf.Max(78f * scale, _quickCycleLabel.textWidth + 18f * scale);
                _quickCycleBtn.SetSize(cycW, btnH);
                _quickCycleBtn.SetXY(curX, pad);
                _quickCycleLabel.SetSize(cycW, btnH);
                _quickCycleLabel.SetXY(0f, 0f);
                ComicChrome.PaintPill(_quickCyclePlate, 0f, 0f, cycW, btnH, faceRgb: ComicChrome.SkyDeep, borderRgb: ComicChrome.Ink, rim: 2.0f, innerRingRgb: ComicChrome.Sky, innerRingW: 1.4f);
                curX += cycW + gap;
            }
            else
            {
                _quickCycleBtn.visible = false;
            }

            // 3. Save Current Form Pill (shown on Create Room tab)
            if (isCreateTab)
            {
                _quickSaveBtn.visible = true;
                ComicChrome.ApplyLabelStyle(_quickSaveLabel, fontSz, ComicChrome.MintSoft, bold: true, stroke: 1.2f);
                _quickSaveLabel.text = "＋ 存为预设";
                float saveW = Mathf.Max(92f * scale, _quickSaveLabel.textWidth + 18f * scale);
                _quickSaveBtn.SetSize(saveW, btnH);
                _quickSaveBtn.SetXY(curX, pad);
                _quickSaveLabel.SetSize(saveW, btnH);
                _quickSaveLabel.SetXY(0f, 0f);
                ComicChrome.PaintPill(_quickSavePlate, 0f, 0f, saveW, btnH, faceRgb: ComicChrome.MintDeep, borderRgb: ComicChrome.Ink, rim: 2.0f, innerRingRgb: ComicChrome.Mint, innerRingW: 1.4f);
                curX += saveW + gap;
            }
            else
            {
                _quickSaveBtn.visible = false;
            }

            // 4. No-Bot Quick Toggle Pill
            ComicChrome.ApplyLabelStyle(_quickNoBotLabel, fontSz, _noBotEnabled ? ComicChrome.MintSoft : ComicChrome.Soft, bold: true, stroke: 1.2f);
            _quickNoBotLabel.text = noBotText;
            float nbW = Mathf.Max(94f * scale, _quickNoBotLabel.textWidth + 18f * scale);
            _quickNoBotBtn.SetSize(nbW, btnH);
            _quickNoBotBtn.SetXY(curX, pad);
            _quickNoBotLabel.SetSize(nbW, btnH);
            _quickNoBotLabel.SetXY(0f, 0f);
            ComicChrome.PaintPill(
                _quickNoBotPlate, 0f, 0f, nbW, btnH,
                faceRgb: _noBotEnabled ? ComicChrome.MintDeep : ComicChrome.Card,
                borderRgb: ComicChrome.Ink,
                rim: 2.0f,
                innerRingRgb: _noBotEnabled ? ComicChrome.Mint : -1,
                innerRingW: 1.4f);
            curX += nbW + pad;

            float totalW = curX;
            float totalH = btnH + pad * 2f;
            _quickBar.SetSize(totalW, totalH);
            ComicChrome.PaintPlate(
                _quickBarPlate, 0f, 0f, totalW, totalH,
                faceRgb: ComicChrome.Plate,
                corner: 12f * scale,
                rim: 2.6f,
                dieCut: true,
                halftone: true);

            // Position cleanly in the top header clear band, right of Return button and clamped within screen
            float targetX = Mathf.Clamp((ui.width - totalW) * 0.5f, 180f, Math.Max(180f, ui.width - totalW - 24f));
            float targetY = 14f;
            _quickBar.SetXY(targetX, targetY);
        }

        private void EnsureQuickBar(UIRoomListPanel ui)
        {
            if (_quickBar != null && !_quickBar.isDisposed && _quickBar.parent == ui) return;
            DisposeQuickBar();

            _quickBar = new GComponent { name = QuickBarName, touchable = true, opaque = true, sortingOrder = 40 };
            XingShuOverlayInput.Protect(_quickBar);
            _quickBarPlate = new PanelCanvas(_quickBar);

            _quickCreateBtn = CreateComicButton(_quickBar, "QuickCreateBtn", out _quickCreatePlate, out _quickCreateLabel, () =>
            {
                RoomQuickPreset preset = GetActiveOrLastPreset();
                if (preset != null) ExecuteQuickCreate(preset);
            });
            _quickCycleBtn = CreateComicButton(_quickBar, "QuickCycleBtn", out _quickCyclePlate, out _quickCycleLabel, () =>
            {
                if (_presets.Count <= 1) return;
                _activePresetIndex = (_activePresetIndex + 1) % _presets.Count;
                SavePresetsAndMemories();
            });
            _quickSaveBtn = CreateComicButton(_quickBar, "QuickSaveBtn", out _quickSavePlate, out _quickSaveLabel, () =>
            {
                SaveCurrentAsPreset(null);
            });
            _quickNoBotBtn = CreateComicButton(_quickBar, "QuickNoBotBtn", out _quickNoBotPlate, out _quickNoBotLabel, () =>
            {
                SetNoBotEnabled(!_noBotEnabled, showToast: true);
            });

            ui.AddChild(_quickBar);
        }

        private static GComponent CreateComicButton(GComponent parent, string name, out PanelCanvas plate, out GTextField label, System.Action onClick)
        {
            var btn = new GComponent { name = name, touchable = true, opaque = true };
            plate = new PanelCanvas(btn);
            label = ComicChrome.CreateComicLabel("", 13, ComicChrome.Text);
            label.autoSize = AutoSizeType.None;
            label.align = AlignType.Center;
            label.verticalAlign = VertAlignType.Middle;
            label.singleLine = true;
            btn.AddChild(label);
            btn.onClick.Add(() =>
            {
                try { onClick?.Invoke(); } catch { }
            });
            parent.AddChild(btn);
            return btn;
        }

        private void DisposeQuickBar()
        {
            try
            {
                if (_quickBar != null && !_quickBar.isDisposed)
                {
                    _quickBar.RemoveFromParent();
                    _quickBar.Dispose();
                }
            }
            catch { }
            _quickBar = null;
            _quickBarPlate = null;
            _quickCreateBtn = null;
            _quickCreatePlate = null;
            _quickCreateLabel = null;
            _quickCycleBtn = null;
            _quickCyclePlate = null;
            _quickCycleLabel = null;
            _quickSaveBtn = null;
            _quickSavePlate = null;
            _quickSaveLabel = null;
            _quickNoBotBtn = null;
            _quickNoBotPlate = null;
            _quickNoBotLabel = null;
            _lastQuickBarKey = "";
        }

        // ============================================================
        // Capture & One-Click Quick Create Execution
        // ============================================================

        private RoomQuickPreset TryCaptureCurrentFormOrRoom(string customName)
        {
            // 1. If currently on Create Room screen, capture exact live form values
            if (_attachedCreateSetting != null && !_attachedCreateSetting.isDisposed)
            {
                RoomQuickPreset fromCreate = CaptureFromRoomSetting(_attachedCreateSetting, GetCurrentRoomListMode(), customName);
                if (fromCreate != null) return fromCreate;
            }
            // 2. Otherwise if currently in a Wait Room, capture live RoomInfo
            if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
            {
                RoomInfo info = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
                if (info != null && info.MapId > 0 && info.MapType > 0)
                {
                    return new RoomQuickPreset
                    {
                        Name = customName ?? "",
                        Mode = info.MapType,
                        MapId = info.MapId,
                        Difficulty = info.Difficulty,
                        ThinkTimeIndex = 0,
                        TimePlan = info.TimePlan > 0 ? info.TimePlan : 2,
                        UpgradeIndex = 0,
                        UpgradePlan = info.UpgradePlan > 0 ? info.UpgradePlan : 1,
                        GameSpeedIndex = 0,
                        SpeedType = info.speedType > 0 ? info.speedType : 2,
                        RoomLabelIndex = 0,
                        SkipStory = false,
                        Password = RoomRecordPolicy.SanitizePassword(info.Pwd ?? ""),
                        NoBot = _noBotEnabled
                    };
                }
            }
            return null;
        }

        private RoomQuickPreset CaptureFromRoomSetting(UICom_RoomSetting settings, int mode, string customName)
        {
            if (settings == null || settings.isDisposed) return null;
            int mapId = settings.GetCurrentMap();
            if (mode <= 0 || mapId <= 0) return null;

            return new RoomQuickPreset
            {
                Name = customName ?? "",
                Mode = mode,
                MapId = mapId,
                Difficulty = settings.GetCurrentDifficultyIndex(),
                ThinkTimeIndex = ReadItemDataIndex(settings, FieldRoomSettingThinkItem),
                TimePlan = settings.GetCurrentThinkTime(),
                UpgradeIndex = ReadItemDataIndex(settings, FieldRoomSettingUpgradeItem),
                UpgradePlan = settings.GetCurrentCondition(),
                GameSpeedIndex = ReadItemDataIndex(settings, FieldRoomSettingSpeedItem),
                SpeedType = settings.GetCurrentGameSpeed(),
                RoomLabelIndex = settings.GetRoomLabelIndex(),
                SkipStory = settings.GetSkipStoryStatus(),
                Password = RoomRecordPolicy.SanitizePassword(settings.txtField_PSW != null ? settings.txtField_PSW.text : ""),
                NoBot = _noBotEnabled
            };
        }

        private bool ExecuteQuickCreate(RoomQuickPreset preset)
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    ShowToast("游戏尚未初始化完成，暂无法建房");
                    return false;
                }
                var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                RoomLogic room = logic?.room;
                if (room == null || logic.account == null)
                {
                    ShowToast("请先登录进入大厅后再使用一键建房");
                    return false;
                }
                if (room.curRoomInfo != null || room.IsInRoom)
                {
                    ShowToast("当前已在房间中，请先退出当前房间后再一键建房");
                    return false;
                }
                if (logic.match != null && !logic.match.CheckOperateForMatch())
                {
                    ShowToast("当前正在队列匹配中，请先取消匹配");
                    return false;
                }
                if (!logic.account.StartGameLicense())
                {
                    ShowToast("当前账号处于竞技冷却中，暂无法建房");
                    return false;
                }

                // Sync NoBot preference if preset explicitly recorded NoBot
                if (preset.NoBot != _noBotEnabled)
                {
                    SetNoBotEnabled(preset.NoBot, showToast: false);
                }

                string nick = logic.account.GetName() ?? "";
                if (nick.Length > 24) nick = nick.Substring(0, 24);
                string roomName = string.IsNullOrEmpty(nick) ? "星枢房间" : (nick + "的房间");
                if (roomName.Length > 36) roomName = roomName.Substring(0, 36);

                string pwd = RoomRecordPolicy.SanitizePassword(preset.Password);
                int timePlan = preset.TimePlan > 0 ? preset.TimePlan : 2;
                int upgradePlan = preset.UpgradePlan > 0 ? preset.UpgradePlan : (RoomRecordPolicy.IsPveLobbyMode(preset.Mode) ? (preset.Difficulty == 0 ? 5 : 4) : 1);
                int speedType = preset.SpeedType > 0 ? preset.SpeedType : 2;

                room.RequestCreateC2S(
                    roomName,
                    pwd,
                    preset.MapId,
                    0,
                    upgradePlan,
                    timePlan,
                    0UL,
                    speedType,
                    preset.Mode,
                    preset.Difficulty,
                    preset.SkipStory,
                    preset.RoomLabelIndex);

                _lastCreated = preset.Clone();
                _lastRoomListMode = preset.Mode;
                SavePresetsAndMemories();
                TryHydrateDefaultSettingForMode(preset.Mode);
                _statusMessage = "已发起一键建房：" + FormatPresetDisplay(preset);
                ShowToast("正在一键创建：" + FormatPresetShort(preset));
                return true;
            }
            catch (Exception ex)
            {
                ShowToast("一键建房失败：" + ex.Message);
                return false;
            }
        }

        // ============================================================
        // Localized Labels & Helpers
        // ============================================================

        private static int ReadItemDataIndex(UICom_RoomSetting settings, FieldInfo field)
        {
            try
            {
                var item = field?.GetValue(settings) as GObject;
                return item != null && item.data is int idx ? idx : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static int GetCurrentRoomListMode()
        {
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    return SimpleSingletonProvider<GameLogicManager>.inst?.roomList?.mapModeType ?? 0;
                }
            }
            catch { }
            return 0;
        }

        private static bool IsMapPopupItemClick(GObject target)
        {
            GObject cur = target;
            while (cur != null)
            {
                if (cur is UIRoomSetting_Button_Info btn)
                {
                    return btn.type != null && btn.type.selectedIndex == 5
                        && (btn.isLock == null || btn.isLock.selectedIndex == 0)
                        && !btn.grayed && btn.touchable;
                }
                cur = cur.parent;
            }
            return false;
        }

        internal static string ResolveModeLabel(int mode)
        {
            try
            {
                GameModeInfoConfigure cfg = mode.GetGameModeInfoConfigure();
                if (cfg != null && cfg.NameID > 0)
                {
                    string name = cfg.NameID.GetLocal(UIStringType.GameMode);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            catch { }
            switch (mode)
            {
                case 1: return "标准PVP";
                case 4: return "合作挑战";
                case 7: return "捉迷藏";
                case 11: return "幸运星战";
                case 12: return "异变合作";
                default: return "模式#" + mode;
            }
        }

        internal static string ResolveMapLabel(int mapId)
        {
            try
            {
                MapInfoConfigure cfg = null;
                if (StaticConfigure.Map?.InfoDict != null) StaticConfigure.Map.InfoDict.TryGetValue(mapId, out cfg);
                if (cfg == null) cfg = mapId.GetMapDataConfigure();
                if (cfg != null && cfg.MapName > 0)
                {
                    string name = cfg.MapName.GetLocal(UIStringType.Map);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            catch { }
            return mapId > 0 ? ("地图#" + mapId) : "未选地图";
        }

        internal static string ResolveDifficultyLabel(int diff)
        {
            try
            {
                var cfg = diff.GetChoosingTimeLimitDifficultyConfigure();
                if (cfg != null && cfg.DescriptionID > 0)
                {
                    string name = cfg.DescriptionID.GetLocal(UIStringType.ChoosingTimeLimit);
                    if (!string.IsNullOrEmpty(name)) return name;
                }
            }
            catch { }
            switch (diff)
            {
                case 0: return "简单";
                case 1: return "普通";
                case 2: return "噩梦";
                case 3: return "疯狂";
                case 4: return "极限";
                default: return "";
            }
        }

        internal static string FormatPresetDisplay(RoomQuickPreset p)
        {
            return RoomRecordPolicy.FormatPresetLine(
                p,
                p != null ? ResolveModeLabel(p.Mode) : "",
                p != null ? ResolveMapLabel(p.MapId) : "",
                p != null ? ResolveDifficultyLabel(p.Difficulty) : "");
        }

        internal static string FormatPresetShort(RoomQuickPreset p)
        {
            if (p == null) return "未记录";
            string map = ResolveMapLabel(p.MapId);
            string diff = RoomRecordPolicy.IsPveLobbyMode(p.Mode) ? ResolveDifficultyLabel(p.Difficulty) : ResolveModeLabel(p.Mode);
            string pwd = string.IsNullOrEmpty(p.Password) ? "公开" : ("密" + p.Password);
            return string.IsNullOrEmpty(diff) ? $"{map} · {pwd}" : $"{diff}{map} · {pwd}";
        }

        private static void ShowToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    SimpleSingletonProvider<UIManager>.inst?.systemTips?.ShowTips(msg);
                }
            }
            catch { }
        }
    }
}
