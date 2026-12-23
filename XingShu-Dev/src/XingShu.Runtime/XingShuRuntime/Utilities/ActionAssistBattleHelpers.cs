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
    /// 2) Native-style UIButton_Buff move-speed badge beside UIBattleInfoPanel.list_Buff (reusing PlayerCombatStatusPolicy);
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
        private GComponent _hoverRoot;
        private string _lastHoverSig = string.Empty;
        private double _nextHoverTick;

        // Native MoveSpeed buff badge state
        private UIButton_Buff _speedBadge;
        private GComponent _speedBadgeHost;
        private string _speedIconUrl;
        private int _lastBadgeDelta = int.MinValue;
        private int _lastBadgeAdd;
        private int _lastBadgeMinus;
        private double _nextSpeedTick;
        private readonly HashSet<long> _seenServerAddMove = new HashSet<long>();
        private readonly Dictionary<long, int> _lastRawExtraMove = new Dictionary<long, int>();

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
            if (!_speedBadgeEnabled) DestroySpeedBadge();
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
                DisposeVisuals();
                return;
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
            if (_hideUpgradeTipEnabled)
            {
                TickSuppressUpgradeTip();
            }

            // 3. Auto-skip shop & monster challenge
            if (_autoSkipShop) TickAutoSkipShop(gm, now);
            if (_autoSkipMonster) TickAutoSkipMonster(gm, now);

            // 4. Native-style move-speed Buff badge beside UIBattleInfoPanel.list_Buff
            if (_speedBadgeEnabled && now >= _nextSpeedTick)
            {
                _nextSpeedTick = now + 0.22f;
                TickMoveSpeedBadge(gm);
            }
            else if (!_speedBadgeEnabled && _speedBadge != null)
            {
                DestroySpeedBadge();
            }

            // 5. Clickable/tappable Auto-Skip status pill
            TickSkipStatusPill(gm, onShopToggleChanged, onMonsterToggleChanged);

            // 6. Hand-card hover preview for 遥控骰子 (20005) & 命运的指引 (20032)
            if (_handHoverEnabled && now >= _nextHoverTick)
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
            DestroySpeedBadge();
            DestroySkipStatusPill();
        }

        private void ResetBattleSessionState()
        {
            _seenShopSn = 0L;
            _handledShopSn = 0L;
            _seenChallengeSn = 0L;
            _handledChallengeSn = 0L;
            _seenServerAddMove.Clear();
            _lastRawExtraMove.Clear();
            _lastBadgeDelta = int.MinValue;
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

            if (_hoverRoot != null && !_hoverRoot.isDisposed && sig == _lastHoverSig)
            {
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

            var root = new GComponent
            {
                name = "__xs_action_hand_hover__",
                opaque = false,
                touchable = false,
                sortingOrder = 480,
            };
            root.SetSize(totalW, totalH);

            AddBorderedRoundRect(root, totalW, totalH, 12f, 1.5f,
                new Color(0.35f, 0.78f, 1.0f, 0.78f),
                new Color(0.05f, 0.08f, 0.15f, 0.90f));

            var titleLbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = title,
            };
            var ttf = titleLbl.textFormat;
            ttf.size = Mathf.RoundToInt(14f * sc);
            ttf.bold = true;
            ttf.color = new Color(0.82f, 0.95f, 1f, 1f);
            titleLbl.textFormat = ttf;
            titleLbl.SetSize(totalW - pad * 2f, headerH);
            titleLbl.SetXY(pad, pad * 0.6f);
            root.AddChild(titleLbl);

            for (int c = 0; c < cols; c++)
            {
                var slot = plan.Slots[c];
                float cx = pad + c * (colW + colGap);
                float dy = pad + headerH;

                // Dice number pill
                var dBg = new GGraph { touchable = false };
                dBg.SetSize(colW, diceBadgeH);
                dBg.DrawRoundRect(colW, diceBadgeH, new Color(0.12f, 0.22f, 0.36f, 0.95f), new float[] { 6f, 6f, 6f, 6f });
                dBg.SetXY(cx, dy);
                root.AddChild(dBg);

                var dLbl = new GTextField
                {
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle,
                    text = $"{slot.DicePoint} 步",
                };
                var dtf = dLbl.textFormat;
                dtf.size = Mathf.RoundToInt(13f * sc);
                dtf.bold = true;
                dtf.color = new Color(0.98f, 0.88f, 0.44f, 1f);
                dLbl.textFormat = dtf;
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

                    Color ring = isBorn
                        ? new Color(0.99f, 0.82f, 0.24f, 0.98f)
                        : o.LandingHasMonster
                            ? new Color(0.96f, 0.32f, 0.38f, 0.96f)
                            : new Color(0.32f, 0.78f, 0.98f, 0.88f);

                    var outerRing = new GGraph { touchable = false };
                    outerRing.SetSize(iconSz, iconSz);
                    outerRing.DrawEllipse(iconSz, iconSz, ring);
                    outerRing.SetXY(ix, iy);
                    root.AddChild(outerRing);

                    var frame = new GGraph { touchable = false };
                    float innerSz = Mathf.Max(4f, iconSz - 4f);
                    frame.SetSize(innerSz, innerSz);
                    frame.DrawEllipse(innerSz, innerSz, new Color(0.08f, 0.12f, 0.20f, 0.95f));
                    frame.SetXY(ix + 2f, iy + 2f);
                    root.AddChild(frame);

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
                        Color rCol = o.LandingHasMonster
                            ? new Color(0.88f, 0.18f, 0.24f, 0.96f)
                            : o.LandingHasHazard
                                ? new Color(0.88f, 0.48f, 0.10f, 0.96f)
                                : new Color(0.16f, 0.52f, 0.88f, 0.96f);
                        float bSz = 16f * sc;
                        var bBg = new GGraph { touchable = false };
                        bBg.SetSize(bSz, bSz);
                        bBg.DrawRoundRect(bSz, bSz, rCol, new float[] { 4f, 4f, 4f, 4f });
                        bBg.SetXY(ix + iconSz - bSz + 2f, iy - 2f);
                        root.AddChild(bBg);

                        var bTxt = new GTextField
                        {
                            touchable = false,
                            autoSize = AutoSizeType.None,
                            align = AlignType.Center,
                            verticalAlign = VertAlignType.Middle,
                            text = risk,
                        };
                        var btf = bTxt.textFormat;
                        btf.size = Mathf.Max(9, Mathf.RoundToInt(10f * sc));
                        btf.bold = true;
                        btf.color = Color.white;
                        bTxt.textFormat = btf;
                        bTxt.SetSize(bSz, bSz);
                        bTxt.SetXY(ix + iconSz - bSz + 2f, iy - 2f);
                        root.AddChild(bTxt);
                    }
                }
            }

            float x = Mathf.Clamp((GRoot.inst.width - totalW) * 0.5f, 12f, Mathf.Max(12f, GRoot.inst.width - totalW - 12f));
            float y = Mathf.Clamp(GRoot.inst.height * 0.24f, 76f, Mathf.Max(76f, GRoot.inst.height - totalH - 290f));
            root.SetXY(x, y);
            GRoot.inst.AddChild(root);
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
            _lastHoverSig = string.Empty;
        }

        // =====================================================================
        // 2. Native-Style Move Speed Buff Badge (Reusing PlayerCombatStatusPolicy)
        // =====================================================================

        private void TickMoveSpeedBadge(GameLogicManager gm)
        {
            try
            {
                var ui = gm.battle?.battleInfo?.UIObject;
                var listBuff = ui?.list_Buff;
                var self = gm.battle?.GetSelfPlayerData();
                if (ui == null || ui.isDisposed || listBuff == null || listBuff.isDisposed || listBuff.parent == null || self?.player?.Hero == null)
                {
                    DestroySpeedBadge();
                    return;
                }

                long pid = self.player.Id;
                int extraAdd = self.Property?.ExtraAddMovePoint != null ? self.Property.ExtraAddMovePoint.Value : 0;
                int extraMinus = self.Property?.ExtraMinusMovePoint != null ? self.Property.ExtraMinusMovePoint.Value : 0;
                int rawNet = extraAdd - extraMinus;
                if (_lastRawExtraMove.TryGetValue(pid, out int prevRaw) && prevRaw != rawNet) _seenServerAddMove.Add(pid);
                _lastRawExtraMove[pid] = rawNet;
                if (extraAdd != 0 || extraMinus != 0) _seenServerAddMove.Add(pid);

                int additionMoveSum = 0;
                bool hasServer = _seenServerAddMove.Contains(pid);
                if (!hasServer && extraAdd == 0 && extraMinus == 0 && self.player.Hero.AdditionAttrs != null)
                {
                    foreach (var kv in self.player.Hero.AdditionAttrs)
                    {
                        var attr = kv.Value;
                        if (attr != null) additionMoveSum += attr.MovePoint + attr.NextMovePoint + attr.SkillAppendMovePoint2;
                    }
                }

                PlayerCombatStatusPolicy.ResolveMoveSpeedBreakdown(
                    extraAdd, extraMinus, hasServer, additionMoveSum,
                    self.player.Hero.AppendMovePoint1, self.player.Hero.AppendMovePoint2,
                    0, 0, 0,
                    out int permNet, out int tempAdd);
                int delta = permNet + tempAdd;

                EnsureSpeedBadge(ui, listBuff);
                if (_speedBadge == null || _speedBadge.isDisposed) return;

                _speedBadge.visible = listBuff.visible;
                _speedBadge.alpha = listBuff.alpha;
                _speedBadge.scale = listBuff.scale;

                if (delta != _lastBadgeDelta || extraAdd != _lastBadgeAdd || extraMinus != _lastBadgeMinus)
                {
                    _lastBadgeDelta = delta;
                    _lastBadgeAdd = extraAdd;
                    _lastBadgeMinus = extraMinus;
                    if (_speedBadge.txt_Num != null)
                    {
                        _speedBadge.txt_Num.text = delta > 0 ? ("+" + delta) : delta.ToString();
                        _speedBadge.txt_Num.visible = true;
                    }
                    if (_speedBadge.txt_Round != null)
                    {
                        _speedBadge.txt_Round.visible = false;
                    }
                }

                PositionSpeedBadge(ui, listBuff, _speedBadge);
            }
            catch { }
        }

        private void EnsureSpeedBadge(UIBattleInfoPanel ui, GList listBuff)
        {
            GComponent host = listBuff.parent;
            if (_speedBadge != null && !_speedBadge.isDisposed && _speedBadgeHost == host) return;
            DestroySpeedBadge();

            UIButton_Buff badge = null;
            try { badge = UIButton_Buff.CreateInstance(); } catch { }
            if (badge == null && !string.IsNullOrEmpty(listBuff.defaultItem))
            {
                try { badge = UIPackage.CreateObjectFromURL(listBuff.defaultItem) as UIButton_Buff; } catch { }
            }
            if (badge == null) return;

            badge.name = "__xs_move_speed_badge__";
            string icon = ResolveMoveSpeedIconUrl();
            if (badge.loader_Icon != null && !string.IsNullOrEmpty(icon))
            {
                badge.loader_Icon.url = icon;
            }
            if (badge.txt_Round != null) badge.txt_Round.visible = false;

            badge.onRollOver.Add(() => ShowMoveSpeedTooltip(ui));
            badge.onTouchBegin.Add(() => ShowMoveSpeedTooltip(ui));
            badge.onRollOut.Add(() => HideMoveSpeedTooltip(ui));
            badge.onTouchEnd.Add(() => HideMoveSpeedTooltip(ui));

            host.AddChild(badge);
            _speedBadge = badge;
            _speedBadgeHost = host;
            _lastBadgeDelta = int.MinValue;
        }

        private void ShowMoveSpeedTooltip(UIBattleInfoPanel ui)
        {
            if (ui == null || ui.isDisposed) return;
            try
            {
                string icon = ResolveMoveSpeedIconUrl();
                if (ui.loader_BuffIcon != null && !string.IsNullOrEmpty(icon)) ui.loader_BuffIcon.url = icon;
                if (ui.txt_BuffTitle != null) ui.txt_BuffTitle.text = "疾行 · 实际移速";
                if (ui.txt_Buff != null)
                {
                    string sign = _lastBadgeDelta > 0 ? "+" : string.Empty;
                    ui.txt_Buff.text = $"当前移动步数 {sign}{_lastBadgeDelta}\n（增益 +{_lastBadgeAdd} / 减速 -{_lastBadgeMinus}）";
                }
                if (ui.showBuff != null) ui.showBuff.selectedIndex = 1;
            }
            catch { }
        }

        private static void HideMoveSpeedTooltip(UIBattleInfoPanel ui)
        {
            try
            {
                if (ui != null && !ui.isDisposed && ui.showBuff != null) ui.showBuff.selectedIndex = 0;
            }
            catch { }
        }

        private static void PositionSpeedBadge(UIBattleInfoPanel ui, GList listBuff, UIButton_Buff badge)
        {
            float bw = badge.width > 1f ? badge.width * badge.scaleX : 42f;
            float bh = badge.height > 1f ? badge.height * badge.scaleY : 42f;
            float gap = listBuff.columnGap > 0 ? listBuff.columnGap : 6f;

            float x = listBuff.x;
            float y = listBuff.y;
            GObject lastVisible = null;
            for (int i = listBuff.numChildren - 1; i >= 0; i--)
            {
                var ch = listBuff.GetChildAt(i);
                if (ch != null && !ch.isDisposed && ch.visible)
                {
                    lastVisible = ch;
                    break;
                }
            }
            if (lastVisible != null)
            {
                x = listBuff.x + (lastVisible.x + lastVisible.width + gap) * listBuff.scaleX;
                y = listBuff.y + lastVisible.y * listBuff.scaleY;
            }

            // Avoid overlapping ATK / DEF / ShowRelic stat widgets cleanly by named references only
            Rect badgeRect = new Rect(x, y, bw, bh);
            if (OverlapsNamedStat(ui, badgeRect))
            {
                x = listBuff.x;
                y = Mathf.Max(8f, listBuff.y - bh - 6f);
            }
            badge.SetXY(x, y);
        }

        private static bool OverlapsNamedStat(UIBattleInfoPanel ui, Rect r)
        {
            if (OverlapsObj(ui.txt_ATK, r, padLeft: 42f)) return true;
            if (OverlapsObj(ui.txt_DEF, r, padLeft: 28f)) return true;
            if (OverlapsObj(ui.btn_ShowRelic, r, padLeft: 4f)) return true;
            return false;
        }

        private static bool OverlapsObj(GObject obj, Rect r, float padLeft)
        {
            if (obj == null || obj.isDisposed || !obj.visible) return false;
            var oRect = new Rect(obj.x - padLeft, obj.y, obj.width + padLeft, obj.height);
            return oRect.Overlaps(r);
        }

        private string ResolveMoveSpeedIconUrl()
        {
            if (!string.IsNullOrEmpty(_speedIconUrl)) return _speedIconUrl;
            try
            {
                if (StaticConfigure.Buff?.InfoDict != null)
                {
                    string fallback = string.Empty;
                    foreach (var kv in StaticConfigure.Buff.InfoDict)
                    {
                        var cfg = kv.Value;
                        if (cfg == null || cfg.NameId <= 0 || string.IsNullOrEmpty(cfg.Icon)) continue;
                        string loc = UIHelper.GetLocal(cfg.NameId, UIStringType.Buff);
                        if (loc == "疾行")
                        {
                            _speedIconUrl = cfg.Icon;
                            return _speedIconUrl;
                        }
                        if (string.IsNullOrEmpty(fallback) && !string.IsNullOrEmpty(loc) && (loc.Contains("疾行") || loc.Contains("加速") || loc.Contains("移速")))
                        {
                            fallback = cfg.Icon;
                        }
                    }
                    if (!string.IsNullOrEmpty(fallback))
                    {
                        _speedIconUrl = fallback;
                        return _speedIconUrl;
                    }
                }
                if (StaticConfigure.Land?.InfoDict != null && StaticConfigure.Land.InfoDict.TryGetValue(12, out var landCfg) && landCfg != null)
                {
                    _speedIconUrl = landCfg.LandIcon ?? string.Empty;
                }
            }
            catch { }
            return _speedIconUrl ?? string.Empty;
        }

        private void DestroySpeedBadge()
        {
            if (_speedBadge != null)
            {
                try { if (!_speedBadge.isDisposed) _speedBadge.Dispose(); } catch { }
                _speedBadge = null;
                _speedBadgeHost = null;
                _lastBadgeDelta = int.MinValue;
            }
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
            if (_skipStatusPill == null || _skipStatusPill.isDisposed || sig != _lastSkipPillSig)
            {
                _lastSkipPillSig = sig;
                RebuildSkipStatusPill(shopKey, monKey, onShopToggle, onMonsterToggle);
            }

            if (_skipStatusPill != null && !_skipStatusPill.isDisposed)
            {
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

            var root = new GComponent
            {
                name = "__xs_action_skip_pill__",
                opaque = true,
                touchable = true,
                sortingOrder = 520,
            };

            float curX = pad;
            var chips = new List<GComponent>(2);
            if (_autoSkipShop)
            {
                string label = mobile ? "自动跳店 ✓" : $"自动跳店 [{shopKey}]";
                chips.Add(BuildMiniToggleChip(label, h - 6f, new Color(0.10f, 0.44f, 0.56f, 0.96f), () =>
                {
                    _autoSkipShop = false;
                    onShopToggle?.Invoke(false);
                    ShowToast("行动辅助：已关闭「自动跳过商店」");
                }));
            }
            if (_autoSkipMonster)
            {
                string label = mobile ? "自动放怪 ✓" : $"自动放怪 [{monKey}]";
                chips.Add(BuildMiniToggleChip(label, h - 6f, new Color(0.56f, 0.34f, 0.12f, 0.96f), () =>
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

            AddBorderedRoundRect(root, totalW, h, 8f, 1.2f,
                new Color(0.42f, 0.78f, 0.95f, 0.65f),
                new Color(0.05f, 0.08f, 0.14f, 0.86f));
            for (int i = 0; i < chips.Count; i++) root.AddChild(chips[i]);

            GRoot.inst.AddChild(root);
            XingShuOverlayInput.Protect(root);
            _skipStatusPill = root;
        }

        private static void AddBorderedRoundRect(GComponent parent, float w, float h, float radius, float border, Color borderColor, Color fillColor)
        {
            var outer = new GGraph { touchable = false };
            outer.SetSize(w, h);
            outer.DrawRoundRect(w, h, borderColor, new float[] { radius, radius, radius, radius });
            parent.AddChild(outer);

            float iw = Mathf.Max(2f, w - border * 2f);
            float ih = Mathf.Max(2f, h - border * 2f);
            float ir = Mathf.Max(1f, radius - border);
            var inner = new GGraph { touchable = false };
            inner.SetSize(iw, ih);
            inner.SetXY(border, border);
            inner.DrawRoundRect(iw, ih, fillColor, new float[] { ir, ir, ir, ir });
            parent.AddChild(inner);
        }

        private static GComponent BuildMiniToggleChip(string text, float h, Color fill, Action onClick)
        {
            int fs = Application.isMobilePlatform ? 14 : 12;
            float w = text.Length * (fs * 0.85f) + 18f;
            var chip = new GComponent { opaque = true, touchable = true };
            chip.SetSize(w, h);
            var bg = new GGraph { touchable = false };
            bg.SetSize(w, h);
            bg.DrawRoundRect(w, h, fill, new float[] { 6f, 6f, 6f, 6f });
            chip.AddChild(bg);

            var lbl = new GTextField
            {
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle,
                text = text,
            };
            var tf = lbl.textFormat;
            tf.size = fs;
            tf.bold = true;
            tf.color = Color.white;
            lbl.textFormat = tf;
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
                    float extraAbove = (_speedBadge != null && !_speedBadge.isDisposed && _speedBadge.y < listBuff.y) ? 50f : 0f;
                    y = local.y - _skipStatusPill.height - 10f - extraAbove;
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
