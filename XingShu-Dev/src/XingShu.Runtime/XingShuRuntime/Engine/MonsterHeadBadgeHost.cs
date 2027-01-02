using System;
using System.Collections.Generic;
using System.Text;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.CameraPort;
using XingShuRuntime.UI;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Engine
{
    /// <summary>
    /// Built-in MODs hand over values, drawn by <see cref="MonsterBadgeView"/>. Plugin providers
    /// retain their two ordered markup lines and never need to know about native icon layout.
    /// </summary>
    // After FairyGUI has been through the stage and the camera has moved (both 100): the game
    // places its plates on that way. Before the hero plates (110) and the spawn labels (120),
    // which keep clear of them.
    [DefaultExecutionOrder(105)]
    public sealed class MonsterHeadBadgeHost : MonoBehaviour
    {
        // How much is drawn in one frame, in corners of shapes. One plate has five to nine thousand,
        // and all of them appear at once when a match begins.
        private const int MostWork = 1400;
        // A finger that moves farther than this, in units, has not been put down to read.
        private const float Still = 10f;
        // How long a plate is left alone after something about it went wrong.
        private const float PauseSeconds = 3f;

        private sealed class ProviderEntry
        {
            public string Id;
            public int Order;
            public MonsterHeadBadgeProvider Provider;
            public bool FoldWithBoard;
            public Contribute BuiltIn;
        }

        internal delegate void Contribute(BattlePlayerData monster, ref MonsterBadgeModel model);

        private static readonly object Sync = new object();
        private static readonly List<ProviderEntry> Providers = new List<ProviderEntry>();
        private static MonsterHeadBadgeHost _instance;
        private static ProviderEntry[] _snapshot;

        private static readonly MonsterBadgePlacement _placement = new MonsterBadgePlacement();
        private static readonly List<PanelBox> _slips = new List<PanelBox>();
        private static readonly List<PlateBox> _names = new List<PlateBox>();
        private static int _placementFrame = -1;
        private static readonly List<Rect> _rowParts = new List<Rect>(32);
        private readonly MonsterHudToggle _toggle = new MonsterHudToggle();
        internal static bool HintsCollapsed => _instance != null && _instance.isActiveAndEnabled && _instance._toggle.Collapsed;
        // The toggle runs before the plates. Remember a visible opted-in segment
        // from the last pass, not just a registration whose provider may return null.
        private bool _pluginHints;
        internal static bool HasPluginHints => _instance != null && _instance._pluginHints;

        // The plates that are on the screen in this frame, in the order in which the game goes
        // through them: that decides which of two at the same height it pushes up.
        private readonly List<(BattlePlayerData Monster, PlateBox Name, MonsterBadgeView View)> _active =
            new List<(BattlePlayerData, PlateBox, MonsterBadgeView)>(16);

        // Only offset the rendered panel. The game's camera interpolation and
        // overlap pass must keep seeing its own logical GObject.x and y.
        private readonly List<(UICom_AttrInfo Panel, Vector2 Before, Vector2 After, Vector2 Target)> _edgeShifts =
            new List<(UICom_AttrInfo, Vector2, Vector2, Vector2)>(16);

        private readonly Dictionary<GTextField, MonsterBadgeView> _visuals = new Dictionary<GTextField, MonsterBadgeView>();
        private readonly List<GTextField> _remove = new List<GTextField>();
        private readonly BadgeStands _stands = new BadgeStands();
        // Each of them is heard once a minute.
        private readonly PanelGuard _guard = new PanelGuard("monster plates"), _plateGuard = new PanelGuard("monster plate"),
            _markGuard = new PanelGuard("monster marks"), _tipGuard = new PanelGuard("monster tips");
        private Stage _stage;
        // The last frame in which FairyGUI has begun its way through the stage.
        private int _stageFrame = -1;
        private bool _noStage, _early, _pressed, _dragged;
        private Vector2 _pressedAt;
        private readonly StringBuilder _topRow = new StringBuilder(96);
        private readonly StringBuilder _botRow = new StringBuilder(96);
        private readonly StringBuilder _hints = new StringBuilder(96);
        private readonly StringBuilder _sb = new StringBuilder(160);
        public static void RegisterProvider(string providerId, int order, MonsterHeadBadgeProvider provider) =>
            Register(providerId, order, provider, null);

        internal static void RegisterBuiltIn(string providerId, int order, Contribute provider) =>
            Register(providerId, order, null, provider);

        private static void Register(string id, int order, MonsterHeadBadgeProvider provider, Contribute builtIn)
        {
            if (string.IsNullOrEmpty(id) || (provider == null && builtIn == null)) return;
            lock (Sync)
            {
                Providers.RemoveAll(p => string.Equals(p.Id, id, StringComparison.Ordinal));
                Providers.Add(new ProviderEntry
                {
                    Id = id, Order = order, Provider = provider, BuiltIn = builtIn,
                    // SDK 1.4 opt-in. Older hosts understand the same provider as a normal badge.
                    FoldWithBoard = provider != null && id.StartsWith("xingshu:fold:1:", StringComparison.Ordinal)
                });
                SortProvidersLocked();
                _snapshot = null;
                EnsureHostIfReady();
            }
        }

        public static void UnregisterProvider(string providerId)
        {
            UnregisterProviderIfMatch(providerId, null);
        }

        internal static void UnregisterProviderIfMatch(string providerId, MonsterHeadBadgeProvider expected)
        {
            if (string.IsNullOrEmpty(providerId)) return;
            lock (Sync)
            {
                for (int i = Providers.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(Providers[i].Id, providerId, StringComparison.Ordinal)
                        && (expected == null || ReferenceEquals(Providers[i].Provider, expected)))
                    {
                        Providers.RemoveAt(i);
                        _snapshot = null;
                    }
                }
            }
        }

        public static int ProviderCount
        {
            get
            {
                lock (Sync) return Providers.Count;
            }
        }

        internal static void Install(GameObject host)
        {
            if (host == null || _instance != null) return;
            if (host.GetComponent<MonsterHeadBadgeHost>() == null)
            {
                _instance = host.AddComponent<MonsterHeadBadgeHost>();
            }
        }

        private static void EnsureHostIfReady()
        {
            if (_instance != null) return;
            try
            {
                GameObject host = XingShu.Runtime.XingShuRuntimeHost.Instance != null
                    ? XingShu.Runtime.XingShuRuntimeHost.Instance.HostObject
                    : null;
                if (host != null && host.GetComponent<MonsterHeadBadgeHost>() == null)
                {
                    _instance = host.AddComponent<MonsterHeadBadgeHost>();
                }
            }
            catch
            {
            }
        }

        private static void SortProvidersLocked()
        {
            Providers.Sort((a, b) =>
            {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Id, b.Id);
            });
        }

        private void Awake()
        {
            _instance = this;
            if (GetComponent<LateTextKeeper>() == null) gameObject.AddComponent<LateTextKeeper>();
        }

        private void OnDisable()
        {
            _pluginHints = false;
            if (_stage != null) LeaveStage();
            PutBack();
            _toggle.LeaveBoard();
            DisposeAllVisuals();
        }

        private void OnDestroy()
        {
            OnDisable();
            if (_instance == this) _instance = null;
        }

        // StageEngine.LateUpdate looks for what was clicked, and then the game places its plates.
        // Last frame's offset has to be gone in between: a plate is hit where it is seen, and the
        // game measures from where it has put it itself.
        private void Update()
        {
            if (_stage != null && _stage != Stage.inst) LeaveStage();
            if (_stage == null && !_noStage) FollowStage();
            if (_stage == null) PutBack();
        }

        private void FollowStage()
        {
            try
            {
                JoinStage();
            }
            catch (Exception)
            {
                // No such event in this version: then clicks are off by what a plate is moved.
                _noStage = true;
            }
        }

        private void JoinStage()
        {
            Stage stage = Stage.inst;
            if (stage == null) return;
            stage.beforeUpdate += BeforeStage;
            stage.afterUpdate += AfterStage;
            _stage = stage;
        }

        private void LeaveStage()
        {
            _stage.beforeUpdate -= BeforeStage;
            _stage.afterUpdate -= AfterStage;
            _stage = null;
            _early = false;
        }

        private void BeforeStage()
        {
            _stageFrame = Time.frameCount;
            PutBack();
        }

        // Only if the order at the top of this class has not been respected: our turn came before
        // that of the stage, and nothing was in its place yet.
        private void AfterStage()
        {
            if (!_early) return;
            _early = false;
            Tick();
        }

        // The whole interface waits for this, so it must not fail.
        private void PutBack()
        {
            try
            {
                RestoreEdges();
            }
            catch (Exception ex)
            {
                _edgeShifts.Clear();
                _guard.Report(ex);
            }
        }

        private void LateUpdate()
        {
            _early = _stage != null && _stageFrame != Time.frameCount;
            if (!_early) Tick();
        }

        private void Tick()
        {
            if (!_guard.Ready) return;
            try
            {
                // Usually there are none left.
                RestoreEdges();
                if (!SimpleSingletonProvider<SceneManager>.hasInstance ||
                    SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
                    SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle ||
                    !SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    _pluginHints = false;
                    _toggle.LeaveBoard();
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }

                var logic = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = logic?.battle;
                var players = battle?.PlayerDatas;
                if (players == null)
                {
                    _pluginHints = false;
                    _toggle.LeaveBoard();
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }

                bool covered = BadgesCovered();
                _toggle.Refresh(logic, covered);
                ProviderEntry[] snapshot;
                lock (Sync)
                    snapshot = _snapshot ?? (_snapshot = Providers.ToArray());
                // Preserve the eye through menus and the first frame after reopening.
                // Only an open, uncovered plate pass can tell us if a hint is still active.
                if ((!covered && !_toggle.Collapsed) || snapshot.Length == 0) _pluginHints = false;
                if (snapshot.Length == 0)
                {
                    if (_visuals.Count > 0) DisposeAllVisuals();
                    return;
                }
                if (covered)
                {
                    foreach (var visual in _visuals.Values) visual.Hide();
                }

                bool collapsed = _toggle.Collapsed;
                _active.Clear();
                _names.Clear();
                BeginPlacement(battle);
                for (int i = 0; i < players.Count; i++)
                {
                    BattlePlayerData pd = players[i];
                    if (!ReadNativePlate(pd, out var anchor, out var name, out var scale)) continue;
                    MonsterBadgeView view = null;
                    try
                    {
                        view = ViewOf(pd, anchor, pd.CharacterInst.window.Com_AttrInfo, scale);
                        if (Time.unscaledTime < view.Paused)
                        {
                            // Where it has been until then does not matter once it is back.
                            view.SeenInFrame = -1;
                            continue;
                        }
                        view.Measure();
                        // Behind a window nothing is told, but the plates stay where they are.
                        if (!covered) RenderBadge(view, pd, snapshot, collapsed);
                        int at = _active.Count;
                        while (at > 0 && _active[at - 1].View.Place > view.Place) at--;
                        _active.Insert(at, (pd, name, view));
                    }
                    catch (Exception ex)
                    {
                        // One of them must not take the others with it.
                        if (view != null)
                        {
                            view.Hide();
                            view.Paused = Time.unscaledTime + PauseSeconds;
                        }
                        _plateGuard.Report(ex);
                    }
                }

                CleanupUnseen();
                Arrange();
                // Check the final screen positions against the left column, eye and statistics.
                // Reserve the measured footprint even when clipped so other plates do not jump.
                if (!covered && !collapsed && _pluginHints)
                {
                    foreach (var plate in _active)
                    {
                        try { plate.View.ResolveHints(_placement); }
                        catch (Exception ex)
                        {
                            plate.View.Hide();
                            plate.View.Paused = Time.unscaledTime + PauseSeconds;
                            _plateGuard.Report(ex);
                        }
                    }
                }
                foreach (var plate in _active) ReserveNativePlate(plate.Monster, plate.Name, plate.View);
                for (int i = 0, work = 0; i < _active.Count && work < MostWork; i++) work += Draw(_active[i].View);
                if (_tipGuard.Ready) Tell(covered);
            }
            catch (Exception ex)
            {
                // A just-recycled native panel must never retain stale numbers.
                PutBack();
                _pluginHints = false;
                _toggle.LeaveBoard();
                foreach (var visual in _visuals.Values) visual.Hide();
                _guard.Report(ex);
            }
        }

        // What cannot be drawn is missing on its plate, and nothing else is.
        private int Draw(MonsterBadgeView view)
        {
            try
            {
                return view.Draw();
            }
            catch (Exception ex)
            {
                _plateGuard.Report(ex);
                return 0;
            }
        }

        private void Tell(bool covered)
        {
            try
            {
                if (!covered) Hover();
                PanelTip.Tick();
            }
            catch (Exception ex)
            {
                PanelTip.Reset();
                _tipGuard.Report(ex);
            }
        }

        // Asks everybody what there is to tell about a monster.
        private void RenderBadge(MonsterBadgeView view, BattlePlayerData pd, ProviderEntry[] snapshot, bool collapsed)
        {
            var data = new MonsterBadgeModel();
            _topRow.Length = 0;
            _botRow.Length = 0;
            _hints.Length = 0;
            for (int p = 0; p < snapshot.Length; p++)
            {
                string seg = null;
                try
                {
                    if (snapshot[p].BuiltIn != null)
                    {
                        if (!collapsed) snapshot[p].BuiltIn(pd, ref data);
                        continue;
                    }
                    if (collapsed && snapshot[p].FoldWithBoard) continue;
                    seg = snapshot[p].Provider(pd);
                }
                catch (Exception ex)
                {
                    // Only what this one has to say is missing. Nobody would know why.
                    _markGuard.Report(ex);
                    seg = null;
                }
                if (string.IsNullOrEmpty(seg)) continue;
                StringBuilder targetRow = snapshot[p].FoldWithBoard ? _hints :
                    snapshot[p].Order < 10 ? _topRow : _botRow;
                if (targetRow.Length > 0) targetRow.Append(" [color=#B9C9DB]·[/color] ");
                targetRow.Append(seg);
            }

            // Somebody wants to know who acts when. Everything else makes room for that, except what plugins write.
            int turn = MonsterOrderRuntime.TurnOf(pd, out OrderStep step);
            if (turn > 0) data = new MonsterBadgeModel { Avatar = MonsterCooldownRuntime.HeadOf(pd), Turn = turn, Acts = step == OrderStep.Now, Acted = step == OrderStep.Done };

            _sb.Length = 0;
            if (_topRow.Length > 0) _sb.Append(_topRow);
            if (_botRow.Length > 0)
            {
                if (_sb.Length > 0) _sb.Append('\n');
                _sb.Append(_botRow);
            }
            // Keep the original two rows intact. A collision can omit the new
            // segments without calling any plugin twice or hiding an old badge.
            string original = null;
            if (_hints.Length > 0)
            {
                if (_sb.Length > 0)
                {
                    original = _sb.ToString();
                    _sb.Append(_botRow.Length > 0 ? " [color=#B9C9DB]·[/color] " : "\n");
                }
                _sb.Append(_hints);
            }
            view.Bind(data, _sb.Length == 0 ? null : _sb.ToString(), 1f / view.Stand.ScaleX,
                _hints.Length > 0, original);
            _pluginHints |= _hints.Length > 0;
        }

        // These checks only control the monster overlay. Never touch the native
        // controls or the layout and preferences of any other module.
        internal static bool BadgesCovered() => BoardCovered(true);

        // words: whether those of the game at the start of a turn count, which are over the middle of the board for a moment.
        internal static bool BoardCovered(bool words)
        {
            if ((XingShuRuntime.UI.XingShuUICenter.Covers && !XingShuRuntime.UI.XingShuHandPanelPeek.IsPeeking) ||
                (AssistBallGUI.Instance != null && AssistBallGUI.Instance.IsMenuOpen && !XingShuRuntime.UI.XingShuUICenter.BoardActive)) return true;
            var blocking = HandCardVisibility.BlockingWindow;
            if (blocking != null && blocking != nameof(FightWindow) && blocking != nameof(CardWindow)) return true;
            // The pages after the end of a match are no window.
            if (StatsBoardSource.Over) return true;
            var root = GRoot.inst;
            if (root == null || root.isDisposed) return true;
            for (int i = root.numChildren - 1; i >= 0; --i)
            {
                if (!(root.GetChildAt(i) is Window window) || window.isDisposed || !window.visible ||
                    !window.onStage || !window.isShowing || window.alpha <= 0f || window.contentPane == null ||
                    window.contentPane.isDisposed || !window.contentPane.visible) continue;
                if (words && window is TipsWindow && window.contentPane is UITipsWindow tips &&
                    (tips.yourRoundStart?.visible == true || tips.com_RoundStart?.visible == true)) return true;
                if (window is FightWindow && window.contentPane is UIFightWindow fight && fight.step?.selectedIndex == 0) continue;
                if (window is CardWindow && window.contentPane is UICardWindow card && card.showContent?.selectedIndex != 1) continue;
                if ((window is FightWindow || window is CardWindow || window is SettingInBattleWindow ||
                    window is SinglePlayerSettingInBattleWindow || window is NewGameLibraryWindow ||
                    window is BattleMonsterWindow || window is BattleRelicInfoWindow || window is BattleHintWindow ||
                    window is StoryWindow || window is TutorialWindow || window is MessageBoxWindow ||
                    window is ChatWindow || IsOptionalVoteWindow(window)) &&
                    !NativeHideUiHelper.IsWindowInHideUi(window)) return true;
            }
            return false;
        }

        // These windows are absent from older TapTap builds.
        private static bool IsOptionalVoteWindow(Window window)
        {
            string name = window.GetType().Name;
            return name == "ElectionWindow" || name == "VoteRelicWindow";
        }

        private static bool Displayed(GObject obj)
        {
            if (obj == null || obj.isDisposed || !obj.onStage || obj.width <= 1f || obj.height <= 1f) return false;
            for (GObject parent = obj; parent != null; parent = parent.parent)
                if (parent.isDisposed || !parent.visible || parent.alpha <= .01f || parent.displayObject == null ||
                    !parent.displayObject.visible || parent.scaleX <= .01f || parent.scaleY <= .01f) return false;
            return true;
        }

        internal static bool OnScreen(GObject obj, float slack = 0f)
        {
            if (!Displayed(obj)) return false;
            var box = Bounds(obj);
            return box.W > 1f && box.H > 1f && box.X < Screen.width + slack && box.Y < Screen.height + slack &&
                box.Right > -slack && box.Bottom > -slack;
        }

        private static PlateBox Bounds(GObject obj)
        {
            // FairyGUI's local origin can be the pivot, notably for centered HP.
            float x = obj.pivotAsAnchor ? -obj.pivotX * obj.width : 0f;
            float y = obj.pivotAsAnchor ? -obj.pivotY * obj.height : 0f;
            var a = obj.LocalToGlobal(new Vector2(x, y));
            var b = obj.LocalToGlobal(new Vector2(x + obj.width, y + obj.height));
            return new PlateBox(a.x, a.y, b.x - a.x, b.y - a.y);
        }

        private static void BeginPlacement(BattleLogic battle)
        {
            _placementFrame = Time.frameCount;
            float unit = Screen.height / 1080f;
            _placement.Begin(new PlateBox(5f * unit, 5f * unit, Screen.width - 10f * unit, Screen.height - 10f * unit));
            ReservePlayerRows(battle, unit);
            _placement.EndColumn();
            var button = _instance != null ? _instance._toggle.VisibleButton : null;
            if (button != null) _placement.Reserve(Bounds(button));
            var statistics = GRoot.inst?.GetChild(StatsBoardView.CoverName);
            if (OnScreen(statistics)) _placement.Reserve(Bounds(statistics));
            // It has no size while it only tells something for a moment.
            var speed = GRoot.inst?.GetChild(SpeedPadView.CoverName);
            if (OnScreen(speed) && speed.width > 0f) _placement.Reserve(Bounds(speed));
            var order = GRoot.inst?.GetChild(OrderButton.Name);
            if (OnScreen(order)) _placement.Reserve(Bounds(order));
            GComponent choices = TeamPickView.Cover;
            for (int i = 0; choices != null && i < choices.numChildren; i++)
                if (OnScreen(choices.GetChildAt(i))) _placement.Reserve(Bounds(choices.GetChildAt(i)));
            _slips.Clear();
            MutatorAidRuntime.Occupied(_slips);
            MonsterOrderRuntime.Occupied(_slips);
            FriendChatRuntime.Occupied(_slips);
            foreach (PanelBox slip in _slips)
            {
                Vector2 a = GRoot.inst.LocalToGlobal(new Vector2(slip.X, slip.Y)), b = GRoot.inst.LocalToGlobal(new Vector2(slip.Right, slip.Bottom));
                _placement.Reserve(new PlateBox(a.x, a.y, b.x - a.x, b.y - a.y));
            }
        }

        // For a window that looks for a place on the board: what is there already, in units of the interface.
        internal static void Occupied(List<PanelBox> boxes)
        {
            MonsterBadgePlacement placement = BoardPlacement();
            if (placement != null) foreach (PlateBox box in placement.Taken) Add(box);
            GObject bar = GRoot.inst.GetChild("__xs_action_nav_bar__");
            if (OnScreen(bar)) Add(Bounds(bar));

            void Add(PlateBox box)
            {
                Vector2 a = GRoot.inst.GlobalToLocal(new Vector2(box.X, box.Y)), b = GRoot.inst.GlobalToLocal(new Vector2(box.Right, box.Bottom));
                boxes.Add(new PanelBox(a.x, a.y, b.x - a.x, b.y - a.y));
            }
        }

        // What the game itself writes about the monsters, their names and what is left of them, where it has been in the last
        // frame: the plates have made room already, as far as they can. In units of the interface.
        internal static void NativePlates(List<PanelBox> boxes)
        {
            foreach (PlateBox box in _names)
            {
                Vector2 a = GRoot.inst.GlobalToLocal(new Vector2(box.X, box.Y)), b = GRoot.inst.GlobalToLocal(new Vector2(box.Right, box.Bottom));
                boxes.Add(new PanelBox(a.x, a.y, b.x - a.x, b.y - a.y));
            }
        }

        // The hero panels (110) and spawn labels (120) can run even when all
        // monster providers are disabled. Share one screen-space pass per frame.
        internal static MonsterBadgePlacement BoardPlacement()
        {
            if (_placementFrame != Time.frameCount)
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var players = battle?.PlayerDatas;
                if (players == null) return null;
                BeginPlacement(battle);
                for (int i = 0; i < players.Count; i++)
                    if (ReadNativePlate(players[i], out _, out var name, out _))
                        ReserveNativePlate(players[i], name, null);
            }
            return _placement;
        }

        internal static bool IntersectsHud(float x, float y, float width, float height)
        {
            var root = GRoot.inst;
            if (root == null || root.isDisposed || BoardPlacement() == null) return true;
            var a = root.LocalToGlobal(new Vector2(x, y));
            var b = root.LocalToGlobal(new Vector2(x + width, y + height));
            return _placement.IntersectsHud(new PlateBox(a.x, a.y, b.x - a.x, b.y - a.y));
        }

        private static bool ReadNativePlate(BattlePlayerData pd, out GTextField anchor, out PlateBox name, out Vector2 scale)
        {
            anchor = null;
            name = default;
            scale = default;
            if (pd == null || pd.player == null || pd.characterType != CharacterType.Monster) return false;
            if (pd.Property == null || pd.Property.HP == null || pd.Property.HP.Value <= 0) return false;
            if (pd.CharacterInst == null || pd.CharacterInst.window == null || pd.CharacterInst.window.Com_AttrInfo == null) return false;

            anchor = pd.CharacterInst.window.Com_AttrInfo.txt_Name;
            var info = pd.CharacterInst.window.Com_AttrInfo;
            if (!Displayed(anchor) || anchor.parent == null) return false;
            // A plate is held on the screen until all of it would be outside: its monster is still to be
            // seen then. Where several of them are pushed against an edge, the game lets them tremble a
            // little, and whoever stands right on it must not come and go.
            float slack = _instance != null && _instance._visuals.TryGetValue(anchor, out var seen) &&
                seen.SeenInFrame >= Time.frameCount - 1 ? 8f * Screen.height / 1080f : 0f;
            if (!OnScreen(info, slack)) return false;
            var origin = info.LocalToGlobal(Vector2.zero);
            scale = (info.LocalToGlobal(new Vector2(100f, 100f)) - origin) / 100f;
            if (!BadgePlate.Real(origin.x + origin.y + scale.x + scale.y) || scale.x < .01f || scale.y < .01f) return false;
            // Both native panels put their optional rank images before txt_Name.
            // Reserve only the active image, with no phantom slot for normal monsters.
            name = Bounds(anchor);
            int beforeName = info.GetChildIndex(anchor);
            for (int i = 0; i < beforeName; ++i)
            {
                var child = info.GetChildAt(i);
                if (!Displayed(child)) continue;
                var icon = Bounds(child);
                if (icon.X < name.X && icon.Y < name.Bottom && icon.Bottom > name.Y)
                    name = name.Union(icon);
            }
            if (Displayed(info.txt_Number)) name = name.Union(Bounds(info.txt_Number));
            return true;
        }

        private void RestoreEdges()
        {
            foreach (var shift in _edgeShifts)
            {
                if (shift.Panel.isDisposed) continue;
                var display = shift.Panel.displayObject;
                // Native camera motion may already have replaced last frame's offset.
                if (display == null || display.isDisposed || display.x != shift.After.x || display.y != shift.After.y) continue;
                display.SetXY(shift.Before.x, shift.Before.y);
                if (shift.Panel.graph_Sign != null && !shift.Panel.graph_Sign.isDisposed)
                    shift.Panel.UpdateGuideLine(shift.Target);
            }
            _edgeShifts.Clear();
        }

        // dx, dy: in pixels of the screen. Tells whether there is such a place.
        private bool Inset(UICom_AttrInfo panel, float dx, float dy)
        {
            var parent = panel.parent;
            var display = panel.displayObject;
            var before = display.xy;
            var by = parent.GlobalToLocal(new Vector2(dx, dy)) - parent.GlobalToLocal(Vector2.zero);
            if (!BadgePlate.Real(by.x) || !BadgePlate.Real(by.y)) return false;
            var target = panel.graph_Sign.xy;
            display.SetXY(before.x + by.x, before.y + by.y);
            _edgeShifts.Add((panel, before, display.xy, target));
            // The plate moves, the end of its leader stays over the monster.
            target.x -= by.x / panel.scaleX;
            target.y -= by.y / panel.scaleY;
            panel.UpdateGuideLine(target);
            // It has turned at once, but gets its new length only when FairyGUI passes by.
            panel.graph_Guide.displayObject.graphics.UpdateMesh();
            return true;
        }

        private void Arrange()
        {
            float unit = PlayerPanelRows.Pixel;
            bool ours = false;
            _stands.Clear();
            foreach (var plate in _active)
            {
                MonsterBadgeView view = plate.View;
                UICom_AttrInfo info = view.Info;
                BadgeStand stand = view.Stand;
                stand.Line = info.y;
                stand.Zoom = MapCameraProjection.LabelZoom;
                stand.Size = info.scaleY;
                stand.Away = (info.graph_Sign.y - BadgePlate.Height * .5f) * info.scaleY - PortMath.LabelRise(stand.Zoom, stand.Size);
                stand.Upper = view.Upper;
                stand.Lower = view.Lower;
                _stands.Add(stand);
                ours |= view.HasStrip || view.HasPaper || view.HasTape;
            }
            int lost = _stands.Arrange(_placement, ours, unit, Screen.height * unit - 4f, Time.deltaTime, Time.unscaledDeltaTime);
            foreach (var plate in _active)
            {
                BadgeStand stand = plate.View.Stand;
                if (!stand.Moves || Inset(plate.View.Info, stand.ByX, stand.ByY)) continue;
                stand.Forget();
                lost++;
            }
            // Nobody would see why.
            if (lost > 0) _plateGuard.Report(new InvalidOperationException("no place for " + lost + " of " + _active.Count));
        }

        // What a mark on a plate means is said while the pointer rests on it. With a button held
        // down the map is being dragged, and a finger has to stay where it was put.
        private void Hover()
        {
            Stage stage = Stage.inst;
            if (stage == null || GRoot.inst == null) return;
            Vector2 at = stage.touchPosition;
            if (Stage.touchScreen)
            {
                bool one = stage.touchCount == 1;
                if (one && !_pressed)
                {
                    _pressedAt = at;
                    _dragged = false;
                }
                _pressed = one;
                _dragged |= (at - _pressedAt).magnitude * PlayerPanelRows.Pixel > Still;
                if (!one || _dragged) return;
            }
            else if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                MonsterBadgeView view = _active[i].View;
                if (!view.Under(at)) continue;
                // Unless a card, a button or a window is in front of it.
                GObject front = GRoot.inst.touchTarget;
                while (front != null && front != view.Info.parent) front = front.parent;
                if (front != null || GRoot.inst.touchTarget == null) view.Rest();
                return;
            }
        }

        // at: on the screen. The monster whose plate is there, whether or not anything of ours is on it. Of two the upper one.
        // ours: it lies on what we have added, which says something under a finger that rests on it.
        internal static bool TryPlateAt(Vector2 at, out BattlePlayerData monster, out bool ours)
        {
            monster = null;
            ours = false;
            var players = SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst.battle?.PlayerDatas : null;
            for (int i = players == null ? -1 : players.Count - 1; i >= 0; i--)
            {
                if (!ReadNativePlate(players[i], out GTextField anchor, out PlateBox box, out _)) continue;
                ours = _instance != null && _instance._visuals.TryGetValue(anchor, out MonsterBadgeView view) &&
                    view.SeenInFrame >= Time.frameCount - 1 && view.Covers(at);
                if (!ours && !Within(box) && !OnBandOrStates(players[i].CharacterInst.window.Com_AttrInfo)) continue;
                monster = players[i];
                return true;
            }
            return false;

            bool Within(PlateBox box) => at.x >= box.X && at.x <= box.Right && at.y >= box.Y && at.y <= box.Bottom;

            // The row of states is much wider than what is in it, and one sees others through the rest.
            bool OnBandOrStates(UICom_AttrInfo info)
            {
                if (Displayed(info.txt_HP) && Within(Bounds(info.txt_HP))) return true;
                if (!Displayed(info.list_Buff)) return false;
                for (int state = 0; state < info.list_Buff.numChildren; state++)
                    if (Displayed(info.list_Buff.GetChildAt(state)) && Within(Bounds(info.list_Buff.GetChildAt(state)))) return true;
                return false;
            }
        }

        // Whether the pointer is on what stands at this monster: its name, its life, or what we have added. front: what
        // it touches there.
        internal static bool PlateUnder(BattlePlayerData pd, Vector2 at, GObject front)
        {
            UICom_AttrInfo info = pd?.CharacterInst?.window?.Com_AttrInfo;
            if (info == null || !Displayed(info)) return false;
            bool under = Displayed(info.txt_Name) && Bounds(info.txt_Name).Holds(at.x, at.y) ||
                Displayed(info.txt_HP) && Bounds(info.txt_HP).Holds(at.x, at.y);
            if (!under && info.txt_Name != null && _instance != null && _instance._visuals.TryGetValue(info.txt_Name, out var view) &&
                view.SeenInFrame >= Time.frameCount - 1)
                under = view.HasStrip && view.Stand.InPixels(view.Strip).Holds(at.x, at.y) ||
                    view.HasPaper && view.Stand.InPixels(view.Paper).Holds(at.x, at.y);
            if (!under || front == null) return under;
            // Unless a card, a button or a window is in front of it.
            while (front != null && front != info.parent) front = front.parent;
            return front != null;
        }

        // name: as it was before the plate was moved. What is asked here has moved with it.
        private static void ReserveNativePlate(BattlePlayerData pd, PlateBox name, MonsterBadgeView view)
        {
            var info = pd.CharacterInst.window.Com_AttrInfo;
            // SwitchInfo moves txt_HP independently of txt_Name. Always measure
            // the field itself, including on the press and release frames.
            var band = Displayed(info.txt_HP) ? Bounds(info.txt_HP) : default;
            if (info.ShowInfo?.selectedIndex == 1)
            {
                if (Displayed(info.txt_ATK)) band = band.Union(Bounds(info.txt_ATK));
                if (Displayed(info.txt_DEF)) band = band.Union(Bounds(info.txt_DEF));
                if (Displayed(info.txt_Move)) band = band.Union(Bounds(info.txt_Move));
            }
            var locked = info.GetChild("txt_LockHp"); // Not present on all channels.
            if (Displayed(locked)) band = band.Union(Bounds(locked));
            if (view != null)
            {
                name = name.Shift(view.Stand.ByX, view.Stand.ByY);
                _names.Add(band.W > 0f ? name.Union(band) : name);
                if (view.HasStrip) _placement.Reserve(view.Stand.InPixels(view.Strip));
                if (view.HasPaper) _placement.Reserve(view.Stand.InPixels(view.Paper));
                if (view.HasTape) _placement.Reserve(view.Stand.InPixels(view.Tape));
            }
            _placement.Reserve(name);
            if (band.W > 0f) _placement.Reserve(band);
            if (Displayed(info.list_Buff) && info.list_Buff.numItems > 0) _placement.Reserve(Bounds(info.list_Buff));
        }

        private static void ReservePlayerRows(BattleLogic battle, float unit)
        {
            var container = battle.battleInfo?.UIObject?.com_BattlePlayer?.com_Container;
            if (container == null || container.isDisposed || !container.onStage) return;
            for (int i = 0; i < 4; ++i)
            {
                var row = i == 0 ? container.com_Player_1 : i == 1 ? container.com_Player_2 :
                    i == 2 ? container.com_Player_3 : container.com_Player_4;
                var player = row?.com_player;
                if (!OnScreen(player)) continue;
                var box = Bounds(player);
                // Include status icons extending past the native portrait.
                box = new PlateBox(box.X, box.Y, box.W + 80f * unit, box.H);
                _placement.Reserve(box);
                // And what else our own modules have added: the strip, the key chips, an open hand.
                PlateBox whole = box;
                _rowParts.Clear();
                PlayerPanelRows.All[i].Taken(_rowParts);
                foreach (Rect part in _rowParts)
                {
                    if (part.x >= box.X && part.y >= box.Y && part.xMax <= box.Right && part.yMax <= box.Bottom) continue;
                    var space = new PlateBox(part.x, part.y, part.width, part.height);
                    _placement.Reserve(space);
                    // Unless the user has moved it away from the card.
                    if (space.X < box.Right + 48f * unit && space.Right > box.X - 48f * unit &&
                        space.Y < box.Bottom && space.Bottom > box.Y) whole = whole.Union(space);
                }
                _placement.ReserveRow(whole);
            }
        }

        private MonsterBadgeView ViewOf(BattlePlayerData owner, GTextField anchor, UICom_AttrInfo info, Vector2 scale)
        {
            if (!_visuals.TryGetValue(anchor, out var view) || view.Info != info)
            {
                view?.Dispose();
                _visuals[anchor] = view = new MonsterBadgeView(info);
            }
            // Back on the screen, or new: it is where it belongs, without a way there.
            view.Stand.Fresh = view.SeenInFrame != Time.frameCount - 1;
            view.SeenInFrame = Time.frameCount;
            view.Owner = owner;
            view.Place = info.parent.GetChildIndex(info);
            Vector2 at = info.displayObject.LocalToGlobal(Vector2.zero);
            view.Stand.X = at.x;
            view.Stand.Y = at.y;
            view.Stand.ScaleX = scale.x;
            view.Stand.ScaleY = scale.y;
            return view;
        }

        // Those out of sight, and all of them during a fight, keep what has been drawn. A view
        // goes with its monster: the game leaves the plate of a dead one where it is, and makes a
        // new one for every monster that comes.
        private void CleanupUnseen()
        {
            _remove.Clear();
            foreach (var kv in _visuals)
            {
                if (kv.Key.isDisposed || kv.Value.Info.isDisposed) _remove.Add(kv.Key);
                else if (kv.Value.SeenInFrame != Time.frameCount)
                {
                    kv.Value.Hide();
                    if (!Lives(kv.Value.Owner)) _remove.Add(kv.Key);
                }
            }
            foreach (GTextField key in _remove)
            {
                _visuals[key].Dispose();
                _visuals.Remove(key);
            }
        }

        private static bool Lives(BattlePlayerData monster) => monster?.CharacterInst != null && monster.Property?.HP != null && monster.Property.HP.Value > 0;

        private void DisposeAllVisuals()
        {
            PutBack();
            foreach (var visual in _visuals.Values) visual.Dispose();
            _visuals.Clear();
            _active.Clear();
            BadgeHeads.Forget();
            BadgeRuler.Forget();
        }
    }
}
