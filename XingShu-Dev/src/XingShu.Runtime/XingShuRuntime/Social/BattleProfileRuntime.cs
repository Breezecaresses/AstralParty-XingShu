using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShu.Runtime;
using XingShuRuntime.Core;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.Social
{
    /// <summary>
    /// Standalone official module (<c>battle-profile</c> / 「局内查看主页」).
    /// Lets players open any human player's official <see cref="AccountInfoWindow"/> directly
    /// during live matches, spectating, replays, or hero selection to inspect career/match history,
    /// copy UID, add/remove friends, edit remarks, or blacklist — while guarding mid-match hazards
    /// (hiding Play Replay, Game Progression, and Chat buttons that would break BattleInfoPanel).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleProfileRuntime : MonoBehaviour
    {
        private const string DetailBtnName = "XINGSHU_BattleProfile_DetailBtn";
        private const string HeroCardBtnName = "XINGSHU_BattleProfile_HeroBtn";

        private static readonly FieldInfo BattlePlayerInfoShowPlayerField =
            typeof(BattlePlayerInfoWindow).GetField("ShowPlayer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo HeroPlayerDataField =
            typeof(UIRoomHero_Com_Player).GetField("playerData", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo AccountOperatorDataField =
            typeof(AccountInfoWindow).GetField("operatorData", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo AccountGameProgressionBtnField =
            typeof(UIAccountInfo_Com_Main).GetField("btn_GameProgression", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static BattleProfileRuntime _instance;

        private readonly PanelGuard _panelGuard = new PanelGuard("battle-profile");
        private readonly BattleProfileRequestGate _requestGate = new BattleProfileRequestGate();
        private PlayerPanelProfiles _panelProfiles;

        // Entry A: BattlePlayerInfoWindow button
        private GComponent _detailHost;
        private GComponent _detailBtn;
        private PanelCanvas _detailPlate;
        private PanelLabel _detailLabel;
        private BattlePlayerData _detailTarget;
        private BattlePlayerInfoWindow _detailWindow;
        private float _detailLastW, _detailLastH;

        // Entry C: RoomHeroPanel per-card button
        private sealed class HeroBtnVisual
        {
            internal GComponent Host;
            internal GComponent Root;
            internal PanelCanvas Plate;
            internal PanelLabel Label;
            internal RoomPlayer Target;
            internal float W, H;
        }
        private readonly List<HeroBtnVisual> _heroBtns = new List<HeroBtnVisual>(4);
        private readonly HashSet<GComponent> _seenHeroCards = new HashSet<GComponent>();

        // Mid-match AccountInfoWindow guard state
        private bool _openedByUs;
        private bool _wasInBattleContext;
        private bool _panelShown;
        private bool _panelChanged;
        private float _scanAt;
        private float _guardScanAt;
        private string _status = "局内点击玩家属性窗或左侧头像按钮即可查看个人主页";

        public static BattleProfileRuntime Instance => _instance;

        public static bool IsEnabled
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.BattleProfileEnabled, XingShuConfigKeys.BattleProfileEnabledDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.BattleProfileEnabled, value);
                XingShuConfigService.Save();
            }
        }

        public static bool ShowInDetailWindow
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.BattleProfileDetailButton, XingShuConfigKeys.BattleProfileDetailButtonDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.BattleProfileDetailButton, value);
                XingShuConfigService.Save();
            }
        }

        public static bool ShowOnLeftCards
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.BattleProfileLeftCardButton, XingShuConfigKeys.BattleProfileLeftCardButtonDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.BattleProfileLeftCardButton, value);
                XingShuConfigService.Save();
            }
        }

        public static bool ShowInHeroSelect
        {
            get => XingShuConfigService.GetBool(XingShuConfigKeys.BattleProfileHeroSelectButton, XingShuConfigKeys.BattleProfileHeroSelectButtonDefault);
            set
            {
                XingShuConfigService.SetBool(XingShuConfigKeys.BattleProfileHeroSelectButton, value);
                XingShuConfigService.Save();
            }
        }

        public static string StatusText => _instance != null ? _instance._status : "未初始化";

        public static void Install(GameObject host)
        {
            if (host != null && host.GetComponent<BattleProfileRuntime>() == null)
            {
                host.AddComponent<BattleProfileRuntime>();
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
            _panelProfiles = new PlayerPanelProfiles(IsRowEligible, SayRowProfile, ClickRowProfile);
        }

        private void OnDestroy()
        {
            _panelProfiles?.Clear();
            DisposeDetailButton();
            DisposeAllHeroButtons();
            _requestGate.Reset();
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;

            // Always monitor battle-context exit & mid-match AccountInfoWindow safety every 0.08s
            if (now >= _guardScanAt)
            {
                _guardScanAt = now + 0.08f;
                TickAccountInfoSafetyGuard();
            }

            if (now < _scanAt) return;
            _scanAt = now + 0.12f;

            try
            {
                if (!IsEnabled)
                {
                    _panelShown = false;
                    DisposeDetailButton();
                    DisposeAllHeroButtons();
                    _status = "局内查看主页已关闭";
                    return;
                }

                bool inBattle = IsInBattleScene();
                _panelShown = inBattle && ShowOnLeftCards && !StreamPrivacyHands.Enabled;
                _panelChanged = true;

                if (inBattle && ShowInDetailWindow && !StreamPrivacyHands.Enabled)
                {
                    TickDetailWindowButton();
                }
                else
                {
                    DisposeDetailButton();
                }

                if (!inBattle && ShowInHeroSelect && !StreamPrivacyHands.Enabled)
                {
                    TickHeroSelectButtons();
                }
                else
                {
                    DisposeAllHeroButtons();
                }

                _status = inBattle
                    ? "局内就绪：点属性窗「个人主页」或左栏头像角标即可加好友/拉黑/查战绩"
                    : (ShowInHeroSelect ? "选人阶段与局内均可一键查看真人玩家主页" : "进入对局后即可随时查看真人玩家个人主页");
            }
            catch (Exception ex)
            {
                _panelShown = false;
                _status = "局内查看主页暂不可用：" + ex.GetType().Name;
            }
        }

        private void LateUpdate()
        {
            if (!_panelGuard.Ready) return;
            try
            {
                if (_panelShown && IsEnabled && ShowOnLeftCards)
                {
                    _panelProfiles.Tick(PanelPlace.Profile, _panelChanged);
                }
                else
                {
                    _panelProfiles.Clear();
                }
                _panelChanged = false;
            }
            catch (Exception ex)
            {
                _panelGuard.Report(ex);
                _panelProfiles.Clear();
            }
        }

        // =========================================================================
        // Entry B: Left Player Column Quick Button (PlayerPanelProfiles)
        // =========================================================================
        private bool IsRowEligible(PanelRow row)
        {
            if (row == null || !row.Shown || row.Player == null || row.Player.player == null) return false;
            RoomPlayer rp = row.Player.player;
            return BattleProfilePolicy.CanInspectPlayer(rp.Id, rp.IsBot);
        }

        private string SayRowProfile(PanelRow row)
        {
            if (row == null || row.Player?.player == null) return null;
            RoomPlayer rp = row.Player.player;
            string nick = SafeNick(rp, isSelf: IsSelf(rp.Id));
            return PanelTip.Line("查看 " + PanelTip.Plain(nick) + " 的主页", PanelInk.Lit, "点击可加好友 / 备注 / 拉黑 / 查战绩");
        }

        private void ClickRowProfile(PanelRow row)
        {
            if (!IsEnabled || row == null || row.Player?.player == null) return;
            RequestOpenProfile(row.Player.player, closeDetailWindow: null);
        }

        // =========================================================================
        // Entry A: BattlePlayerInfoWindow Header Button (beside 属性 / 技能 tabs)
        // =========================================================================
        private void TickDetailWindowButton()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance)
            {
                DisposeDetailButton();
                return;
            }
            UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
            BattlePlayerInfoWindow win = ShownNativeWindows.Find<BattlePlayerInfoWindow>(uiMgr);
            if (win == null || win.isDisposed || !win.isShowing)
            {
                DisposeDetailButton();
                return;
            }

            UIBattlePlayerInfoWindow pane = win.contentPane as UIBattlePlayerInfoWindow;
            UIBattlePlayerInfo_Com_HeroInfo heroCom = pane != null ? pane.com_Hero : null;
            // pane.type: 0 = hero info, 1 = monster info
            if (heroCom == null || heroCom.isDisposed || !heroCom.visible || (pane.type != null && pane.type.selectedIndex != 0))
            {
                DisposeDetailButton();
                return;
            }

            BattlePlayerData bpd = BattlePlayerInfoShowPlayerField != null
                ? BattlePlayerInfoShowPlayerField.GetValue(win) as BattlePlayerData
                : null;
            RoomPlayer rp = bpd != null ? bpd.player : null;
            if (rp == null || !BattleProfilePolicy.CanInspectPlayer(rp.Id, rp.IsBot))
            {
                DisposeDetailButton();
                return;
            }

            _detailTarget = bpd;
            _detailWindow = win;

            if (_detailBtn == null || _detailBtn.isDisposed || _detailHost != heroCom || _detailBtn.parent != heroCom)
            {
                DisposeDetailButton();
                GObject existing = heroCom.GetChild(DetailBtnName);
                if (existing != null && !existing.isDisposed) existing.Dispose();

                _detailHost = heroCom;
                _detailBtn = BuildPillButton(DetailBtnName, "个人主页", out _detailPlate, out _detailLabel, () =>
                {
                    BattlePlayerData target = _detailTarget;
                    BattlePlayerInfoWindow hostWin = _detailWindow;
                    if (target?.player != null)
                    {
                        RequestOpenProfile(target.player, hostWin);
                    }
                });
                heroCom.AddChild(_detailBtn);
            }

            LayoutDetailWindowButton(heroCom);
        }

        private void LayoutDetailWindowButton(UIBattlePlayerInfo_Com_HeroInfo heroCom)
        {
            if (_detailBtn == null || _detailBtn.isDisposed || heroCom == null || heroCom.isDisposed) return;

            GObject skillBtn = heroCom.btn_Skill;
            GObject attrBtn = heroCom.btn_Attr;
            GObject quitBtn = heroCom.btn_Quit;

            bool mobile = XingShuMobileUIHelper.IsMobile;
            float btnH = skillBtn != null && !skillBtn.isDisposed && skillBtn.height >= 28f
                ? Mathf.Clamp(skillBtn.height * 0.72f, 38f, 56f)
                : (mobile ? 52f : 44f);
            float btnW = mobile ? 148f : 132f;

            float x;
            float y;
            if (skillBtn != null && !skillBtn.isDisposed)
            {
                x = skillBtn.x + skillBtn.width + 18f;
                y = skillBtn.y + (skillBtn.height - btnH) * 0.5f;
                if (quitBtn != null && !quitBtn.isDisposed && quitBtn.x > x && x + btnW > quitBtn.x - 14f)
                {
                    x = Mathf.Max(skillBtn.x + skillBtn.width + 6f, quitBtn.x - btnW - 14f);
                }
            }
            else if (attrBtn != null && !attrBtn.isDisposed)
            {
                x = attrBtn.x + attrBtn.width + 18f;
                y = attrBtn.y + (attrBtn.height - btnH) * 0.5f;
            }
            else
            {
                x = Mathf.Max(16f, heroCom.width - btnW - 96f);
                y = 14f;
            }

            _detailBtn.SetXY(x, y);
            PaintPillButton(_detailBtn, _detailPlate, _detailLabel, "个人主页", btnW, btnH, mobile ? 20 : 18, ref _detailLastW, ref _detailLastH);
            if (heroCom.numChildren > 0 && heroCom.GetChildIndex(_detailBtn) < heroCom.numChildren - 1)
            {
                heroCom.SetChildIndex(_detailBtn, heroCom.numChildren - 1);
            }
        }

        private void DisposeDetailButton()
        {
            if (_detailBtn != null && !_detailBtn.isDisposed) _detailBtn.Dispose();
            _detailBtn = null;
            _detailHost = null;
            _detailPlate = null;
            _detailLabel = null;
            _detailTarget = null;
            _detailWindow = null;
            _detailLastW = 0f;
            _detailLastH = 0f;
        }

        // =========================================================================
        // Entry C: RoomHeroPanel (Select-Role Screen) Per-Card Quick Button
        // =========================================================================
        private void TickHeroSelectButtons()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance)
            {
                DisposeAllHeroButtons();
                return;
            }

            RoomHeroPanel heroPanel = SimpleSingletonProvider<UIManager>.inst?.currentPanel as RoomHeroPanel;
            UIRoomHeroPanel ui = heroPanel != null && heroPanel.IsOpen() ? heroPanel.UIObject : null;
            if (ui == null || ui.isDisposed)
            {
                DisposeAllHeroButtons();
                return;
            }

            _seenHeroCards.Clear();
            UIRoomHero_Com_Player[] slots = { ui.com_player_1, ui.com_player_2, ui.com_player_3, ui.com_player_4 };
            for (int i = 0; i < slots.Length; i++)
            {
                UIRoomHero_Com_Player card = slots[i];
                if (card == null || card.isDisposed || !card.visible) continue;
                RoomPlayer rp = HeroPlayerDataField != null ? HeroPlayerDataField.GetValue(card) as RoomPlayer : null;
                if (rp == null || !BattleProfilePolicy.CanInspectPlayer(rp.Id, rp.IsBot)) continue;

                _seenHeroCards.Add(card);
                EnsureHeroButton(card, rp);
            }

            for (int i = _heroBtns.Count - 1; i >= 0; i--)
            {
                HeroBtnVisual vis = _heroBtns[i];
                if (!_seenHeroCards.Contains(vis.Host) || vis.Host == null || vis.Host.isDisposed || vis.Root == null || vis.Root.isDisposed)
                {
                    if (vis.Root != null && !vis.Root.isDisposed) vis.Root.Dispose();
                    _heroBtns.RemoveAt(i);
                }
            }
        }

        private void EnsureHeroButton(UIRoomHero_Com_Player card, RoomPlayer rp)
        {
            HeroBtnVisual vis = null;
            for (int i = 0; i < _heroBtns.Count; i++)
            {
                if (_heroBtns[i].Host == card && _heroBtns[i].Root != null && !_heroBtns[i].Root.isDisposed && _heroBtns[i].Root.parent == card)
                {
                    vis = _heroBtns[i];
                    break;
                }
            }

            if (vis == null)
            {
                GObject existing = card.GetChild(HeroCardBtnName);
                if (existing != null && !existing.isDisposed) existing.Dispose();

                vis = new HeroBtnVisual { Host = card, Target = rp };
                HeroBtnVisual captured = vis;
                vis.Root = BuildPillButton(HeroCardBtnName, "主页", out vis.Plate, out vis.Label, () =>
                {
                    if (captured.Target != null) RequestOpenProfile(captured.Target, closeDetailWindow: null);
                });
                card.AddChild(vis.Root);
                _heroBtns.Add(vis);
            }
            else
            {
                vis.Target = rp;
            }

            bool mobile = XingShuMobileUIHelper.IsMobile;
            float btnW = mobile ? 76f : 66f;
            float btnH = mobile ? 34f : 28f;
            float x = Math.Max(8f, card.width - btnW - 10f);
            float y = Math.Max(8f, card.height - btnH - 12f);

            // Place directly above the player nameplate bar if present, so it never overlaps CreditGuard/PartyDetector pills at top.
            if (card.com_PlayerLabel != null && !card.com_PlayerLabel.isDisposed && card.com_PlayerLabel.y > btnH + 12f)
            {
                y = card.com_PlayerLabel.y - btnH - 6f;
            }

            vis.Root.SetXY(x, y);
            PaintPillButton(vis.Root, vis.Plate, vis.Label, "主页", btnW, btnH, mobile ? 16 : 14, ref vis.W, ref vis.H);
            if (card.numChildren > 0 && card.GetChildIndex(vis.Root) < card.numChildren - 1)
            {
                card.SetChildIndex(vis.Root, card.numChildren - 1);
            }
        }

        private void DisposeAllHeroButtons()
        {
            for (int i = 0; i < _heroBtns.Count; i++)
            {
                if (_heroBtns[i].Root != null && !_heroBtns[i].Root.isDisposed) _heroBtns[i].Root.Dispose();
            }
            _heroBtns.Clear();
            _seenHeroCards.Clear();
        }

        // =========================================================================
        // Official AccountInfoWindow Invocation
        // =========================================================================
        internal void RequestOpenProfile(RoomPlayer rp, BattlePlayerInfoWindow closeDetailWindow)
        {
            if (rp == null || !BattleProfilePolicy.CanInspectPlayer(rp.Id, rp.IsBot))
            {
                ShowTip("人机玩家没有个人主页");
                return;
            }
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance || SimpleSingletonProvider<GameLogicManager>.inst?.account == null)
            {
                ShowTip("当前无法获取玩家资料");
                return;
            }

            double now = ThinkingClock.RealSeconds();
            long targetId = rp.Id;
            if (!_requestGate.TryBegin(targetId, now))
            {
                return;
            }

            try
            {
                if (closeDetailWindow != null && !closeDetailWindow.isDisposed && closeDetailWindow.isShowing)
                {
                    closeDetailWindow.Hide();
                }

                AccountLogic account = SimpleSingletonProvider<GameLogicManager>.inst.account;
                bool isSelf = IsSelf(targetId);
                string nick = SafeNick(rp, isSelf);
                int lv = BattleProfilePolicy.ResolveDisplayLevel(SafeLevel(rp));
                string headUrl = SafeHeadUrl(rp);
                ValueTuple<string, bool> bgUrl = SafeAccountBackgroundUrl(rp);

                _openedByUs = true;
                _wasInBattleContext = IsInBattleContext();

                account.RequestGetShowPlayerC2S(targetId, nick, lv, headUrl, bgUrl, () =>
                {
                    _requestGate.Complete(targetId);
                    TickAccountInfoSafetyGuard();
                });
            }
            catch (Exception ex)
            {
                _requestGate.Complete(targetId);
                XingShuRuntimeHost.LogLifecycle("[XingShu BattleProfile] 打开个人主页失败: " + ex.Message);
                ShowTip("打开个人主页失败，请稍后重试");
            }
        }

        // =========================================================================
        // Mid-Match AccountInfoWindow Safety Guard
        // =========================================================================
        private void TickAccountInfoSafetyGuard()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;
            AccountInfoWindow accWin = ShownNativeWindows.Find<AccountInfoWindow>(uiMgr);
            bool inBattleContext = IsInBattleContext();

            if (accWin == null || accWin.isDisposed || !accWin.isShowing)
            {
                _openedByUs = false;
                _wasInBattleContext = inBattleContext;
                return;
            }

            // If opened by us during battle and the client just left battle, dismiss cleanly.
            if (BattleProfilePolicy.ShouldAutoCloseOnContextChange(_openedByUs, _wasInBattleContext, inBattleContext))
            {
                _openedByUs = false;
                _wasInBattleContext = false;
                try { accWin.QuitInfoWindow(); } catch { }
                return;
            }

            if (inBattleContext)
            {
                _wasInBattleContext = true;
                GuardInBattleAccountWindow(accWin);
            }
        }

        private static void GuardInBattleAccountWindow(AccountInfoWindow accWin)
        {
            try
            {
                UIAccountInfoWindow pane = accWin.contentPane as UIAccountInfoWindow;
                if (pane == null || pane.isDisposed) return;

                UIAccountInfo_Com_Main main = pane.com_Main;
                if (main != null && !main.isDisposed)
                {
                    // 1. Hide Game Progression (added in newer game builds; calls UIManager.OpenPanel and tears down BattleInfoPanel)
                    if (BattleProfilePolicy.ShouldHideGameProgressionButton(true))
                    {
                        GObject progressionBtn = AccountGameProgressionBtnField != null
                            ? AccountGameProgressionBtnField.GetValue(main) as GObject
                            : main.GetChild("btn_GameProgression");
                        if (progressionBtn != null && !progressionBtn.isDisposed && progressionBtn.visible)
                        {
                            progressionBtn.visible = false;
                            progressionBtn.touchable = false;
                        }
                    }

                    // 2. Hide Play Replay button inside match history detail (would clear RoomLogic & enter ReplayLogic mid-match)
                    UIAccountInfo_Com_FightInfo fight = main.com_Fight;
                    if (BattleProfilePolicy.ShouldHidePlayReplayButton(true)
                        && fight != null && !fight.isDisposed
                        && fight.btn_ReplayPlay != null && !fight.btn_ReplayPlay.isDisposed && fight.btn_ReplayPlay.visible)
                    {
                        fight.btn_ReplayPlay.visible = false;
                        fight.btn_ReplayPlay.touchable = false;
                    }
                }

                // 3. Filter out Chat button (msgId == 7) in spectating/replay where RoomLogic.IsInRoom may be false
                GList opList = pane.list_Operate;
                if (opList != null && !opList.isDisposed && AccountOperatorDataField != null)
                {
                    List<FriendOperator> ops = AccountOperatorDataField.GetValue(accWin) as List<FriendOperator>;
                    if (ops != null && ops.Count > 0)
                    {
                        int count = Math.Min(ops.Count, opList.numChildren);
                        for (int i = 0; i < count; i++)
                        {
                            FriendOperator op = ops[i];
                            if (op != null && BattleProfilePolicy.ShouldHideChatOperator(true, op.msgId))
                            {
                                GObject item = opList.GetChildAt(i);
                                if (item != null && !item.isDisposed && item.visible)
                                {
                                    item.visible = false;
                                    item.touchable = false;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        // =========================================================================
        // Shared Comic Pill Button Builder (FairyGUI PanelCanvas + PanelLabel)
        // =========================================================================
        private static GComponent BuildPillButton(
            string name,
            string text,
            out PanelCanvas plate,
            out PanelLabel label,
            Action onClick)
        {
            var root = new GComponent
            {
                name = name,
                opaque = true,
                touchable = true,
            };
            XingShuOverlayInput.Protect(root);

            plate = new PanelCanvas(root);
            label = new PanelLabel(root, PanelLabel.Words);
            root.SetPivot(0.5f, 0.5f, false);

            root.onRollOver.Add((EventCallback0)(() =>
            {
                if (!root.isDisposed)
                {
                    GTween.Kill(root, TweenPropType.Scale, false);
                    root.TweenScale(new Vector2(1.05f, 1.05f), 0.14f).SetEase(EaseType.BackOut).SetIgnoreEngineTimeScale(true);
                }
            }));
            root.onRollOut.Add((EventCallback0)(() =>
            {
                if (!root.isDisposed)
                {
                    GTween.Kill(root, TweenPropType.Scale, false);
                    root.TweenScale(Vector2.one, 0.14f).SetEase(EaseType.BackOut).SetIgnoreEngineTimeScale(true);
                }
            }));
            root.onClick.Add((EventCallback1)(ctx =>
            {
                ctx?.StopPropagation();
                if (!root.isDisposed)
                {
                    root.SetScale(0.92f, 0.92f);
                    GTween.Kill(root, TweenPropType.Scale, false);
                    root.TweenScale(Vector2.one, 0.16f).SetEase(EaseType.BackOut).SetIgnoreEngineTimeScale(true);
                }
                onClick?.Invoke();
            }));

            return root;
        }

        private static void PaintPillButton(
            GComponent root,
            PanelCanvas plate,
            PanelLabel label,
            string text,
            float w,
            float h,
            int fontSize,
            ref float lastW,
            ref float lastH)
        {
            if (root == null || root.isDisposed || plate == null || label == null) return;
            if (Math.Abs(lastW - w) < 0.5f && Math.Abs(lastH - h) < 0.5f) return;
            lastW = w;
            lastH = h;

            float pixel = PlayerPanelRows.Pixel;
            root.SetSize(w, h);

            var outer = new PanelBox(0f, 0f, w, h);
            float rim = PanelGrid.Thick(2.6f, pixel);
            float corner = h * 0.5f;
            plate.Mesh.Clear(pixel);
            plate.Mesh.RoundRect(outer, corner, PanelInk.Ink);
            plate.Mesh.RoundRect(outer.Grow(-rim), Math.Max(4f, corner - rim), PanelInk.Lit);
            // Crisp dark profile dot/accent on the left side of the pill
            float dotR = Math.Max(3.6f, h * 0.13f);
            float dotX = rim + Math.Max(14f, h * 0.42f);
            float dotY = h * 0.5f;
            plate.Mesh.Disc(dotX, dotY - dotR * 0.45f, dotR * 0.72f, PanelInk.Ink);
            plate.Mesh.RoundRect(new PanelBox(dotX - dotR * 1.15f, dotY + dotR * 0.35f, dotR * 2.3f, dotR * 1.05f), dotR * 0.52f, PanelInk.Ink);
            plate.Paint(outer.Grow(pixel));

            float textW = label.Write(text, fontSize, PanelInk.Ink, rim: 0f);
            float leftEdge = dotX + dotR * 1.45f;
            float availW = Math.Max(textW, w - rim - leftEdge - 6f);
            float textX = leftEdge + Math.Max(0f, (availW - textW) * 0.5f);
            float baseline = h * 0.5f + fontSize * 0.35f;
            label.Place(textX, baseline);
            PanelParts.Finish(root);
        }

        // =========================================================================
        // Helpers
        // =========================================================================
        private static bool IsInBattleScene()
        {
            return SimpleSingletonProvider<SceneManager>.hasInstance
                && SimpleSingletonProvider<SceneManager>.inst.currentType != null
                && SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
        }

        private static bool IsInBattleContext()
        {
            bool inBattleScene = IsInBattleScene();
            bool inActiveRoom = false;
            bool isSpectating = false;
            bool isReplay = false;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    GameLogicManager logic = SimpleSingletonProvider<GameLogicManager>.inst;
                    if (logic != null)
                    {
                        if (logic.room?.roomController != null)
                        {
                            RoomStateType state = logic.room.roomController.roomStateType;
                            inActiveRoom = state == RoomStateType.RUNNING || state == RoomStateType.SETTLEMENT;
                        }
                        isSpectating = logic.watch != null && logic.watch.PlayerIsWatcher();
                        isReplay = logic.replay != null && logic.replay.Session != null && logic.replay.Session.IsReplay;
                    }
                }
            }
            catch { }
            return BattleProfilePolicy.ShouldGuardBattleAccountWindow(inBattleScene, inActiveRoom, isSpectating, isReplay);
        }

        private static bool IsSelf(long playerId)
        {
            try
            {
                return playerId > 0L
                    && SimpleSingletonProvider<GameLogicManager>.hasInstance
                    && SimpleSingletonProvider<GameLogicManager>.inst?.account != null
                    && SimpleSingletonProvider<GameLogicManager>.inst.account.IsSelf(playerId);
            }
            catch
            {
                return false;
            }
        }

        private static string SafeNick(RoomPlayer rp, bool isSelf)
        {
            string raw = null;
            try { raw = rp.GetNick(!isSelf); } catch { }
            return BattleProfilePolicy.ResolveDisplayNick(raw, rp.Id);
        }

        private static int SafeLevel(RoomPlayer rp)
        {
            try { return rp.Level; } catch { return 1; }
        }

        private static string SafeHeadUrl(RoomPlayer rp)
        {
            try { return rp.HeadURL() ?? string.Empty; } catch { return string.Empty; }
        }

        private static ValueTuple<string, bool> SafeAccountBackgroundUrl(RoomPlayer rp)
        {
            try
            {
                ValueTuple<string, bool> bg = rp.AccountBackgroundURL();
                return new ValueTuple<string, bool>(bg.Item1 ?? string.Empty, bg.Item2);
            }
            catch
            {
                return new ValueTuple<string, bool>(string.Empty, false);
            }
        }

        private static void ShowTip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance && SimpleSingletonProvider<UIManager>.inst?.systemTips != null)
                {
                    SimpleSingletonProvider<UIManager>.inst.systemTips.ShowTips(text);
                }
            }
            catch { }
        }
    }
}
