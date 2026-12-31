using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Companion QoL helpers bundled cleanly inside `action-assist` (zero Harmony, PC + Android PE):
    /// 1) Hover preview for 遥控骰子 (20005) &amp; 命运的指引 (20032), and for the skill button of 玲玲 (128), using XingShu's MoveAssistMath;
    /// 2) Own move-speed bonus below the skill button, left of the native move button (see PlayerMoveMark and PlayerMoveSpeed);
    /// 3) Surgical suppression of the star-up top tip (UITipsWindow.com_RoundStart matching localized 1010007);
    /// 4) Leaving the shops in which the player can buy nothing (see ShopSkipPolicy), and, only for whoever asks for it, always
    ///    leaving the card shop and never fighting a monster by choice. As long as one of these two is on, a small mark on the
    ///    board says so and turns it off. When one of them would cost the player something, it asks first (see SkipAsk).
    /// </summary>
    internal sealed class ActionAssistBattleHelpers
    {
        private static readonly BindingFlags NonPubInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo FieldChallengeSn = typeof(FightWindow).GetField("challengeActionSn", NonPubInst);
        private static readonly FieldInfo FieldAttacker = typeof(FightWindow).GetField("_AttackerData", NonPubInst);
        private static readonly FieldInfo FieldDefender = typeof(FightWindow).GetField("_DefenderData", NonPubInst);
        // The game hands these out as well, but only as a type from an assembly that is not referenced here.
        private static readonly FieldInfo FieldClocks = typeof(OperationTimer).GetField("timerDict", BindingFlags.Static | BindingFlags.NonPublic);

        private const int CardIdRemoteDice = 20005;
        private const int CardIdDestinyGuide = 20032;
        private const int SkillCharge = 12801, SkillChargePve = 12802;
        private const double AutoSkipClickDelay = 0.14;
        // The skill of a monster that gives a bad state to whoever lets it go, and the mutator under which leaving the card shop without a card costs coins.
        private const int LetGoSkill = 107712, ShopFeeMutator = 60253;

        private bool _handHoverEnabled = XingShuConfigKeys.ActionAssistHandHoverPreviewDefault;
        private bool _speedBadgeEnabled = XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault;
        private bool _hideUpgradeTipEnabled = XingShuConfigKeys.ActionAssistHideUpgradeTipDefault;
        private bool _autoSkipShop = XingShuConfigKeys.ActionAssistAutoSkipShopDefault;
        private bool _autoSkipMonster = XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault;
        private float _iconScale = XingShuConfigKeys.ActionAssistIconScaleDefault;

        // Hand-card hover preview state
        private const double HoverRefresh = 0.2;
        private readonly LandingPreviewView _landingPreview = new LandingPreviewView();
        private double _nextHoverPlan;
        // It is about the skill, not about a card.
        private bool _hoverSkill;

        // Own move-speed bonus beside the move button
        private readonly PlayerMoveMark _speedMark = new PlayerMoveMark();
        private double _nextSpeedTick;
        private readonly PlayerMoveSpeed _moveSpeed = new PlayerMoveSpeed();

        // Upgrade tip cache
        private string _upgradeTipText;

        // Auto-skip shop & monster dedupe state
        private long _seenShopSn;
        private double _seenShopAt;
        private long _handledShopSn;
        private readonly bool[] _skipPoor = new bool[4];
        private static readonly ShopClock CardClock = new ShopClock();
        private readonly ShopSkip[] _poorShops = { new ShopSkip(), new ShopSkip(), new ShopSkip(), new ShopSkip() };
        private readonly PanelGuard _shopGuard = new PanelGuard("shops");
        private long _seenChallengeSn;
        private double _seenChallengeAt;
        private long _handledChallengeSn;

        // Asking before one of the two costs something
        private bool _asksFirst = XingShuConfigKeys.ActionAssistSkipAsksFirstDefault;
        private readonly SkipAsk _ask = new SkipAsk();
        private readonly SkipAskView _askView;
        private readonly PanelGuard _askGuard = new PanelGuard("skip costs");

        internal ActionAssistBattleHelpers() => _askView = new SkipAskView(_ask.Anyway);

        // Clickable/tappable status pill for Auto-Skip toggles
        private GComponent _skipStatusLayer;
        private GComponent _skipStatusPill;
        private string _lastSkipPillSig = string.Empty;

        internal void Configure(
            bool handHover,
            bool speedBadge,
            bool hideUpgradeTip,
            bool autoSkipShop,
            bool autoSkipMonster,
            bool asksFirst,
            bool[] skipPoor,
            float iconScale)
        {
            _handHoverEnabled = handHover;
            _speedBadgeEnabled = speedBadge;
            _hideUpgradeTipEnabled = hideUpgradeTip;
            _autoSkipShop = autoSkipShop;
            _autoSkipMonster = autoSkipMonster;
            _asksFirst = asksFirst;
            Array.Copy(skipPoor, _skipPoor, _skipPoor.Length);
            _iconScale = Mathf.Clamp(iconScale, XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);

            if (!_handHoverEnabled) StopHoverPreview();
            _nextHoverPlan = 0d;
            if (!_speedBadgeEnabled) _speedMark.Drop();
            _lastSkipPillSig = string.Empty;
        }

        internal void Tick(
            bool masterEnabled,
            Func<int, MoveAssistPlan> planBuilder,
            LandingBoard board,
            Action<bool> onShopToggleChanged,
            Action<bool> onMonsterToggleChanged)
        {
            if (!masterEnabled)
            {
                StopHoverPreview();
                _speedMark.Drop();
            }

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var sceneMgr = SimpleSingletonProvider<SceneManager>.inst;
            bool inBattle = gm != null
                && sceneMgr != null
                && sceneMgr.currentType != null
                && sceneMgr.currentType.Value == SceneType.Battle
                && gm.room?.roomController?.roomStateType == RoomStateType.RUNNING
                && gm.battle != null
                && (gm.replay == null || gm.replay.Session == null || !gm.replay.Session.IsReplay);

            if (!inBattle)
            {
                DisposeVisuals();
                ResetBattleSessionState();
                return;
            }

            double now = ThinkingClock.RealSeconds();

            // 2. Suppress star-up top tip (non-lazy via ShownNativeWindows)
            if (masterEnabled && _hideUpgradeTipEnabled)
            {
                TickSuppressUpgradeTip();
            }

            // 3. Auto-skip shop & monster challenge
            _ask.Follow(gm.room.curRoomInfo?.info?.Id ?? 0L, gm.room.curRoomInfo?.info?.StartTime ?? 0L);
            if (_autoSkipShop) TickAutoSkipShop(gm, now);
            else _ask.EndVisit();
            TickPoorShops(gm, now);
            if (_autoSkipMonster) TickAutoSkipMonster(gm, now);
            _askView.Tick();

            // 4. Own move-speed bonus below the skill button, left of the move button
            if (masterEnabled && _speedBadgeEnabled)
            {
                if (now >= _nextSpeedTick)
                {
                    _nextSpeedTick = now + 0.22f;
                    ReadMoveSpeed(gm);
                }
                _speedMark.Tick(gm.battle.handCard?.UIObject);
            }

            // 5. Clickable/tappable Auto-Skip status pill
            TickSkipStatusPill(gm, onShopToggleChanged, onMonsterToggleChanged);

            // 6. Hand-card hover preview for 遥控骰子 (20005) & 命运的指引 (20032)
            if (masterEnabled && _handHoverEnabled) TickHandHoverPreview(gm, now, planBuilder, board);
            _landingPreview.Tick();
        }

        internal void Dispose()
        {
            DisposeVisuals();
            CardClock.Ready(null, false, 0d);
            ResetBattleSessionState();
        }

        private void DisposeVisuals()
        {
            _landingPreview.Drop();
            _askView.Close();
            _nextHoverPlan = 0d;
            _speedMark.Drop();
            DestroySkipStatusPill();
        }

        private void ResetBattleSessionState()
        {
            _seenShopSn = 0L;
            _handledShopSn = 0L;
            _seenChallengeSn = 0L;
            _handledChallengeSn = 0L;
            foreach (ShopSkip skip in _poorShops) skip.End();
            _moveSpeed.Clear();
            _speedMark.Set(0, 0);
        }

        // =====================================================================
        // 1. Hover Preview (cards 20005 遥控骰子 / 20032 命运的指引, skill 12801 / 12802 阻拦冲撞)
        // =====================================================================

        private void TickHandHoverPreview(
            GameLogicManager gm,
            double now,
            Func<int, MoveAssistPlan> planBuilder,
            LandingBoard board)
        {
            bool card = FindStepControlCard(gm, out bool inHand), free = MayLinger(gm);
            int most = SkillSteps(gm);
            float over = -1f;
            bool skill = !card && free && most > 0 && OnSkillButton(gm, out over);
            if ((card || skill) && skill != _hoverSkill)
            {
                _hoverSkill = skill;
                _nextHoverPlan = 0d;
            }
            if (planBuilder == null || GRoot.inst == null
                || !_landingPreview.Holds(card || skill, free && (_hoverSkill ? most > 0 : inHand))
                || ActionAssistRouteBridge.IsMidMoveModalOpen()
                || gm.watch != null && gm.watch.PlayerIsWatcher())
            {
                StopHoverPreview();
                return;
            }
            // The board only has to be read again every now and then. Until then it stays as it is.
            if (now < _nextHoverPlan) return;
            _nextHoverPlan = now + HoverRefresh;
            var plan = planBuilder(_hoverSkill ? most : 6);
            if (plan == null || !plan.Slots.Exists(slot => slot.Outcomes.Count > 0))
            {
                _landingPreview.Hide();
                return;
            }
            _landingPreview.Show(plan, Mathf.Clamp(_iconScale, 0.75f, 1.35f), board, over);
        }

        private void StopHoverPreview()
        {
            _nextHoverPlan = 0d;
            _landingPreview.Hide();
        }

        // How many steps the own skill lets one choose, while it can be used. The game has a single one of that kind.
        private static int SkillSteps(GameLogicManager gm)
        {
            try
            {
                Character self = gm.battle?.GetSelfPlayerData()?.CharacterInst;
                if (self?.skill == null || self.skill.skillId != SkillCharge && self.skill.skillId != SkillChargePve || !self.activeSkillVail) return 0;
                var numbers = self.skill.skillConfig?.Params;
                return numbers != null && numbers.Count > 1 ? Mathf.Clamp(numbers[1], 0, 9) : 0;
            }
            catch { return 0; }
        }

        // A finger does not rest on the button, it presses it. over: its middle, for the window to be near it.
        private static bool OnSkillButton(GameLogicManager gm, out float over)
        {
            over = -1f;
            GObject button = gm.battle?.handCard?.UIObject?.com_Skill?.btn_Skill;
            if (Stage.touchScreen || !Engine.MonsterHeadBadgeHost.OnScreen(button)) return false;
            // The local origin is the pivot when that is the anchor.
            Vector2 corner = button.pivotAsAnchor ? -Vector2.Scale(button.pivot, button.size) : Vector2.zero;
            Vector2 at = button.GlobalToLocal(Stage.inst.touchPosition) - corner;
            if (!(at.x >= 0f && at.y >= 0f && at.x <= button.width && at.y <= button.height)) return false;
            over = GRoot.inst.GlobalToLocal(button.LocalToGlobal(corner + new Vector2(button.width * .5f, 0f))).x;
            return true;
        }

        // Whether one of them is raised.
        private static bool FindStepControlCard(GameLogicManager gm, out bool inHand)
        {
            inHand = false;
            try
            {
                var container = gm.battle?.handCard?.UIObject?.container_Card;
                if (container == null || container.isDisposed) return false;
                for (int i = 0; i < container.numChildren; i++)
                {
                    if (!(container.GetChildAt(i) is UIHandCard_Button_Card card)) continue;
                    if (card.isDisposed || !card.visible || card.IsRelease) continue;
                    if (card.com_Card == null || !card.com_Card.visible) continue;
                    if (card.CardData == null) continue;

                    bool raised = card.sortingOrder == 100;
                    int cid = card.CardData.CardId, config = card._config?.Id ?? 0;
                    bool found = cid == CardIdRemoteDice || cid == CardIdDestinyGuide || config == CardIdRemoteDice || config == CardIdDestinyGuide;
                    if (!found && raised && card._config != null)
                    {
                        string loc = UIHelper.GetLocal(card._config.NameID, UIStringType.Card);
                        found = !string.IsNullOrEmpty(loc) && (loc.Contains("遥控骰子") || loc.Contains("命运的指引") || loc.Contains("命运指引"));
                    }
                    if (!found) continue;
                    inHand = true;
                    if (raised) return true;
                }
            }
            catch { }
            return false;
        }

        // Without the pointer on the card nothing else would close the preview once something new begins.
        private static bool MayLinger(GameLogicManager gm)
        {
            try
            {
                Character self = gm.battle?.GetSelfPlayerData()?.CharacterInst;
                return (self == null || self.canStep == 0) && !PlayerPanelRows.Covered;
            }
            catch { return false; }
        }

        // =====================================================================
        // 2. Own Move-Speed Bonus Beside the Move Button (the number of PlayerMoveSpeed)
        // =====================================================================

        private void ReadMoveSpeed(GameLogicManager gm)
        {
            try
            {
                var self = gm.battle?.GetSelfPlayerData();
                int less = self?.Property?.ExtraMinusMovePoint != null ? self.Property.ExtraMinusMovePoint.Value : 0;
                _speedMark.Set(_moveSpeed.Read(self), Math.Max(0, less));
            }
            catch { }
        }

        // =====================================================================
        // 3. Hide Star-Up Top Tip (Zero-Lazy ShownNativeWindows)
        // =====================================================================

        private void TickSuppressUpgradeTip()
        {
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                var tipsWin = ShownNativeWindows.Find<TipsWindow>(uiMgr);
                if (tipsWin == null) return;
                if (!(tipsWin.contentPane is UITipsWindow ui) || ui.isDisposed) return;
                var top = ui.com_RoundStart;
                if (top == null || top.isDisposed || !top.visible || top.txt_Title == null) return;

                if (_upgradeTipText == null)
                {
                    _upgradeTipText = UIHelper.GetLocal(1010007, UIStringType.GUI) ?? string.Empty;
                }
                if (!string.IsNullOrEmpty(_upgradeTipText) && top.txt_Title.text == _upgradeTipText)
                {
                    top.visible = false;
                }
            }
            catch { }
        }

        // =====================================================================
        // 4. Auto-Skip Shop & Auto-Skip Monster Challenge
        // =====================================================================

        // The player goes on and on, whatever there is. Only the card shop has that.
        private void TickAutoSkipShop(GameLogicManager gm, double now)
        {
            try
            {
                var act = gm.land?.CardShopAction;
                if (act == null || gm.account != null && !gm.account.IsSelf(act.PlayerId)) _ask.EndVisit();
                if (act == null || act.Sn == 0L || gm.account == null || !gm.account.IsSelf(act.PlayerId)) return;
                // Whoever has opened it from afar wants to see it.
                ShopOffer offer = OwnShops.Get(ShopKind.Cards);
                if (offer != null && offer.Sn == act.Sn && offer.Remote) return;
                GObject leave = ShopExit(ShopKind.Cards);
                if (leave == null || act.Sn == _handledShopSn) return;

                if (_seenShopSn != act.Sn)
                {
                    _seenShopSn = act.Sn;
                    _seenShopAt = now;
                    return;
                }
                if (now - _seenShopAt < AutoSkipClickDelay) return;

                int fee = ShopFee(gm, offer != null && offer.Sn == act.Sn ? offer : null);
                if (_ask.AsksForShop(_asksFirst, fee > 0, out bool stays)) _askView.Ask(SkipCost.Shop, leave, SkipAskSlip.ShopSays(fee));
                if (stays) return;

                _handledShopSn = act.Sn;
                leave.onClick.Call();
            }
            catch { }
        }

        // What the player loses by leaving the card shop now, or 0.
        private int ShopFee(GameLogicManager gm, ShopOffer offer)
        {
            try
            {
                if (gm.room.curRoomInfo?.RoomTerms == null || !gm.room.curRoomInfo.RoomTerms.Contains(ShopFeeMutator)) return 0;
                int fee = StaticConfigure.Mutator?.InfoDict != null
                    && StaticConfigure.Mutator.InfoDict.TryGetValue(ShopFeeMutator, out var mutator)
                    && mutator?.Params != null && mutator.Params.Count > 0
                    ? Math.Abs(mutator.Params[0]) : 2;
                int gold = gm.battle.GetSelfPlayerData()?.Property?.gold?.Value ?? 0;
                return SkipAsk.FeeMatters(fee, gold, offer, _ask.Asked) ? Math.Min(fee, gold) : 0;
            }
            catch (Exception ex)
            {
                _askGuard.Report(ex);
                return 0;
            }
        }

        // The bad state the player gets for letting this monster go, or null.
        private string LetGoState(BattlePlayerData monster)
        {
            try
            {
                if (monster.player?.Hero == null || StaticConfigure.Monster?.InfoDict == null
                    || !StaticConfigure.Monster.InfoDict.TryGetValue(monster.player.Hero.HeroId, out var info)
                    || info.GetBattlePassiveSkills()?.Contains(LetGoSkill) != true) return null;
                string name = StaticConfigure.Skill?.InfoDict != null
                    && StaticConfigure.Skill.InfoDict.TryGetValue(LetGoSkill, out var skill)
                    && skill?.Params != null && skill.Params.Count > 0
                    ? GameTextResolver.GetBuffName(skill.Params[0]) : "";
                return string.IsNullOrEmpty(name) ? "问题学生" : name.Trim('【', '】');
            }
            catch (Exception ex)
            {
                _askGuard.Report(ex);
                return null;
            }
        }

        // The shops in which there is nothing to be had for the coins of the player.
        private void TickPoorShops(GameLogicManager gm, double now)
        {
            for (int i = 0; i < _poorShops.Length; i++)
            {
                if (!_skipPoor[i])
                {
                    _poorShops[i].End();
                    continue;
                }
                try { TickPoorShop(gm, (ShopKind)i, _poorShops[i], now); }
                catch (Exception ex) { _shopGuard.Report(ex); }
            }
        }

        private static void TickPoorShop(GameLogicManager gm, ShopKind kind, ShopSkip skip, double now)
        {
            // While coins are being given away, the shop is hidden, but the visit goes on.
            if (ShownNativeWindows.Find<ATMWindow>(SimpleSingletonProvider<UIManager>.inst) != null) return;
            ShopOffer offer = OwnShops.Get(kind);
            if (kind == ShopKind.Cards)
            {
                // The number becomes 0 as soon as something has been asked of the server, and all of it goes when the shop closes.
                var act = gm.land?.CardShopAction;
                if (act == null)
                {
                    skip.End();
                    return;
                }
                if (offer == null || act.Sn != offer.Sn) return;
            }
            else if (offer == null || OwnShops.Answered(offer.Sn))
            {
                if (offer != null) OwnShops.Forget(kind, offer.Sn);
                skip.End();
                return;
            }
            GObject leave = ShopExit(kind);
            BattlePlayerData self = gm.battle.GetSelfPlayerData();
            if (leave == null || self?.Property?.gold == null) return;
            int gold = self.Property.gold.Value;
            if (!skip.Leaves(offer, gold, now, SkipAnimationRuntime.ClockSpeed, out bool first)) return;
            leave.onClick.Call();
            if (first) ShowToast("星币不够，已离开" + ShopName(kind) + "（最低 " + offer.Cheapest + "，你有 " + gold + "）");
        }

        private static string ShopName(ShopKind kind) =>
            kind == ShopKind.Cards ? "卡牌商店" : kind == ShopKind.Chips ? "筹码商店" : kind == ShopKind.Candy ? "糖果商店" : "植物商店";

        // The button for leaving a shop that is open, or null as long as it cannot be pressed.
        private static GObject ShopExit(ShopKind kind)
        {
            UIManager ui = SimpleSingletonProvider<UIManager>.inst;
            if (ui == null || ShownNativeWindows.Find<ATMWindow>(ui) != null) return null;
            GObject button = null;
            switch (kind)
            {
                case ShopKind.Cards: button = (ShownNativeWindows.Find<LandShopWindow>(ui)?.contentPane as UILandShopWindow)?.btn_Leave; break;
                case ShopKind.Chips: button = (ShownNativeWindows.Find<LandRelicWindow>(ui)?.contentPane as UILandRelicWindow)?.btn_Cancel; break;
                case ShopKind.Candy: button = (ShownNativeWindows.Find<LandVendorWindow>(ui)?.contentPane as UILandVendorWindow)?.btn_Cancel; break;
                case ShopKind.Plants: button = (ShownNativeWindows.Find<LandBuildShopWindow>(ui)?.contentPane as UILandBuildShopWindow)?.btn_Cancel; break;
            }
            if (button == null || button.isDisposed || !button.visible || !button.touchable) return null;
            GameLogicManager gm = SimpleSingletonProvider<GameLogicManager>.inst;
            LandLogic land = gm?.land;
            if (kind == ShopKind.Cards && !CardClock.Ready(land?.CardShopAction, ClockRuns(gm), ThinkingClock.RealSeconds())) return null;
            return button;
        }

        // The card shop can be left before the game has set the clock for it, because an effect is loaded in between. That clock would then
        // run for a request that is over already, and when it ends, it answers for whichever card shop is open by then.
        private static bool ClockRuns(GameLogicManager gm)
        {
            long sn = gm?.land?.CardShopAction?.Sn ?? 0L;
            RoomInfo room = gm?.room?.curRoomInfo;
            if (sn == 0L || room == null) return false;
            // In these the game sets no clock, see OperationTimer.ActionDownTime and TutorialLandPveshop.
            if (FieldClocks == null || room.IsCampaign() || room.MapType == 2 || room.MapType == 10 || room.MapType == 13) return true;
            return FieldClocks.GetValue(null) is IDictionary clocks && clocks.Contains(sn);
        }

        private void TickAutoSkipMonster(GameLogicManager gm, double now)
        {
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                var fightWin = ShownNativeWindows.Find<FightWindow>(uiMgr);
                if (fightWin == null) return;
                if (!(fightWin.contentPane is UIFightWindow ui) || ui.isDisposed) return;
                // Only during STEP_CHALLENGE (selectedIndex == 1)
                if (ui.step == null || ui.step.selectedIndex != 1) return;

                long sn = FieldChallengeSn != null ? Convert.ToInt64(FieldChallengeSn.GetValue(fightWin)) : 0L;
                if (sn == 0L || sn == _handledChallengeSn) return;

                var attacker = FieldAttacker?.GetValue(fightWin) as BattlePlayerData;
                var defender = FieldDefender?.GetValue(fightWin) as BattlePlayerData;
                if (attacker?.player == null || defender == null) return;
                if (gm.account == null || !gm.account.IsSelf(attacker.player.Id)) return;
                // Strictly ONLY skip Monster challenges (CharacterType.Monster == 2); NEVER auto-skip PvP!
                if (defender.characterType != CharacterType.Monster) return;

                if (_seenChallengeSn != sn)
                {
                    _seenChallengeSn = sn;
                    _seenChallengeAt = now;
                    return;
                }
                if (now - _seenChallengeAt < AutoSkipClickDelay) return;

                var btn = ui.com_LaunchPK?.btn_Leave;
                // Respect forced fights where btn_Leave is grayed or hidden
                if (btn == null || btn.isDisposed || !btn.visible || !btn.touchable || btn.grayed) return;

                string state = LetGoState(defender);
                if (_ask.AsksForMonster(_asksFirst, state != null))
                {
                    _askView.Ask(SkipCost.Monster, btn, SkipAskSlip.MonsterSays(state));
                    return;
                }

                _handledChallengeSn = sn;
                btn.onClick.Call();
            }
            catch { }
        }

        // =====================================================================
        // 5. Clickable/Tappable In-Battle Quick Status Pill (PC + Android PE!)
        // =====================================================================

        private void TickSkipStatusPill(GameLogicManager gm, Action<bool> onShopToggle, Action<bool> onMonsterToggle)
        {
            if (!_autoSkipShop && !_autoSkipMonster)
            {
                DestroySkipStatusPill();
                return;
            }
            if (GRoot.inst == null) return;

            string sig = $"{_autoSkipShop}|{_autoSkipMonster}";
            if (_skipStatusLayer == null || _skipStatusLayer.isDisposed || _skipStatusLayer.parent != GRoot.inst
                || _skipStatusPill == null || _skipStatusPill.isDisposed || sig != _lastSkipPillSig)
            {
                _lastSkipPillSig = sig;
                RebuildSkipStatusPill(onShopToggle, onMonsterToggle);
            }

            if (_skipStatusLayer != null && !_skipStatusLayer.isDisposed && _skipStatusPill != null && !_skipStatusPill.isDisposed)
            {
                _skipStatusLayer.SetXY(0f, 0f);
                if (_skipStatusLayer.width != GRoot.inst.width || _skipStatusLayer.height != GRoot.inst.height)
                {
                    _skipStatusLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                }
                // During a fight there is nothing to skip, and the list it belongs to is folded away: it would lie in the corner.
                bool fighting = gm.fight != null && gm.fight.fightStatus
                    || ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst) != null;
                _skipStatusLayer.visible = !fighting;
                if (fighting) return;
                PositionSkipStatusPill(gm);
                _skipStatusPill.visible = true;
            }
        }

        private void RebuildSkipStatusPill(Action<bool> onShopToggle, Action<bool> onMonsterToggle)
        {
            DestroySkipStatusPill();
            if (GRoot.inst == null) return;

            bool mobile = Application.isMobilePlatform;
            float h = mobile ? 34f : 28f;
            float gap = 6f;
            float pad = 6f;

            var layer = new GComponent
            {
                name = "__xs_action_skip_pill_layer__",
                opaque = false,
                touchable = true,
                sortingOrder = 520,
            };
            layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(layer);

            var root = new GComponent
            {
                name = "__xs_action_skip_pill__",
                opaque = true,
                touchable = true,
            };

            float curX = pad;
            var chips = new List<GComponent>(2);
            if (_autoSkipShop)
            {
                chips.Add(BuildMiniToggleChip("总是跳店 ✓", h - 6f, ComicChrome.CyanDeep, ComicChrome.Cyan, () =>
                {
                    _autoSkipShop = false;
                    onShopToggle?.Invoke(false);
                    ShowToast("自动跳过：已停用“总是离开卡牌商店”");
                }));
            }
            if (_autoSkipMonster)
            {
                chips.Add(BuildMiniToggleChip("总是放怪 ✓", h - 6f, ComicChrome.AmberDeep, ComicChrome.Amber, () =>
                {
                    _autoSkipMonster = false;
                    onMonsterToggle?.Invoke(false);
                    ShowToast("自动跳过：已停用“总是放过怪物”");
                }));
            }

            for (int i = 0; i < chips.Count; i++)
            {
                chips[i].SetXY(curX, 3f);
                curX += chips[i].width + gap;
            }
            float totalW = Mathf.Max(90f, curX - gap + pad);
            root.SetSize(totalW, h);

            ComicChrome.AddPlate(root, 0f, 0f, totalW, h,
                faceRgb: ComicChrome.Face, corner: 9f, rim: 2.4f, dieCut: true, halftone: true);
            for (int i = 0; i < chips.Count; i++) root.AddChild(chips[i]);

            layer.AddChild(root);
            XingShuOverlayInput.Protect(root);
            _skipStatusLayer = layer;
            _skipStatusPill = root;
        }

        private static GComponent BuildMiniToggleChip(string text, float h, int faceRgb, int ringRgb, Action onClick)
        {
            int fs = Application.isMobilePlatform ? 14 : 12;
            float w = text.Length * (fs * 0.85f) + 20f;
            var chip = new GComponent { opaque = true, touchable = true };
            chip.SetSize(w, h);
            ComicChrome.AddPlate(chip, 0f, 0f, w, h,
                faceRgb: faceRgb, corner: 6f, rim: 2.0f, halftone: false, innerRingRgb: ringRgb, innerRingW: 1.4f);

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = text,
            };
            ComicChrome.ApplyLabelStyle(lbl, fs, ComicChrome.Text, bold: true, stroke: 1.3f);
            lbl.SetSize(w, h);
            chip.AddChild(lbl);

            chip.onClick.Add(ctx =>
            {
                ctx?.StopPropagation();
                try { onClick?.Invoke(); } catch { }
            });
            return chip;
        }

        private void PositionSkipStatusPill(GameLogicManager gm)
        {
            if (_skipStatusPill == null || _skipStatusPill.isDisposed || GRoot.inst == null) return;
            float x = 24f;
            float y = GRoot.inst.height - _skipStatusPill.height - 148f;
            try
            {
                var listBuff = gm.battle?.battleInfo?.UIObject?.list_Buff;
                if (listBuff != null && !listBuff.isDisposed)
                {
                    Vector2 gPos = listBuff.LocalToGlobal(Vector2.zero);
                    Vector2 local = GRoot.inst.GlobalToLocal(gPos);
                    x = local.x;
                    y = local.y - _skipStatusPill.height - 10f;
                }
            }
            catch { }
            x = Mathf.Clamp(x, 12f, Mathf.Max(12f, GRoot.inst.width - _skipStatusPill.width - 12f));
            y = Mathf.Clamp(y, 12f, Mathf.Max(12f, GRoot.inst.height - _skipStatusPill.height - 12f));
            _skipStatusPill.SetXY(x, y);
        }

        private void DestroySkipStatusPill()
        {
            if (_skipStatusPill != null)
            {
                try { if (!_skipStatusPill.isDisposed) _skipStatusPill.Dispose(); } catch { }
                _skipStatusPill = null;
            }
            if (_skipStatusLayer != null)
            {
                try { if (!_skipStatusLayer.isDisposed) _skipStatusLayer.Dispose(); } catch { }
                _skipStatusLayer = null;
            }
            _lastSkipPillSig = string.Empty;
        }

        private static void ShowToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr != null && uiMgr.systemTips != null) uiMgr.systemTips.ShowTips(msg);
            }
            catch { }
        }
    }
}
