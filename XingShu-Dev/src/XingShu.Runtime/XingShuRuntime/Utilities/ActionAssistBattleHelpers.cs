using System;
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
using XingShuRuntime.Targeting;

namespace XingShuRuntime.Utilities
{
    /// <summary>
    /// Companion QoL helpers bundled cleanly inside `action-assist` (zero Harmony, PC + Android PE):
    /// 1) Hand-card hover preview for 遥控骰子 (20005) &amp; 命运的指引 (20032) using XingShu's MoveAssistMath;
    /// 2) Own move-speed bonus below the skill button, left of the native move button (see PlayerMoveMark and PlayerMoveSpeed);
    /// 3) Surgical suppression of the star-up top tip (UITipsWindow.com_RoundStart matching localized 1010007);
    /// 4) Auto-skip shop (hotkey O) &amp; auto-skip monster challenge (hotkey K) with zero-lazy ShownNativeWindows
    ///    and a clickable/tappable in-battle quick status pill (works without a keyboard on Android PE!).
    /// </summary>
    internal sealed class ActionAssistBattleHelpers
    {
        private static readonly BindingFlags NonPubInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo FieldChallengeSn = typeof(FightWindow).GetField("challengeActionSn", NonPubInst);
        private static readonly FieldInfo FieldAttacker = typeof(FightWindow).GetField("_AttackerData", NonPubInst);
        private static readonly FieldInfo FieldDefender = typeof(FightWindow).GetField("_DefenderData", NonPubInst);

        private const int CardIdRemoteDice = 20005;
        private const int CardIdDestinyGuide = 20032;
        private const double AutoSkipClickDelay = 0.14;

        private bool _handHoverEnabled = XingShuConfigKeys.ActionAssistHandHoverPreviewDefault;
        private bool _speedBadgeEnabled = XingShuConfigKeys.ActionAssistMoveSpeedBadgeDefault;
        private bool _hideUpgradeTipEnabled = XingShuConfigKeys.ActionAssistHideUpgradeTipDefault;
        private bool _autoSkipShop = XingShuConfigKeys.ActionAssistAutoSkipShopDefault;
        private bool _autoSkipMonster = XingShuConfigKeys.ActionAssistAutoSkipMonsterDefault;
        private float _iconScale = XingShuConfigKeys.ActionAssistIconScaleDefault;

        // Hand-card hover preview state
        private GComponent _hoverLayer;
        private GComponent _hoverRoot;
        private string _lastHoverSig = string.Empty;
        private double _nextHoverTick;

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
        private long _seenChallengeSn;
        private double _seenChallengeAt;
        private long _handledChallengeSn;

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
            float iconScale)
        {
            _handHoverEnabled = handHover;
            _speedBadgeEnabled = speedBadge;
            _hideUpgradeTipEnabled = hideUpgradeTip;
            _autoSkipShop = autoSkipShop;
            _autoSkipMonster = autoSkipMonster;
            _iconScale = Mathf.Clamp(iconScale, XingShuConfigKeys.ActionAssistIconScaleMin, XingShuConfigKeys.ActionAssistIconScaleMax);

            if (!_handHoverEnabled) HideHoverPreview();
            if (!_speedBadgeEnabled) _speedMark.Drop();
            _lastSkipPillSig = string.Empty;
        }

