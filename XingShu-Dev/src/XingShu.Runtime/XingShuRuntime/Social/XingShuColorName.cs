using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Client-side dynamic gradient &amp; custom UBB nickname renderer (100% local, zero server packet hacks):
    /// 1) Preserves battle strip UBB truncation repair for other players' server-side [color=...] nicknames.
    /// 2) Mode 0 (动态流光): Smooth 20 FPS TextFormat.gradientColor animation across Scope/Preset/Speed/Styles
    ///    with optional custom alias support, without per-frame text mutation (PR #13 PlayerPanelNames safe).
    /// 3) Mode 1 (自定义炫彩): 4-tier FairyGUI GRoot local renderer (templateVars -> UICom_PlayerInfo compact ->
    ///    UICom_PlayerName full with remark preservation &amp; label width sync -> generic GTextField fallback),
    ///    zero-flicker LateUpdate guard, and clean RestoreAll().
    /// 4) Non-destructive AccountInfoWindow tab ("彩色名字") above the native tabs on the left, opening XingShu Tab 33.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class XingShuColorName : MonoBehaviour
    {
        private sealed class FlowTrackedField
        {
            internal GTextField Field;
            internal bool IsSelf;
            internal bool IsBot;
            internal bool HasSaved;
            internal Color SavedColor;
            internal Color32[] SavedGradient;
            internal bool SavedBold;
            internal bool SavedItalic;
            internal bool SavedUnderline;
            internal bool AppliedGradient;
            internal readonly Color32[] GradientBuf = new Color32[4];
        }

        private sealed class CustomFieldBinding
        {
            internal GTextField Field;
            internal string OriginalText;
            internal string AppliedText;
            internal string VarKey;
            internal string OriginalVarValue;
            internal string AppliedVarValue;
            internal bool OriginalUbb;
            internal int BoundVersion;
            internal bool IsPlayerInfo;
            internal bool IsCardName;
            internal GImage ParentIcon;
            internal float OriginalIconWidth;
            internal bool HasSavedIconWidth;
        }

        private const string ProfileEntryName = "XINGSHU_ColorNameEntry";
        private const int MaxWalkDepth = 12;
        private const double FlowScanIntervalReal = 0.35d;
        private const double CustomScanIntervalReal = 0.15d;
        private const double FrameIntervalReal = 0.05d;
        private const double PruneIntervalReal = 5.0d;
        private const double ProfileCheckIntervalReal = 0.20d;

        private static XingShuColorName _instance;

        private static readonly FieldInfo HeroPlayerDataField =
            typeof(UIRoomHero_Com_Player).GetField("playerData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo PlayerInfoDataField =
            typeof(UICom_PlayerInfo).GetField("_playerData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo AccountInfoCareerField =
            typeof(AccountInfoWindow).GetField("playerCareer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private readonly Dictionary<int, FlowTrackedField> _flowTracked = new Dictionary<int, FlowTrackedField>(16);
        private readonly Dictionary<int, CustomFieldBinding> _customBindings = new Dictionary<int, CustomFieldBinding>(32);
        private readonly List<int> _removeIds = new List<int>(16);
        private readonly List<int> _guardKeys = new List<int>(32);
        private readonly List<GObject> _scanQueue = new List<GObject>(256);
        private readonly List<int> _scanDepth = new List<int>(256);
        private readonly HashSet<string> _botPlainNicks = new HashSet<string>(StringComparer.Ordinal);

        private double _nextFlowScanReal;
        private double _nextCustomScanReal;
        private double _nextFrameReal;
        private double _nextPruneReal;
        private double _nextProfileCheckReal;
        private double _phaseAccumulator;
        private double _lastTickReal;
        private int _lastMode = -1;
        private int _lastProfileVersion = -1;
        private bool _lastFlowAliasActive;

        private GComponent _profileEntryHost;
        private GComponent _profileEntryTab;

        public static XingShuColorName Instance => _instance;

        internal static double CurrentPhase01 => _instance != null ? _instance._phaseAccumulator : 0d;

        public static bool IsEnabled
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ColorNameEnabled, XingShuConfigKeys.ColorNameEnabledDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.ColorNameEnabled, value);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static int Mode
        {
            get
            {
                int v = XingShuConfigService.GetInt(XingShuConfigKeys.ColorNameMode, XingShuConfigKeys.ColorNameModeDefault);
                return v == 1 ? 1 : 0;
            }
            set
            {
                XingShuConfigService.SetInt(XingShuConfigKeys.ColorNameMode, value == 1 ? 1 : 0);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static bool ProfileEntryEnabled
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ColorNameProfileEntry, XingShuConfigKeys.ColorNameProfileEntryDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.ColorNameProfileEntry, value);
                XingShuConfigService.Save();
                if (_instance != null)
                {
                    _instance._nextProfileCheckReal = 0d;
                    if (!value) _instance.DisposeProfileEntry();
                }
            }
        }

        internal static int Scope
        {
            get
            {
                int v = XingShuConfigService.GetInt(XingShuConfigKeys.ColorNameScope, XingShuConfigKeys.ColorNameScopeDefault);
                return v == 1 ? 1 : 0;
            }
            set
            {
                XingShuConfigService.SetInt(XingShuConfigKeys.ColorNameScope, value == 1 ? 1 : 0);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static int Preset
        {
            get
            {
                int v = XingShuConfigService.GetInt(XingShuConfigKeys.ColorNamePreset, XingShuConfigKeys.ColorNamePresetDefault);
                if (v < 0 || v >= ColorNamePolicy.PresetNames.Length) return XingShuConfigKeys.ColorNamePresetDefault;
                return v;
            }
            set
            {
                int clamped = Mathf.Clamp(value, 0, ColorNamePolicy.PresetNames.Length - 1);
                XingShuConfigService.SetInt(XingShuConfigKeys.ColorNamePreset, clamped);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static float FlowSpeed
        {
            get => XingShuConfigService.GetFloat(
                XingShuConfigKeys.ColorNameSpeed,
                XingShuConfigKeys.ColorNameSpeedDefault,
                XingShuConfigKeys.ColorNameSpeedMin,
                XingShuConfigKeys.ColorNameSpeedMax);
            set
            {
                float clamped = Mathf.Clamp(value, XingShuConfigKeys.ColorNameSpeedMin, XingShuConfigKeys.ColorNameSpeedMax);
                clamped = (float)Math.Round(clamped, 1);
                XingShuConfigService.SetFloat(XingShuConfigKeys.ColorNameSpeed, clamped, XingShuConfigKeys.ColorNameSpeedMin, XingShuConfigKeys.ColorNameSpeedMax);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static bool IsBold
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ColorNameBold, XingShuConfigKeys.ColorNameBoldDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.ColorNameBold, value);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static bool IsItalic
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ColorNameItalic, XingShuConfigKeys.ColorNameItalicDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.ColorNameItalic, value);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        internal static bool IsUnderline
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.ColorNameUnderline, XingShuConfigKeys.ColorNameUnderlineDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.ColorNameUnderline, value);
                XingShuConfigService.Save();
                OnConfigChanged();
            }
        }

        public static void Install(GameObject host)
        {
            if (host != null && host.GetComponent<XingShuColorName>() == null)
            {
                host.AddComponent<XingShuColorName>();
            }
        }

        internal static void NotifyProfileChanged()
        {
            if (_instance == null) return;
            _instance._nextCustomScanReal = 0d;
            _instance._nextFlowScanReal = 0d;
            _instance._lastProfileVersion = -1;
        }

        private static void OnConfigChanged()
        {
            if (_instance == null) return;
            _instance._nextFlowScanReal = 0d;
            _instance._nextCustomScanReal = 0d;
            _instance._nextFrameReal = 0d;
            _instance._nextProfileCheckReal = 0d;
            if (!IsEnabled)
            {
                _instance.RestoreAll();
            }
        }

        private void Awake()
        {
            if (_instance == null)
            {
                _instance = this;
                _lastTickReal = ThinkingClock.RealSeconds();
            }
            else if (_instance != this)
            {
                Destroy(this);
            }
        }

        private void OnDestroy()
        {
            RestoreAll();
            _flowTracked.Clear();
            _customBindings.Clear();
            if (_instance == this) _instance = null;
        }

        private void LateUpdate()
        {
            if (!LauncherModules.CanLoad(nameof(XingShuColorName)))
            {
                if (_flowTracked.Count > 0 || _customBindings.Count > 0 || _profileEntryTab != null)
                {
                    RestoreAll();
                }
                return;
            }

            double now = ThinkingClock.RealSeconds();
            double dt = Math.Max(0d, Math.Min(0.5d, now - _lastTickReal));
            _lastTickReal = now;

            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance
                ? SimpleSingletonProvider<GameLogicManager>.inst
                : null;
            AccountLogic account = logic?.account;

            SyncActiveAccount(account);

            if (now >= _nextProfileCheckReal)
            {
                _nextProfileCheckReal = now + ProfileCheckIntervalReal;
                TickProfileEntry(account);
            }

            bool enabled = IsEnabled;
            if (!enabled)
            {
                if (_flowTracked.Count > 0) RestoreFlowBindings();
                if (_customBindings.Count > 0) RestoreCustomBindings();
                if (now >= _nextFlowScanReal)
                {
                    _nextFlowScanReal = now + FlowScanIntervalReal;
                    ScanBattleRepairOnly(logic, account);
                }
                return;
            }

            int mode = Mode;
            if (mode != _lastMode)
            {
                _lastMode = mode;
                _lastProfileVersion = -1;
                _nextFlowScanReal = 0d;
                _nextCustomScanReal = 0d;
                if (mode == 0)
                {
                    RestoreCustomBindings();
                }
                else
                {
                    RestoreFlowBindings();
                }
            }

            if (mode == 0)
            {
                TickFlowMode(now, dt, logic, account);
            }
            else
            {
                TickCustomMode(now, account);
            }

            if (now >= _nextPruneReal)
            {
                _nextPruneReal = now + PruneIntervalReal;
                PruneDeadCustomBindings();
            }
        }

        private static void SyncActiveAccount(AccountLogic account)
        {
            long uid = 0L;
            string rawNick = string.Empty;
            if (account != null)
            {
                try
                {
                    var info = account.GetPlayerInfo();
                    if (info != null)
                    {
                        uid = info.Id;
                        rawNick = info.Nick ?? string.Empty;
                    }
                    if (string.IsNullOrEmpty(rawNick))
                    {
                        rawNick = account.GetName() ?? string.Empty;
                    }
                }
                catch { }
            }
            ColorNameProfileStore.SyncActiveAccount(uid, rawNick);
        }

        // =========================================================================
        // Mode 0: Dynamic Flow (20 FPS TextFormat.gradientColor + optional alias)
        // =========================================================================
        private void TickFlowMode(double now, double dt, GameLogicManager logic, AccountLogic account)
        {
            string plainNick = ColorNameProfileStore.ActivePlainNick;
            long activeUid = ColorNameProfileStore.ActiveUid;
            bool hasFlowAlias = ColorNameRenderer.ComposeFlowAlias(
                ColorNameProfileStore.Current,
                plainNick,
                out string aliasFull,
                out string aliasCompact);

            if (hasFlowAlias)
            {
                bool versionChanged = _lastProfileVersion != ColorNameProfileStore.Version || !_lastFlowAliasActive;
                _lastFlowAliasActive = true;
                if (versionChanged)
                {
                    _lastProfileVersion = ColorNameProfileStore.Version;
                    DiffRefreshCustomBindings(activeUid, plainNick, aliasFull, aliasCompact);
                    _nextCustomScanReal = 0d;
                }
                if (_customBindings.Count > 0)
                {
                    GuardCustomBindingsFast(activeUid, plainNick, aliasFull, aliasCompact);
                }
                if (now >= _nextCustomScanReal)
                {
                    _nextCustomScanReal = now + CustomScanIntervalReal;
                    WalkCustomStage(activeUid, plainNick, aliasFull, aliasCompact, account);
                }
            }
            else if (_lastFlowAliasActive || _customBindings.Count > 0)
            {
                _lastFlowAliasActive = false;
                RestoreCustomBindings();
            }

            if (now >= _nextFlowScanReal)
            {
                _nextFlowScanReal = now + FlowScanIntervalReal;
                string aliasPlain = hasFlowAlias ? ColorNamePolicy.StripRichTags(aliasCompact) : string.Empty;
                ScanFlowStageNames(logic, account, plainNick, aliasPlain, hasFlowAlias);
            }

            if (now >= _nextFrameReal)
            {
                _nextFrameReal = now + FrameIntervalReal;
                _phaseAccumulator += dt * Math.Max(0.2d, FlowSpeed) * 0.42d;
                if (_phaseAccumulator >= 1000d) _phaseAccumulator -= 1000d;
                ApplyAnimatedGradients();
            }
        }

        // =========================================================================
        // Mode 1: Custom Styled UBB (4-tier FairyGUI renderer + zero-flicker guard)
        // =========================================================================
        private void TickCustomMode(double now, AccountLogic account)
        {
            long activeUid = ColorNameProfileStore.ActiveUid;
            string plainNick = ColorNameProfileStore.ActivePlainNick;
            bool hasStyle = ColorNameProfileStore.HasActiveCustomStyle;
            string ubbFull = hasStyle ? ColorNameProfileStore.UbbFull : string.Empty;
            string ubbCompact = hasStyle ? ColorNameProfileStore.UbbCompact : string.Empty;

            if (!hasStyle)
            {
                if (_customBindings.Count > 0) RestoreCustomBindings();
                if (now >= _nextCustomScanReal)
                {
                    _nextCustomScanReal = now + FlowScanIntervalReal;
                    WalkBattleRepairOnly(account);
                }
                return;
            }

            bool versionChanged = _lastProfileVersion != ColorNameProfileStore.Version;
            if (versionChanged)
            {
                _lastProfileVersion = ColorNameProfileStore.Version;
                DiffRefreshCustomBindings(activeUid, plainNick, ubbFull, ubbCompact);
                _nextCustomScanReal = 0d;
            }

            if (_customBindings.Count > 0)
            {
                GuardCustomBindingsFast(activeUid, plainNick, ubbFull, ubbCompact);
            }

            if (now >= _nextCustomScanReal)
            {
                _nextCustomScanReal = now + CustomScanIntervalReal;
                WalkCustomStage(activeUid, plainNick, ubbFull, ubbCompact, account);
            }
        }

        // =========================================================================
        // 4-Tier FairyGUI Stage Walk & Zero-Flicker Binding Management
        // =========================================================================
        private void WalkCustomStage(long activeUid, string plainNick, string ubbFull, string ubbCompact, AccountLogic account)
        {
            try
            {
                GRoot root = GRoot.inst;
                if (root == null || root.isDisposed) return;
                WalkRecursive(root, 0, activeUid, plainNick, ubbFull, ubbCompact, account);
            }
            catch { }
        }

        private void WalkRecursive(
            GComponent parent,
            int depth,
            long activeUid,
            string plainNick,
            string ubbFull,
            string ubbCompact,
            AccountLogic account)
        {
            if (parent == null || parent.isDisposed || depth > MaxWalkDepth) return;
            int n = parent.numChildren;
            for (int i = 0; i < n; i++)
            {
                GObject child;
                try { child = parent.GetChildAt(i); }
                catch { continue; }
                if (child == null || child.isDisposed || !child.visible || child is GTextInput) continue;

                string objName = child.name;
                if (!string.IsNullOrEmpty(objName) && objName.StartsWith("XINGSHU_", StringComparison.Ordinal))
                {
                    continue;
                }

                if (child is UIBattleInfo_Button_PlayerInfo battleBtn)
                {
                    RepairOtherBattleButtonIfNeeded(battleBtn, activeUid);
                }

                if (child is GTextField tf)
                {
                    ProcessCustomField(tf, activeUid, plainNick, ubbFull, ubbCompact);
                }

                if (child is GComponent subComp)
                {
                    WalkRecursive(subComp, depth + 1, activeUid, plainNick, ubbFull, ubbCompact, account);
                }
            }
        }

        private void WalkBattleRepairOnly(AccountLogic account)
        {
            GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.hasInstance
                ? SimpleSingletonProvider<GameLogicManager>.inst
                : null;
            ScanBattleRepairOnly(logic, account);
        }

        private void ScanBattleRepairOnly(GameLogicManager logic, AccountLogic account)
        {
            try
            {
                GRoot root = GRoot.inst;
                if (root == null || root.isDisposed) return;

                _scanQueue.Clear();
                _scanDepth.Clear();
                _scanQueue.Add(root);
                _scanDepth.Add(0);

                for (int q = 0; q < _scanQueue.Count && _scanQueue.Count < 768; q++)
                {
                    GObject obj = _scanQueue[q];
                    int depth = _scanDepth[q];
                    if (obj == null || obj.isDisposed) continue;

                    if (obj is UIBattleInfo_Button_PlayerInfo battleBtn)
                    {
                        RepairOtherBattleButtonIfNeeded(battleBtn, 0L);
                    }
                    else if (obj is GTextField tf && IsPlayerNameField(tf))
                    {
                        EnsureUbbForRichText(tf);
                    }

                    if (obj is GComponent comp && depth < MaxWalkDepth)
                    {
                        int n = comp.numChildren;
                        for (int i = 0; i < n && _scanQueue.Count < 768; i++)
                        {
                            GObject child = comp.GetChildAt(i);
                            if (child != null && !child.isDisposed && child.visible)
                            {
                                _scanQueue.Add(child);
                                _scanDepth.Add(depth + 1);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static void RepairOtherBattleButtonIfNeeded(UIBattleInfo_Button_PlayerInfo btn, long skipSelfUid)
        {
            try
            {
                BattlePlayerData bpd = btn.PlayerData;
                UICom_PlayerInfo info = btn.com_player as UICom_PlayerInfo;
                GTextField txt = info != null ? info.txt_PlayerName : null;
                if (bpd == null || bpd.player == null || txt == null || txt.isDisposed) return;
                if (skipSelfUid > 0L && bpd.player.Id == skipSelfUid) return;

                string fullNick = string.Empty;
                try { fullNick = bpd.player.GetNick(true) ?? string.Empty; } catch { }
                if (ColorNamePolicy.ContainsRichTags(fullNick))
                {
                    string repaired = ColorNamePolicy.TruncatePreservingUbb(fullNick, 14);
                    if (!string.IsNullOrEmpty(repaired))
                    {
                        bool wasUbb = txt.UBBEnabled;
                        if (!wasUbb) txt.UBBEnabled = true;
                        if (!string.Equals(txt.text, repaired, StringComparison.Ordinal) || !wasUbb)
                        {
                            txt.text = repaired;
                        }
                    }
                }
            }
            catch { }
        }

        private void ProcessCustomField(GTextField field, long activeUid, string plainNick, string ubbFull, string ubbCompact)
        {
            try
            {
                int key = field.GetHashCode();
                if (_customBindings.TryGetValue(key, out CustomFieldBinding existing)
                    && existing != null
                    && existing.Field == field
                    && existing.BoundVersion == ColorNameProfileStore.Version)
                {
                    if (!string.IsNullOrEmpty(existing.VarKey))
                    {
                        Dictionary<string, string> vars = field.templateVars;
                        if (vars != null
                            && vars.TryGetValue(existing.VarKey, out string curVar)
                            && string.Equals(curVar, existing.AppliedVarValue, StringComparison.Ordinal)
                            && field.UBBEnabled)
                        {
                            return;
                        }
                    }
                    else if (string.Equals(field.text, existing.AppliedText, StringComparison.Ordinal) && field.UBBEnabled)
                    {
                        return;
                    }
                }

                // Tier 1: field.templateVars -> UbbCompact
                if (!string.IsNullOrEmpty(plainNick) && TryProcessTemplateVars(field, key, plainNick, ubbCompact))
                {
                    return;
                }

                string text = field.text;
                if (string.IsNullOrEmpty(text)) return;

                // Tier 2: UICom_PlayerInfo.txt_PlayerName (matched by _playerData.player.Id) -> ALWAYS UbbCompact!
                long infoUid = TryGetPlayerInfoId(field);
                if (infoUid > 0L)
                {
                    if (activeUid > 0L && infoUid == activeUid)
                    {
                        ApplyCustomText(field, key, text, ubbCompact, isPlayerInfo: true, isCardName: false);
                    }
                    return;
                }

                if (string.IsNullOrEmpty(plainNick)) return;

                // Tier 3: UICom_PlayerName child -> preserves [color=...](备注)[/color], TryScrollTextField + image_Icon width
                if (IsPlayerCardName(field))
                {
                    if (TryReplaceCardText(text, plainNick, ubbFull, out string replacedCard))
                    {
                        ApplyCustomText(field, key, text, replacedCard, isPlayerInfo: false, isCardName: true);
                    }
                    return;
                }

                // Tier 4: Generic GTextField fallback -> UbbCompact
                if (TryReplaceGenericText(text, plainNick, ubbCompact, out string replacedGeneric))
                {
                    ApplyCustomText(field, key, text, replacedGeneric, isPlayerInfo: false, isCardName: false);
                }
            }
            catch { }
        }

        private bool TryProcessTemplateVars(GTextField field, int key, string plainNick, string ubbCompact)
        {
            Dictionary<string, string> vars = field.templateVars;
            if (vars == null || vars.Count == 0 || string.IsNullOrEmpty(ubbCompact)) return false;

            string matchedKey = null;
            string origVal = null;
            foreach (var kv in vars)
            {
                if (!string.IsNullOrEmpty(kv.Value) && IsNickMatch(kv.Value, plainNick))
                {
                    matchedKey = kv.Key;
                    origVal = kv.Value;
                    break;
                }
            }
            if (matchedKey == null) return false;

            bool origUbb = field.UBBEnabled;
            if (!origUbb) field.UBBEnabled = true;
            field.SetVar(matchedKey, ubbCompact).FlushVars();

            _customBindings[key] = new CustomFieldBinding
            {
                Field = field,
                VarKey = matchedKey,
                OriginalVarValue = origVal,
                AppliedVarValue = ubbCompact,
                OriginalUbb = origUbb,
                BoundVersion = ColorNameProfileStore.Version,
            };
            return true;
        }

        private void ApplyCustomText(GTextField field, int key, string origText, string newText, bool isPlayerInfo, bool isCardName)
        {
            if (string.IsNullOrEmpty(newText)) return;

            bool hasPrev = _customBindings.TryGetValue(key, out CustomFieldBinding prev) && prev != null && prev.Field == field;
            bool origUbb = hasPrev ? prev.OriginalUbb : field.UBBEnabled;
            string savedOrigText = hasPrev ? prev.OriginalText : origText;

            CustomFieldBinding binding = hasPrev ? prev : new CustomFieldBinding
            {
                Field = field,
                OriginalText = savedOrigText,
                OriginalUbb = origUbb,
            };
            binding.IsPlayerInfo = isPlayerInfo;
            binding.IsCardName = isCardName;
            binding.AppliedText = newText;
            binding.BoundVersion = ColorNameProfileStore.Version;

            WriteCustomFieldText(field, newText, isCardName, binding);
            _customBindings[key] = binding;
        }

        private static void WriteCustomFieldText(GTextField field, string newText, bool isCardName, CustomFieldBinding binding)
        {
            bool wasUbb = field.UBBEnabled;
            // CRITICAL (PR #13 & FairyGUI): ALWAYS set UBBEnabled = true BEFORE writing field.text!
            if (!wasUbb)
            {
                field.UBBEnabled = true;
            }
            if (string.Equals(field.text, newText, StringComparison.Ordinal) && wasUbb)
            {
                return;
            }

            if (isCardName)
            {
                field.TryScrollTextField(newText, AlignType.Left);
                AdjustParentLabelWidth(field, binding);
            }
            else
            {
                field.text = newText;
            }
        }

        private void DiffRefreshCustomBindings(long activeUid, string plainNick, string ubbFull, string ubbCompact)
        {
            _removeIds.Clear();
            foreach (var kv in _customBindings)
            {
                CustomFieldBinding b = kv.Value;
                if (b == null || b.Field == null || b.Field.isDisposed)
                {
                    _removeIds.Add(kv.Key);
                    continue;
                }
                try
                {
                    if (!string.IsNullOrEmpty(b.VarKey))
                    {
                        if (!string.IsNullOrEmpty(ubbCompact) && !string.IsNullOrEmpty(plainNick) && IsNickMatch(b.OriginalVarValue, plainNick))
                        {
                            b.BoundVersion = ColorNameProfileStore.Version;
                            if (!string.Equals(ubbCompact, b.AppliedVarValue, StringComparison.Ordinal) || !b.Field.UBBEnabled)
                            {
                                b.AppliedVarValue = ubbCompact;
                                if (!b.Field.UBBEnabled) b.Field.UBBEnabled = true;
                                b.Field.SetVar(b.VarKey, ubbCompact).FlushVars();
                            }
                        }
                        else
                        {
                            RestoreCustomBinding(b);
                            _removeIds.Add(kv.Key);
                        }
                        continue;
                    }

                    string target = ComputeTargetForBinding(b, activeUid, plainNick, ubbFull, ubbCompact);
                    if (string.IsNullOrEmpty(target))
                    {
                        RestoreCustomBinding(b);
                        _removeIds.Add(kv.Key);
                        continue;
                    }

                    b.BoundVersion = ColorNameProfileStore.Version;
                    if (!string.Equals(target, b.AppliedText, StringComparison.Ordinal)
                        || !string.Equals(b.Field.text, target, StringComparison.Ordinal)
                        || !b.Field.UBBEnabled)
                    {
                        b.AppliedText = target;
                        WriteCustomFieldText(b.Field, target, b.IsCardName, b);
                    }
                }
                catch
                {
                    _removeIds.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeIds.Count; i++)
            {
                _customBindings.Remove(_removeIds[i]);
            }
            _removeIds.Clear();
        }

        private void GuardCustomBindingsFast(long activeUid, string plainNick, string ubbFull, string ubbCompact)
        {
            _guardKeys.Clear();
            foreach (var kv in _customBindings)
            {
                _guardKeys.Add(kv.Key);
            }

            for (int i = 0; i < _guardKeys.Count; i++)
            {
                int key = _guardKeys[i];
                if (!_customBindings.TryGetValue(key, out CustomFieldBinding b)
                    || b == null
                    || b.Field == null
                    || b.Field.isDisposed)
                {
                    continue;
                }

                try
                {
                    if (!b.Field.visible) continue;

                    if (!string.IsNullOrEmpty(b.VarKey))
                    {
                        Dictionary<string, string> vars = b.Field.templateVars;
                        if (vars != null
                            && vars.TryGetValue(b.VarKey, out string curVal)
                            && !string.Equals(curVal, b.AppliedVarValue, StringComparison.Ordinal))
                        {
                            if (!string.IsNullOrEmpty(plainNick) && IsNickMatch(curVal, plainNick))
                            {
                                b.OriginalVarValue = curVal;
                                b.AppliedVarValue = ubbCompact;
                                b.BoundVersion = ColorNameProfileStore.Version;
                                if (!b.Field.UBBEnabled) b.Field.UBBEnabled = true;
                                b.Field.SetVar(b.VarKey, ubbCompact).FlushVars();
                            }
                            else
                            {
                                _customBindings.Remove(key);
                            }
                        }
                        continue;
                    }

                    string curText = b.Field.text;
                    if (string.Equals(curText, b.AppliedText, StringComparison.Ordinal) && b.Field.UBBEnabled)
                    {
                        continue;
                    }

                    if (b.IsPlayerInfo)
                    {
                        long infoUid = TryGetPlayerInfoId(b.Field);
                        if (infoUid > 0L && infoUid == activeUid && !string.IsNullOrEmpty(ubbCompact))
                        {
                            b.OriginalText = curText;
                            b.AppliedText = ubbCompact;
                            b.BoundVersion = ColorNameProfileStore.Version;
                            WriteCustomFieldText(b.Field, ubbCompact, isCardName: false, b);
                        }
                        else
                        {
                            _customBindings.Remove(key);
                        }
                    }
                    else if (string.IsNullOrEmpty(curText) || string.IsNullOrEmpty(plainNick))
                    {
                        _customBindings.Remove(key);
                    }
                    else if (b.IsCardName)
                    {
                        if (TryReplaceCardText(curText, plainNick, ubbFull, out string replacedCard))
                        {
                            b.OriginalText = curText;
                            b.AppliedText = replacedCard;
                            b.BoundVersion = ColorNameProfileStore.Version;
                            WriteCustomFieldText(b.Field, replacedCard, isCardName: true, b);
                        }
                        else
                        {
                            _customBindings.Remove(key);
                        }
                    }
                    else if (TryReplaceGenericText(curText, plainNick, ubbCompact, out string replacedGen))
                    {
                        b.OriginalText = curText;
                        b.AppliedText = replacedGen;
                        b.BoundVersion = ColorNameProfileStore.Version;
                        WriteCustomFieldText(b.Field, replacedGen, isCardName: false, b);
                    }
                    else
                    {
                        _customBindings.Remove(key);
                    }
                }
                catch { }
            }
        }

        private static string ComputeTargetForBinding(
            CustomFieldBinding b,
            long activeUid,
            string plainNick,
            string ubbFull,
            string ubbCompact)
        {
            if (b.IsPlayerInfo)
            {
                long infoUid = TryGetPlayerInfoId(b.Field);
                if (infoUid > 0L && infoUid == activeUid) return ubbCompact;
                return null;
            }
            if (string.IsNullOrEmpty(b.OriginalText) || string.IsNullOrEmpty(plainNick)) return null;
            if (b.IsCardName)
            {
                return TryReplaceCardText(b.OriginalText, plainNick, ubbFull, out string replacedCard) ? replacedCard : null;
            }
            return TryReplaceGenericText(b.OriginalText, plainNick, ubbCompact, out string replacedGeneric) ? replacedGeneric : null;
        }

        private static bool IsNickMatch(string candidate, string plainNick)
        {
            if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(plainNick)) return false;
            if (string.Equals(candidate, plainNick, StringComparison.Ordinal)) return true;
            if (ColorNamePolicy.ContainsRichTags(candidate))
            {
                return string.Equals(ColorNamePolicy.StripRichTags(candidate), plainNick, StringComparison.Ordinal);
            }
            return false;
        }

        private static bool TryReplaceCardText(string text, string plainNick, string ubbFull, out string replaced)
        {
            replaced = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(plainNick) || string.IsNullOrEmpty(ubbFull)) return false;

            // Check remark prefix first: "[color=...](备注)[/color]<nick>"
            int remarkEnd = text.IndexOf(")[/color]", StringComparison.Ordinal);
            if (remarkEnd > 0)
            {
                string suffix = text.Substring(remarkEnd + 9);
                if (IsNickMatch(suffix, plainNick))
                {
                    replaced = text.Substring(0, remarkEnd + 9) + ubbFull;
                    return true;
                }
            }

            if (IsNickMatch(text, plainNick))
            {
                replaced = ubbFull;
                return true;
            }
            return false;
        }

        private static bool TryReplaceGenericText(string text, string plainNick, string ubbCompact, out string replaced)
        {
            replaced = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(plainNick) || string.IsNullOrEmpty(ubbCompact)) return false;

            if (string.Equals(text, plainNick, StringComparison.Ordinal))
            {
                replaced = ubbCompact;
                return true;
            }

            if (text.IndexOf(ubbCompact, StringComparison.Ordinal) >= 0) return false;

            if (ReplaceColorWrapped(text, plainNick, ubbCompact, out string colorReplaced))
            {
                replaced = colorReplaced;
                return true;
            }

            if (plainNick.Length >= 2 && text.IndexOf(plainNick, StringComparison.Ordinal) >= 0)
            {
                string subReplaced = ReplaceOutsideTags(text, plainNick, ubbCompact);
                if (!string.Equals(subReplaced, text, StringComparison.Ordinal))
                {
                    replaced = subReplaced;
                    return true;
                }
            }

            return false;
        }

        private static bool ReplaceColorWrapped(string text, string nick, string replacement, out string result)
        {
            result = text;
            int pos = 0;
            bool changed = false;
            StringBuilder sb = null;
            while (true)
            {
                int start = text.IndexOf("[color=", pos, StringComparison.OrdinalIgnoreCase);
                if (start < 0) break;
                int close = text.IndexOf(']', start + 7);
                if (close < 0) break;
                int bodyStart = close + 1;
                if (bodyStart + nick.Length + 8 <= text.Length
                    && string.Compare(text, bodyStart, nick, 0, nick.Length, StringComparison.Ordinal) == 0
                    && string.Compare(text, bodyStart + nick.Length, "[/color]", 0, 8, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    if (sb == null) sb = new StringBuilder(text.Length + replacement.Length);
                    sb.Append(text, pos, start - pos);
                    sb.Append(replacement);
                    pos = bodyStart + nick.Length + 8;
                    changed = true;
                }
                else
                {
                    pos = close + 1;
                }
            }
            if (!changed) return false;
            sb.Append(text, pos, text.Length - pos);
            result = sb.ToString();
            return true;
        }

        private static string ReplaceOutsideTags(string text, string needle, string replacement)
        {
            var sb = new StringBuilder(text.Length + replacement.Length);
            bool inTag = false;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '[')
                {
                    inTag = true;
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (c == ']')
                {
                    inTag = false;
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (!inTag
                    && i + needle.Length <= text.Length
                    && string.Compare(text, i, needle, 0, needle.Length, StringComparison.Ordinal) == 0)
                {
                    sb.Append(replacement);
                    i += needle.Length;
                }
                else
                {
                    sb.Append(c);
                    i++;
                }
            }
            return sb.ToString();
        }

        private static bool IsPlayerCardName(GTextField field)
        {
            try
            {
                GComponent parent = field.parent;
                if (parent is UICom_PlayerName) return true;
                if (parent != null && parent.GetType().Name.IndexOf("PlayerName", StringComparison.Ordinal) >= 0) return true;
            }
            catch { }
            return false;
        }

        private static void AdjustParentLabelWidth(GTextField field, CustomFieldBinding binding)
        {
            try
            {
                GComponent parent = field.parent;
                GComponent grandParent = parent != null ? parent.parent : null;
                UICom_PlayerLabel lbl = grandParent as UICom_PlayerLabel;
                if (lbl != null && lbl.image_Icon != null && !lbl.image_Icon.isDisposed)
                {
                    if (binding != null && !binding.HasSavedIconWidth)
                    {
                        binding.ParentIcon = lbl.image_Icon;
                        binding.OriginalIconWidth = lbl.image_Icon.width;
                        binding.HasSavedIconWidth = true;
                    }
                    float w = field.width;
                    if (w > 0f)
                    {
                        lbl.image_Icon.width = Mathf.Clamp(60f + w, 60f, 530f);
                    }
                }
            }
            catch { }
        }

        private static long TryGetPlayerInfoId(GTextField field)
        {
            try
            {
                if (field.name != "txt_PlayerName") return 0L;
                GObject cur = field.parent;
                for (int i = 0; i < 3 && cur != null; i++)
                {
                    if (cur is UICom_PlayerInfo info)
                    {
                        BattlePlayerData bpd = PlayerInfoDataField != null
                            ? PlayerInfoDataField.GetValue(info) as BattlePlayerData
                            : null;
                        return bpd?.player != null ? bpd.player.Id : 0L;
                    }
                    cur = cur.parent;
                }
            }
            catch { }
            return 0L;
        }

        // =========================================================================
        // Mode 0 Flow Field Registration & Animation (TextFormat.gradientColor)
        // =========================================================================
        private void ScanFlowStageNames(GameLogicManager logic, AccountLogic account, string localPlainNick, string aliasPlainNick, bool hasFlowAlias)
        {
            try
            {
                GRoot root = GRoot.inst;
                if (root == null || root.isDisposed) return;

                _botPlainNicks.Clear();
                RoomInfo room = logic?.room?.curRoomInfo;
                if (room?.Players != null)
                {
                    for (int i = 0; i < room.Players.Count; i++)
                    {
                        RoomPlayer rp = room.Players[i];
                        if (rp != null && rp.IsBot)
                        {
                            try
                            {
                                string bn = ColorNamePolicy.StripRichTags(rp.GetNick(false) ?? string.Empty);
                                if (!string.IsNullOrEmpty(bn)) _botPlainNicks.Add(bn);
                            }
                            catch { }
                        }
                    }
                }

                _scanQueue.Clear();
                _scanDepth.Clear();
                _scanQueue.Add(root);
                _scanDepth.Add(0);

                for (int q = 0; q < _scanQueue.Count && _scanQueue.Count < 768; q++)
                {
                    GObject obj = _scanQueue[q];
                    int depth = _scanDepth[q];
                    if (obj == null || obj.isDisposed) continue;

                    if (obj is UIBattleInfo_Button_PlayerInfo battleBtn)
                    {
                        InspectFlowBattlePlayerButton(battleBtn, account, hasFlowAlias);
                    }
                    else if (obj is UIRoomPlayer_Com_PlayerLabel roomCard)
                    {
                        InspectFlowRoomWaitCard(roomCard, account);
                    }
                    else if (obj is UIRoomHero_Com_Player heroCard)
                    {
                        InspectFlowHeroSelectCard(heroCard, account);
                    }
                    else if (obj is UICom_PlayerLabel playerLabel)
                    {
                        InspectFlowGenericPlayerLabel(playerLabel, localPlainNick, aliasPlainNick);
                    }
                    else if (obj is GTextField tf && IsPlayerNameField(tf))
                    {
                        EnsureUbbForRichText(tf);
                    }

                    if (obj is GComponent comp && depth < MaxWalkDepth)
                    {
                        int n = comp.numChildren;
                        for (int i = 0; i < n && _scanQueue.Count < 768; i++)
                        {
                            GObject child = comp.GetChildAt(i);
                            if (child != null && !child.isDisposed && child.visible)
                            {
                                _scanQueue.Add(child);
                                _scanDepth.Add(depth + 1);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void InspectFlowBattlePlayerButton(UIBattleInfo_Button_PlayerInfo btn, AccountLogic account, bool hasFlowAlias)
        {
            BattlePlayerData bpd = btn.PlayerData;
            UICom_PlayerInfo info = btn.com_player as UICom_PlayerInfo;
            GTextField txt = info != null ? info.txt_PlayerName : null;
            if (bpd == null || bpd.player == null || txt == null || txt.isDisposed) return;

            bool isSelf = account != null && account.IsSelf(bpd.player.Id);
            if (!(isSelf && hasFlowAlias))
            {
                string fullNick = string.Empty;
                try { fullNick = bpd.player.GetNick(true) ?? string.Empty; } catch { }
                if (ColorNamePolicy.ContainsRichTags(fullNick))
                {
                    string repaired = ColorNamePolicy.TruncatePreservingUbb(fullNick, 14);
                    if (!string.IsNullOrEmpty(repaired))
                    {
                        bool wasUbb = txt.UBBEnabled;
                        if (!wasUbb) txt.UBBEnabled = true;
                        if (!string.Equals(txt.text, repaired, StringComparison.Ordinal) || !wasUbb)
                        {
                            txt.text = repaired;
                        }
                    }
                }
            }

            RegisterFlowField(txt, isSelf, bpd.player.IsBot);
        }

        private void InspectFlowRoomWaitCard(UIRoomPlayer_Com_PlayerLabel card, AccountLogic account)
        {
            RoomPlayer rp = card.playerInfo;
            UICom_PlayerLabel lbl = card.com_Label as UICom_PlayerLabel;
            GTextField txt = lbl?.com_Name != null ? lbl.com_Name.txt_PlayerName : null;
            if (rp == null || txt == null || txt.isDisposed) return;

            EnsureUbbForRichText(txt);
            bool isSelf = account != null && account.IsSelf(rp.Id);
            RegisterFlowField(txt, isSelf, rp.IsBot);
        }

        private void InspectFlowHeroSelectCard(UIRoomHero_Com_Player card, AccountLogic account)
        {
            RoomPlayer rp = HeroPlayerDataField != null ? HeroPlayerDataField.GetValue(card) as RoomPlayer : null;
            UICom_PlayerLabel lbl = card.com_PlayerLabel as UICom_PlayerLabel;
            GTextField txt = lbl?.com_Name != null ? lbl.com_Name.txt_PlayerName : null;
            if (rp == null || txt == null || txt.isDisposed) return;

            EnsureUbbForRichText(txt);
            bool isSelf = account != null && account.IsSelf(rp.Id);
            RegisterFlowField(txt, isSelf, rp.IsBot);
        }

        private void InspectFlowGenericPlayerLabel(UICom_PlayerLabel lbl, string localPlainNick, string aliasPlainNick)
        {
            GTextField txt = lbl.com_Name != null ? lbl.com_Name.txt_PlayerName : null;
            if (txt == null || txt.isDisposed) return;
            EnsureUbbForRichText(txt);

            string raw = txt.text;
            if (string.IsNullOrEmpty(raw)) return;
            int id = txt.GetHashCode();
            if (_flowTracked.ContainsKey(id)) return;

            string plain = ColorNamePolicy.StripRichTags(raw);
            if (string.IsNullOrEmpty(plain) || plain == "等待玩家加入..." || plain == "等待玩家") return;

            bool isSelf = (!string.IsNullOrEmpty(localPlainNick) && string.Equals(plain, localPlainNick, StringComparison.Ordinal))
                || (!string.IsNullOrEmpty(aliasPlainNick) && string.Equals(plain, aliasPlainNick, StringComparison.Ordinal));
            bool isBot = _botPlainNicks.Contains(plain) || plain.StartsWith("【Bot", StringComparison.OrdinalIgnoreCase);
            RegisterFlowField(txt, isSelf, isBot);
        }

        private static bool IsPlayerNameField(GTextField tf)
        {
            string n = tf.name;
            return n == "txt_PlayerName" || n == "txt_PlayerNick" || n == "txt_NickName";
        }

        private static void EnsureUbbForRichText(GTextField tf)
        {
            try
            {
                if (tf != null && !tf.isDisposed && !tf.UBBEnabled && ColorNamePolicy.ContainsRichTags(tf.text))
                {
                    tf.UBBEnabled = true;
                }
            }
            catch { }
        }

        private void RegisterFlowField(GTextField field, bool isSelf, bool isBot)
        {
            int key = field.GetHashCode();
            if (!_flowTracked.TryGetValue(key, out FlowTrackedField entry) || entry == null || entry.Field != field)
            {
                entry = new FlowTrackedField
                {
                    Field = field,
                    IsSelf = isSelf,
                    IsBot = isBot,
                };
                _flowTracked[key] = entry;
            }
            else
            {
                entry.IsSelf = isSelf;
                entry.IsBot = isBot;
            }
        }

        private void ApplyAnimatedGradients()
        {
            int scope = Scope;
            int preset = Preset;
            bool wantBold = IsBold;
            bool wantItalic = IsItalic;
            bool wantUnderline = IsUnderline;
            ColorNamePolicy.EvaluatePresetCorners(
                preset,
                _phaseAccumulator,
                out byte r0, out byte g0, out byte b0,
                out byte r1, out byte g1, out byte b1,
                out byte r2, out byte g2, out byte b2,
                out byte r3, out byte g3, out byte b3);

            _removeIds.Clear();
            foreach (var kv in _flowTracked)
            {
                FlowTrackedField entry = kv.Value;
                GTextField tf = entry != null ? entry.Field : null;
                if (tf == null || tf.isDisposed)
                {
                    _removeIds.Add(kv.Key);
                    continue;
                }

                bool visible = tf.onStage && tf.visible;
                bool wantAnim = visible && !entry.IsBot && (scope == 1 || entry.IsSelf);
                if (!wantAnim)
                {
                    if (entry.AppliedGradient)
                    {
                        RestoreFlowEntry(entry);
                    }
                    continue;
                }

                try
                {
                    TextFormat fmt = tf.textFormat;
                    if (fmt == null) continue;
                    if (!entry.HasSaved)
                    {
                        entry.HasSaved = true;
                        entry.SavedColor = fmt.color;
                        entry.SavedGradient = fmt.gradientColor != null ? (Color32[])fmt.gradientColor.Clone() : null;
                        entry.SavedBold = fmt.bold;
                        entry.SavedItalic = fmt.italic;
                        entry.SavedUnderline = fmt.underline;
                    }

                    entry.GradientBuf[0] = new Color32(r0, g0, b0, 255);
                    entry.GradientBuf[1] = new Color32(r1, g1, b1, 255);
                    entry.GradientBuf[2] = new Color32(r2, g2, b2, 255);
                    entry.GradientBuf[3] = new Color32(r3, g3, b3, 255);
                    fmt.gradientColor = entry.GradientBuf;
                    fmt.bold = wantBold || entry.SavedBold;
                    fmt.italic = wantItalic || entry.SavedItalic;
                    fmt.underline = wantUnderline || entry.SavedUnderline;
                    tf.textFormat = fmt;
                    entry.AppliedGradient = true;
                }
                catch { }
            }

            for (int i = 0; i < _removeIds.Count; i++)
            {
                _flowTracked.Remove(_removeIds[i]);
            }
            _removeIds.Clear();
        }

        // =========================================================================
        // Non-Destructive AccountInfoWindow Tab Entry
        // =========================================================================
        private void TickProfileEntry(AccountLogic account)
        {
            if (!IsEnabled || !ProfileEntryEnabled)
            {
                DisposeProfileEntry();
                return;
            }

            try
            {
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.hasInstance
                    ? SimpleSingletonProvider<UIManager>.inst
                    : null;
                AccountInfoWindow accWin = ShownNativeWindows.Find<AccountInfoWindow>(uiMgr);
                if (accWin == null || accWin.isDisposed || !accWin.isShowing)
                {
                    DisposeProfileEntry();
                    return;
                }

                PlayerCareer career = AccountInfoCareerField != null
                    ? AccountInfoCareerField.GetValue(accWin) as PlayerCareer
                    : null;
                if (career == null || account == null || !account.IsSelf(career.playerId))
                {
                    DisposeProfileEntry();
                    return;
                }

                UIAccountInfoWindow uiAcc = accWin.contentPane as UIAccountInfoWindow;
                UIAccountInfo_Com_Main main = uiAcc != null ? uiAcc.com_Main : null;
                GButton custom = main != null ? main.btn_RefreshSkin : null;
                if (custom == null || custom.isDisposed || custom.parent == null || custom.parent.isDisposed)
                {
                    DisposeProfileEntry();
                    return;
                }

                // Not in every game version, and hidden during a match.
                GComponent host = custom.parent;
                GObject guide = host.GetChild("btn_GameProgression");
                if (_profileEntryTab == null || _profileEntryTab.isDisposed || _profileEntryHost != host)
                {
                    DisposeProfileEntry();
                    GObject existing = host.GetChild(ProfileEntryName);
                    if (existing != null && !existing.isDisposed)
                    {
                        existing.Dispose();
                    }

                    _profileEntryHost = host;
                    _profileEntryTab = BuildProfileEntryTab(custom);
                    // Behind the panel, like the native tabs: it covers their straight ends.
                    int behind = host.GetChildIndex(custom);
                    if (guide != null) behind = Math.Min(behind, host.GetChildIndex(guide));
                    host.AddChildAt(_profileEntryTab, behind);
                }

                bool guided = guide != null && guide.visible;
                _profileEntryTab.SetXY(
                    guide != null ? guide.x : custom.x,
                    ColorNamePolicy.EntryTop(guide != null, guided, guide != null ? guide.y : 0f, custom.y));
            }
            catch
            {
                DisposeProfileEntry();
            }
        }

        // Drawn like the native tabs "成长指南" and "自定义": same size, corners, text, press and sound.
        private static GComponent BuildProfileEntryTab(GButton native)
        {
            const float width = 184f, height = 100f, pressed = .95f;
            const int face = 0x00E6CB, ink = 0x000000;
            var tab = new GComponent
            {
                name = ProfileEntryName,
                opaque = true,
                touchable = true,
            };
            tab.SetSize(width, height);
            tab.SetPivot(1f, .5f);

            var canvas = new PanelCanvas(tab);
            PanelMesh mesh = canvas.Mesh;
            mesh.Clear(1f / Mathf.Max(.1f, UIContentScaler.scaleFactor));
            var plate = new PanelBox(1f, 2f, 182f, 95f);
            mesh.RoundRect(plate, 34f, face);
            // The sign of this feature in the XingShu center: a name plate and three colors.
            const float left = 37f, top = 2f, unit = 2.3f;
            void Block(float x, float y, float w, float h, float corner, int color) =>
                mesh.RoundRect(new PanelBox(left + x * unit, top + y * unit, w * unit, h * unit), corner * unit, color);
            Block(2f, 3.4f, 20f, 10f, 2.2f, ink);
            Block(5f, 7f, 5.4f, 2.8f, .6f, face);
            Block(12f, 7f, 7f, 2.8f, .6f, face);
            Block(2f, 16f, 5.6f, 5f, 1.2f, ink);
            Block(9.2f, 16f, 5.6f, 5f, 1.2f, ink);
            Block(16.4f, 16f, 5.6f, 5f, 1.2f, ink);
            canvas.Paint(plate);

            // No font given: the game's own default, as on the native tabs.
            var label = new GTextField
            {
                name = "lbl",
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
            };
            TextFormat format = label.textFormat;
            format.size = 28;
            format.color = PanelParts.Color(ink);
            label.textFormat = format;
            label.SetSize(124f, 43f);
            label.SetXY(5f, 53f);
            label.text = "彩色名字";
            tab.AddChild(label);

            tab.onTouchBegin.Add(ctx =>
            {
                ctx.CaptureTouch();
                if (!native.isDisposed && native.sound > 0) Stage.inst.PlayOneShotSound(native.sound);
                tab.SetScale(pressed, pressed);
            });
            tab.onTouchEnd.Add(() => tab.SetScale(1f, 1f));
            tab.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                try { XingShuUICenter.OpenColorNamePage(); } catch { }
            });
            return tab;
        }

        private void DisposeProfileEntry()
        {
            try
            {
                if (_profileEntryTab != null)
                {
                    if (!_profileEntryTab.isDisposed)
                    {
                        _profileEntryTab.RemoveFromParent();
                        _profileEntryTab.Dispose();
                    }
                    _profileEntryTab = null;
                }
            }
            catch
            {
                _profileEntryTab = null;
            }
            _profileEntryHost = null;
        }

        // =========================================================================
        // Clean RestoreAll() / Restore Helpers
        // =========================================================================
        internal void RestoreAll()
        {
            RestoreFlowBindings();
            RestoreCustomBindings();
            DisposeProfileEntry();
            _lastProfileVersion = -1;
            _lastFlowAliasActive = false;
        }

        private void RestoreFlowBindings()
        {
            if (_flowTracked.Count == 0) return;
            _removeIds.Clear();
            foreach (var kv in _flowTracked)
            {
                FlowTrackedField entry = kv.Value;
                if (entry == null || entry.Field == null || entry.Field.isDisposed)
                {
                    _removeIds.Add(kv.Key);
                    continue;
                }
                if (entry.AppliedGradient)
                {
                    RestoreFlowEntry(entry);
                }
            }
            for (int i = 0; i < _removeIds.Count; i++)
            {
                _flowTracked.Remove(_removeIds[i]);
            }
            _removeIds.Clear();
        }

        private static void RestoreFlowEntry(FlowTrackedField entry)
        {
            try
            {
                TextFormat fmt = entry.Field.textFormat;
                if (fmt != null && entry.HasSaved)
                {
                    fmt.color = entry.SavedColor;
                    fmt.gradientColor = entry.SavedGradient != null ? (Color32[])entry.SavedGradient.Clone() : null;
                    fmt.bold = entry.SavedBold;
                    fmt.italic = entry.SavedItalic;
                    fmt.underline = entry.SavedUnderline;
                    entry.Field.textFormat = fmt;
                }
            }
            catch { }
            entry.AppliedGradient = false;
        }

        private void RestoreCustomBindings()
        {
            if (_customBindings.Count == 0) return;
            try
            {
                foreach (var kv in _customBindings)
                {
                    RestoreCustomBinding(kv.Value);
                }
            }
            catch { }
            _customBindings.Clear();
        }

        private static void RestoreCustomBinding(CustomFieldBinding b)
        {
            if (b == null || b.Field == null || b.Field.isDisposed) return;
            try
            {
                if (!string.IsNullOrEmpty(b.VarKey))
                {
                    Dictionary<string, string> vars = b.Field.templateVars;
                    if (vars != null
                        && vars.TryGetValue(b.VarKey, out string curVal)
                        && string.Equals(curVal, b.AppliedVarValue, StringComparison.Ordinal))
                    {
                        b.Field.UBBEnabled = b.OriginalUbb;
                        b.Field.SetVar(b.VarKey, b.OriginalVarValue ?? string.Empty).FlushVars();
                    }
                }
                else if (string.Equals(b.Field.text, b.AppliedText, StringComparison.Ordinal))
                {
                    b.Field.UBBEnabled = b.OriginalUbb;
                    if (b.IsCardName)
                    {
                        b.Field.TryScrollTextField(b.OriginalText ?? string.Empty, AlignType.Left);
                        if (b.HasSavedIconWidth && b.ParentIcon != null && !b.ParentIcon.isDisposed)
                        {
                            b.ParentIcon.width = b.OriginalIconWidth;
                        }
                    }
                    else
                    {
                        b.Field.text = b.OriginalText ?? string.Empty;
                    }
                }
            }
            catch { }
        }

        private void PruneDeadCustomBindings()
        {
            if (_customBindings.Count == 0) return;
            _removeIds.Clear();
            foreach (var kv in _customBindings)
            {
                CustomFieldBinding b = kv.Value;
                if (b == null || b.Field == null || b.Field.isDisposed)
                {
                    _removeIds.Add(kv.Key);
                }
            }
            for (int i = 0; i < _removeIds.Count; i++)
            {
                _customBindings.Remove(_removeIds[i]);
            }
            _removeIds.Clear();
        }
    }
}