        internal void Tick(
            bool masterEnabled,
            Func<int, MoveAssistPlan> planBuilder,
            Func<int, string> landIconResolver,
            Func<int, bool> selfBornChecker,
            Action<bool> onShopToggleChanged,
            Action<bool> onMonsterToggleChanged)
        {
            if (!masterEnabled)
            {
                HideHoverPreview();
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

            // 1. Hotkeys for Auto-Skip Shop (O) and Auto-Skip Monster (K) — guarded by fixed IsTextEntryActive!
            if (XingShuHotkeys.TryConsume(XingShuShortcut.ActionAssistSkipShop, "XingShu.ActionAssist.SkipShop"))
            {
                bool next = !_autoSkipShop;
                _autoSkipShop = next;
                onShopToggleChanged?.Invoke(next);
                ShowToast(next ? "行动辅助：已开启「自动跳过商店」" : "行动辅助：已关闭「自动跳过商店」");
            }
            if (XingShuHotkeys.TryConsume(XingShuShortcut.ActionAssistSkipMonster, "XingShu.ActionAssist.SkipMonster"))
            {
                bool next = !_autoSkipMonster;
                _autoSkipMonster = next;
                onMonsterToggleChanged?.Invoke(next);
                ShowToast(next ? "行动辅助：已开启「自动放过怪物」" : "行动辅助：已关闭「自动放过怪物」");
            }

            // 2. Suppress star-up top tip (non-lazy via ShownNativeWindows)
            if (masterEnabled && _hideUpgradeTipEnabled)
            {
                TickSuppressUpgradeTip();
            }

            // 3. Auto-skip shop & monster challenge
            if (_autoSkipShop) TickAutoSkipShop(gm, now);
            if (_autoSkipMonster) TickAutoSkipMonster(gm, now);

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
            if (masterEnabled && _handHoverEnabled && now >= _nextHoverTick)
            {
                _nextHoverTick = now + 0.12f;
                TickHandHoverPreview(gm, planBuilder, landIconResolver, selfBornChecker);
            }
            else if (!_handHoverEnabled && _hoverRoot != null)
            {
                HideHoverPreview();
            }
        }

        internal void Dispose()
        {
            DisposeVisuals();
            ResetBattleSessionState();
        }

        private void DisposeVisuals()
        {
            HideHoverPreview();
            _speedMark.Drop();
            DestroySkipStatusPill();
        }

        private void ResetBattleSessionState()
        {
            _seenShopSn = 0L;
            _handledShopSn = 0L;
            _seenChallengeSn = 0L;
            _handledChallengeSn = 0L;
            _moveSpeed.Clear();
            _speedMark.Set(0, 0);
        }

        // =====================================================================
        // 1. Hand-Card Hover Preview (20005 遥控骰子 / 20032 命运的指引)
        // =====================================================================

        private void TickHandHoverPreview(
            GameLogicManager gm,
            Func<int, MoveAssistPlan> planBuilder,
            Func<int, string> landIconResolver,
            Func<int, bool> selfBornChecker)
        {
            if (planBuilder == null || GRoot.inst == null)
            {
                HideHoverPreview();
                return;
            }
            if (ActionAssistRouteBridge.IsMidMoveModalOpen())
            {
                HideHoverPreview();
                return;
            }
            if (gm.watch != null && gm.watch.PlayerIsWatcher())
            {
                HideHoverPreview();
                return;
            }

            UIHandCard_Button_Card hovered = FindHoveredStepControlCard(gm);
            if (hovered == null)
            {
                HideHoverPreview();
                return;
            }

            var plan = planBuilder(6);
            if (plan == null || plan.Slots.Count == 0)
            {
                HideHoverPreview();
                return;
            }

            string cardTitle = ResolveStepCardTitle(hovered);
            string sig = $"{cardTitle}|{plan.StartNodeId}|{plan.Slots.Count}|{Mathf.RoundToInt(_iconScale * 100f)}";
            for (int i = 0; i < plan.Slots.Count; i++)
            {
                var slot = plan.Slots[i];
                sig += "|" + slot.DicePoint + ":";
                for (int k = 0; k < slot.Outcomes.Count && k < 5; k++)
                {
                    var o = slot.Outcomes[k];
                    sig += o.LandingNodeId + (o.LandingHasMonster ? "M" : "") + (o.LandingHasHazard ? "H" : "") + ",";
                }
            }

            if (_hoverLayer != null && !_hoverLayer.isDisposed && _hoverLayer.parent == GRoot.inst
                && _hoverRoot != null && !_hoverRoot.isDisposed && sig == _lastHoverSig)
            {
                _hoverLayer.SetXY(0f, 0f);
                if (_hoverLayer.width != GRoot.inst.width || _hoverLayer.height != GRoot.inst.height)
                {
                    _hoverLayer.SetSize(GRoot.inst.width, GRoot.inst.height);
                }
                _hoverLayer.visible = true;
                _hoverRoot.visible = true;
                return;
            }
            _lastHoverSig = sig;
            RenderHandHoverMatrix(cardTitle, plan, landIconResolver, selfBornChecker);
        }

        private static UIHandCard_Button_Card FindHoveredStepControlCard(GameLogicManager gm)
        {
            try
            {
                var container = gm.battle?.handCard?.UIObject?.container_Card;
                if (container == null || container.isDisposed) return null;
                for (int i = 0; i < container.numChildren; i++)
                {
                    if (!(container.GetChildAt(i) is UIHandCard_Button_Card card)) continue;
                    if (card.isDisposed || !card.visible || card.IsRelease) continue;
                    if (card.sortingOrder != 100) continue;
                    if (card.com_Card == null || !card.com_Card.visible) continue;
                    if (card.CardData == null) continue;

                    int cid = card.CardData.CardId;
                    if (cid == CardIdRemoteDice || cid == CardIdDestinyGuide) return card;
                    if (card._config != null)
                    {
                        if (card._config.Id == CardIdRemoteDice || card._config.Id == CardIdDestinyGuide) return card;
                        string loc = UIHelper.GetLocal(card._config.NameID, UIStringType.Card);
                        if (!string.IsNullOrEmpty(loc) && (loc.Contains("遥控骰子") || loc.Contains("命运的指引") || loc.Contains("命运指引")))
                        {
                            return card;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static string ResolveStepCardTitle(UIHandCard_Button_Card card)
        {
            if (card?.CardData?.CardId == CardIdDestinyGuide) return "命运的指引 · 落点预览";
            if (card?.CardData?.CardId == CardIdRemoteDice) return "遥控骰子 · 落点预览";
            try
            {
                if (card?._config != null)
                {
                    string loc = UIHelper.GetLocal(card._config.NameID, UIStringType.Card);
                    if (!string.IsNullOrEmpty(loc)) return loc + " · 落点预览";
                }
            }
            catch { }
            return "选点卡 · 落点预览";
        }

        private void RenderHandHoverMatrix(
            string title,
            MoveAssistPlan plan,
            Func<int, string> landIconResolver,
            Func<int, bool> selfBornChecker)
        {
            HideHoverPreview();
            if (GRoot.inst == null) return;

            float sc = Mathf.Clamp(_iconScale, 0.75f, 1.35f);
            float colW = 64f * sc;
            float colGap = 8f * sc;
            float iconSz = 42f * sc;
            float iconGap = 6f * sc;
            float headerH = 30f * sc;
            float diceBadgeH = 24f * sc;
            float pad = 12f * sc;
            int maxIconsPerCol = 5;

            int maxRows = 1;
            for (int i = 0; i < plan.Slots.Count; i++)
            {
                int distinct = CountDistinctLandings(plan.Slots[i].Outcomes);
                if (distinct > maxRows) maxRows = distinct;
            }
            maxRows = Mathf.Clamp(maxRows, 1, maxIconsPerCol);

            int cols = plan.Slots.Count;
            float totalW = pad * 2f + cols * colW + Mathf.Max(0, cols - 1) * colGap;
            float totalH = pad * 2f + headerH + diceBadgeH + 8f * sc + maxRows * (iconSz + iconGap);

            var layer = new GComponent
            {
                name = "__xs_action_hand_hover_layer__",
                opaque = false,
                touchable = false,
                sortingOrder = 480,
            };
            layer.SetSize(GRoot.inst.width, GRoot.inst.height);
            GRoot.inst.AddChild(layer);

            var root = new GComponent
            {
                name = "__xs_action_hand_hover__",
                opaque = false,
                touchable = false,
            };
            root.SetSize(totalW, totalH);

            ComicChrome.AddPlate(root, 0f, 0f, totalW, totalH,
                faceRgb: ComicChrome.Face, corner: 12f, rim: 2.8f, dieCut: true, halftone: true,
                headerH: headerH + pad * 0.6f, headerRgb: ComicChrome.Header);

            var titleLbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = title,
            };
            ComicChrome.ApplyLabelStyle(titleLbl, Mathf.RoundToInt(14f * sc), ComicChrome.SkySoft, bold: true, stroke: 1.4f);
            titleLbl.SetSize(totalW - pad * 2f, headerH);
            titleLbl.SetXY(pad, pad * 0.6f);
            root.AddChild(titleLbl);

            for (int c = 0; c < cols; c++)
            {
                var slot = plan.Slots[c];
                float cx = pad + c * (colW + colGap);
                float dy = pad + headerH;

                // Dice number pill
                ComicChrome.AddPlate(root, cx, dy, colW, diceBadgeH,
                    faceRgb: ComicChrome.Card, corner: 7f, rim: 2.0f, halftone: false);

                var dLbl = new GTextField
                {
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                    text = $"{slot.DicePoint} 步",
                };
                ComicChrome.ApplyLabelStyle(dLbl, Mathf.RoundToInt(13f * sc), ComicChrome.Lit, bold: true, stroke: 1.3f);
                dLbl.SetSize(colW, diceBadgeH);
                dLbl.SetXY(cx, dy);
                root.AddChild(dLbl);

                // Deduplicate landing nodes per column while keeping risk flags
                var seenNodes = new HashSet<int>();
                var dedup = new List<MoveRouteOutcome>(slot.Outcomes.Count);
                for (int k = 0; k < slot.Outcomes.Count; k++)
                {
                    if (seenNodes.Add(slot.Outcomes[k].LandingNodeId))
                    {
                        dedup.Add(slot.Outcomes[k]);
                    }
                }

                float startY = dy + diceBadgeH + 8f * sc;
                int showCount = Mathf.Min(dedup.Count, maxIconsPerCol);
                for (int r = 0; r < showCount; r++)
                {
                    var o = dedup[r];
                    float ix = cx + (colW - iconSz) * 0.5f;
                    float iy = startY + r * (iconSz + iconGap);
                    bool isBorn = selfBornChecker != null && selfBornChecker(o.LandingNodeId);

                    int ringRgb = isBorn
                        ? ComicChrome.Lit
                        : o.LandingHasMonster
                            ? ComicChrome.Crimson
                            : ComicChrome.Sky;

                    ComicChrome.AddRingCircle(root, ix + iconSz * 0.5f, iy + iconSz * 0.5f, iconSz,
                        faceRgb: ComicChrome.Plate, ringRgb: ringRgb, ringWidth: 2.6f, outerInk: true);

                    string url = landIconResolver != null ? landIconResolver(o.LandingNodeId) : string.Empty;
                    if (!string.IsNullOrEmpty(url))
                    {
                        GLoader loader = new global::UI.TextureLoader
                        {
                            touchable = false,
                            autoSize = false,
                            fill = FillType.Scale,
                            align = AlignType.Center,
                            verticalAlign = VertAlignType.Middle,
                            url = url,
                        };
                        float inner = iconSz - 8f * sc;
                        loader.SetSize(inner, inner);
                        loader.SetXY(ix + 4f * sc, iy + 4f * sc);
                        root.AddChild(loader);
                    }

                    // Compact corner risk badge (怪 / 障 / 人)
                    string risk = o.LandingHasMonster ? "怪" : (o.LandingHasHazard ? "障" : (o.LandingHasPlayer ? "人" : string.Empty));
                    if (!string.IsNullOrEmpty(risk))
                    {
                        int rRgb = o.LandingHasMonster
                            ? ComicChrome.Crimson
                            : o.LandingHasHazard
                                ? ComicChrome.Amber
                                : ComicChrome.Sky;
                        float bSz = 17f * sc;
                        ComicChrome.AddRingCircle(root, ix + iconSz - bSz * 0.5f + 2f, iy - 2f + bSz * 0.5f, bSz,
                            faceRgb: rRgb, ringRgb: ComicChrome.Edge, ringWidth: 1.4f, outerInk: true);

                        var bTxt = new GTextField
                        {
                            touchable = false,
                            autoSize = AutoSizeType.None,
                            align = AlignType.Center,
                            verticalAlign = VertAlignType.Middle,
                            text = risk,
                        };
                        ComicChrome.ApplyLabelStyle(bTxt, Mathf.Max(9, Mathf.RoundToInt(10f * sc)), ComicChrome.Text, bold: true, stroke: 1.2f);
                        bTxt.SetSize(bSz, bSz);
                        bTxt.SetXY(ix + iconSz - bSz + 2f, iy - 2f);
                        root.AddChild(bTxt);
                    }
                }
            }

            float x = Mathf.Clamp((GRoot.inst.width - totalW) * 0.5f, 12f, Mathf.Max(12f, GRoot.inst.width - totalW - 12f));
            float y = Mathf.Clamp(GRoot.inst.height * 0.24f, 76f, Mathf.Max(76f, GRoot.inst.height - totalH - 290f));
            root.SetXY(x, y);
            layer.AddChild(root);
            _hoverLayer = layer;
            _hoverRoot = root;
        }

        private static int CountDistinctLandings(List<MoveRouteOutcome> outcomes)
        {
            if (outcomes == null || outcomes.Count == 0) return 0;
            var set = new HashSet<int>();
            for (int i = 0; i < outcomes.Count; i++) set.Add(outcomes[i].LandingNodeId);
            return set.Count;
        }

        private void HideHoverPreview()
        {
            if (_hoverRoot != null)
            {
                try { if (!_hoverRoot.isDisposed) _hoverRoot.Dispose(); } catch { }
                _hoverRoot = null;
            }
            if (_hoverLayer != null)
            {
                try { if (!_hoverLayer.isDisposed) _hoverLayer.Dispose(); } catch { }
                _hoverLayer = null;
            }
            _lastHoverSig = string.Empty;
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
        // 4. Auto-Skip Shop (O) & Auto-Skip Monster Challenge (K)
        // =====================================================================

        private void TickAutoSkipShop(GameLogicManager gm, double now)
        {
            try
            {
                var uiMgr = SimpleSingletonProvider<UIManager>.inst;
                if (uiMgr == null) return;
                // Never auto-leave shop while ATM / transfer window is open!
                if (ShownNativeWindows.Find<ATMWindow>(uiMgr) != null) return;

                var shopWin = ShownNativeWindows.Find<LandShopWindow>(uiMgr);
                if (shopWin == null) return;

                var act = gm.land?.CardShopAction;
                if (act == null || act.Sn == 0L || gm.account == null || !gm.account.IsSelf(act.PlayerId)) return;
                if (act.Sn == _handledShopSn) return;

                if (_seenShopSn != act.Sn)
                {
                    _seenShopSn = act.Sn;
                    _seenShopAt = now;
                    return;
                }
                if (now - _seenShopAt < AutoSkipClickDelay) return;

                if (!(shopWin.contentPane is UILandShopWindow ui) || ui.isDisposed) return;
                var btn = ui.btn_Leave;
                if (btn == null || btn.isDisposed || !btn.visible || !btn.touchable) return;

                _handledShopSn = act.Sn;
                btn.onClick.Call();
            }
            catch { }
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

            string shopKey = XingShuHotkeys.Display(XingShuShortcut.ActionAssistSkipShop);
            string monKey = XingShuHotkeys.Display(XingShuShortcut.ActionAssistSkipMonster);
            string sig = $"{_autoSkipShop}|{_autoSkipMonster}|{shopKey}|{monKey}";
            if (_skipStatusLayer == null || _skipStatusLayer.isDisposed || _skipStatusLayer.parent != GRoot.inst
                || _skipStatusPill == null || _skipStatusPill.isDisposed || sig != _lastSkipPillSig)
            {
                _lastSkipPillSig = sig;
                RebuildSkipStatusPill(shopKey, monKey, onShopToggle, onMonsterToggle);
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

        private void RebuildSkipStatusPill(string shopKey, string monKey, Action<bool> onShopToggle, Action<bool> onMonsterToggle)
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
                string label = mobile ? "自动跳店 ✓" : $"自动跳店 [{shopKey}]";
                chips.Add(BuildMiniToggleChip(label, h - 6f, ComicChrome.CyanDeep, ComicChrome.Cyan, () =>
                {
                    _autoSkipShop = false;
                    onShopToggle?.Invoke(false);
                    ShowToast("行动辅助：已关闭「自动跳过商店」");
                }));
            }
            if (_autoSkipMonster)
            {
                string label = mobile ? "自动放怪 ✓" : $"自动放怪 [{monKey}]";
                chips.Add(BuildMiniToggleChip(label, h - 6f, ComicChrome.AmberDeep, ComicChrome.Amber, () =>
                {
                    _autoSkipMonster = false;
                    onMonsterToggle?.Invoke(false);
                    ShowToast("行动辅助：已关闭「自动放过怪物」");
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
