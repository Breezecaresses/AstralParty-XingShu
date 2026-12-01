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
using party.model;
using XingShuRuntime.Core;

namespace XingShuRuntime.Utilities;

/// <summary>Read-only plain-language defense advisor combining hand cards, combat rolls, and dodge odds.</summary>
internal sealed class DefensePointHint : MonoBehaviour
{
    private static DefensePointHint _instance;
    private const string ConfigKey = "XINGSHU_DEFENSE_POINT_HINT";
    private static readonly FieldInfo DodgeNoAvailableField =
        typeof(FightWindow).GetField("dodgeNoAvailable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo DefendCardCostField =
        typeof(FightWindow).GetField("defendCardCost", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo CardItemListField =
        typeof(FightWindow).GetField("cardItemList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private bool _enabled;
    private float _scale = XingShuConfigKeys.DefenseHintScaleDefault;
    private float _nextTick;
    private GComponent _panel;
    private GGraph _background;
    private GGraph _accentBar;
    private GTextField _headline;
    private GTextField _body;

    internal static bool IsEnabled => _instance != null && _instance._enabled;
    internal static float Scale => _instance != null
        ? _instance._scale
        : Mathf.Clamp(XingShuConfigService.GetFloat(XingShuConfigKeys.DefenseHintScale, XingShuConfigKeys.DefenseHintScaleDefault),
            XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax);

    internal static void SetEnabled(bool value)
    {
        if (_instance == null) return;
        _instance._enabled = value;
        XingShuConfigService.SetBool(ConfigKey, value);
        XingShuConfigService.Save();
        if (!value) _instance.RemoveLabel();
    }

    internal static void SetScale(float value)
    {
        float clamped = Mathf.Clamp(value, XingShuConfigKeys.DefenseHintScaleMin, XingShuConfigKeys.DefenseHintScaleMax);
        if (_instance != null) _instance._scale = clamped;
        XingShuConfigService.SetFloat(XingShuConfigKeys.DefenseHintScale, clamped);
        XingShuConfigService.Save();
    }

    public static void Install(GameObject host)
    {
        if (_instance != null) return;
        _instance = host.AddComponent<DefensePointHint>();
        _instance._enabled = XingShuConfigService.GetBool(ConfigKey, true);
        _instance._scale = Mathf.Clamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.DefenseHintScale, XingShuConfigKeys.DefenseHintScaleDefault),
            XingShuConfigKeys.DefenseHintScaleMin,
            XingShuConfigKeys.DefenseHintScaleMax);
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + 0.1f;
        try { Tick(); }
        catch (Exception) { RemoveLabel(); }
    }

    private void Tick()
    {
        if (!_enabled || !SimpleSingletonProvider<SceneManager>.hasInstance ||
            SimpleSingletonProvider<SceneManager>.inst.currentType == null ||
            SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle ||
            !SimpleSingletonProvider<GameLogicManager>.hasInstance ||
            !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            RemoveLabel();
            return;
        }
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        var fight = logic.fight?.battleFightData;
        if (fight == null || fight.isEnd || fight.attackerInfo == null || fight.defenderInfo == null ||
            logic.account == null ||
            fight.defenderInfo.PlayerId != logic.account.GetPlayerID() ||
            logic.battle?.PlayerDatas == null)
        {
            RemoveLabel();
            return;
        }
        // UIManager.Fight is a factory. Constructing it during login leaves CardPool
        // uninitialized and breaks the game's next scene unload in FightWindow.Dispose.
        var window = ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst);
        var view = window?.contentPane as UIFightWindow;
        if (view == null || view.isDisposed || view.step == null ||
            (view.step.selectedIndex != 3 && view.step.selectedIndex != 5))
        {
            RemoveLabel();
            return;
        }

        // Determine current combat sub-phase accurately:
        // - step == 3: card selection phase while Finish button is visible; once clicked READY, treat as DiceChoice.
        // - step == 5: defend-vs-dodge choice phase while btn_Defend / btn_Dodge are visible;
        //              once clicked, both buttons hide while rolling dice into settlement -> hide overlay immediately!
        DefenseAdvicePhase phase;
        if (view.step.selectedIndex == 5)
        {
            bool choiceButtonsVisible = (view.btn_Defend != null && view.btn_Defend.visible)
                || (view.btn_Dodge != null && view.btn_Dodge.visible);
            if (!choiceButtonsVisible)
            {
                RemoveLabel();
                return;
            }
            phase = DefenseAdvicePhase.DiceChoice;
        }
        else
        {
            bool cardSelectOpen = view.com_Card == null
                || view.com_Card.btn_FinishPkCard == null
                || view.com_Card.btn_FinishPkCard.visible;
            phase = cardSelectOpen ? DefenseAdvicePhase.CardSelect : DefenseAdvicePhase.DiceChoice;
        }
        BattlePlayerData attacker = null, defender = null;
        foreach (var player in logic.battle.PlayerDatas)
        {
            if (player?.player == null) continue;
            if (player.player.Id == fight.attackerInfo.PlayerId) attacker = player;
            if (player.player.Id == fight.defenderInfo.PlayerId) defender = player;
        }
        if (attacker?.Property == null || defender?.Property == null || defender.Property.HP.Value <= 0)
        {
            RemoveLabel();
            return;
        }
        if (fight.attackerInfo.MinAtk > fight.attackerInfo.MaxAtk || fight.defenderInfo.MinDef > fight.defenderInfo.MaxDef ||
            fight.attackerInfo.MinAtk < 0 || fight.defenderInfo.MinDef < 0)
        {
            RemoveLabel();
            return;
        }

        int point = fight.attackerInfo.Point;
        var director = BattleSceneController.inst?.directorManager;
        var attackerUI = director?.attacker?._UI;
        if ((point < 1 || point > 6) && attackerUI != null && !attackerUI.isDisposed &&
            attackerUI.com_Attack.showPoint.selectedIndex > 0)
        {
            int.TryParse(attackerUI.com_Attack.com_Point.txt_Point.text, out point);
        }
        if (point < 1 || point > 6) point = 0;

        if (!MonsterKillProbability.TryBuildRoleDistribution(fight.attackerInfo, true, out var atkDist, out _) || atkDist == null)
        {
            atkDist = KillProbabilityMath.Uniform(fight.attackerInfo.MinAtk, fight.attackerInfo.MaxAtk);
        }
        if (!MonsterKillProbability.TryBuildRoleDistribution(fight.defenderInfo, false, out var defDist, out _) || defDist == null)
        {
            defDist = KillProbabilityMath.Uniform(fight.defenderInfo.MinDef, fight.defenderInfo.MaxDef);
        }

        long hp = defender.Property.HP.Value;
        long bonus = MonsterKillProbability.SyncedPveMarkDamage(attacker, defender);
        int residueCost = ResolveDefenderResidueCost(logic, window, defender, fight.defenderInfo);
        bool dodgeAvailable = ResolveDodgeAvailable(window, view);
        List<HandDefenseCard> handDefCards = phase == DefenseAdvicePhase.CardSelect
            ? CollectHandDefenseCards(logic, window, defender, fight.defenderInfo)
            : null;
        DefenseHazardContext hazard = ReadDefenseHazards(defender);

        DefenseAdvicePlan plan = DefensePointMath.BuildAdvicePlan(
            atkDist,
            defDist,
            point,
            hp,
            bonus,
            handDefCards,
            residueCost,
            dodgeAvailable,
            hazard,
            phase);

        if (window.width < 480f || window.height < 400f)
        {
            RemoveLabel();
            return;
        }

        RenderPanel(window, plan);
    }

    private static DefenseHazardContext ReadDefenseHazards(BattlePlayerData defender)
    {
        var ctx = default(DefenseHazardContext);
        var dict = defender?.buffContainer?._buffDict;
        if (dict == null || dict.Count == 0) return ctx;
        foreach (var b in dict.Values)
        {
            if (b == null || b.BuffId <= 0) continue;
            string name = XingShuRuntime.MatchPort.GameTextResolver.GetBuffName(b.BuffId);
            if (string.IsNullOrEmpty(name)) continue;
            if (name.IndexOf("以毒攻毒", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.HasCounterPoison = true;
            }
            else if (name.IndexOf("赤红之毒", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("食品", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("中毒", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.PendingPoisonDamage += 1;
            }
            else if (name.IndexOf("小蛇", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ctx.FlatDamageReduction += Math.Max(1, b.Progress) * 2;
            }
        }
        return ctx;
    }

    private static bool ResolveDodgeAvailable(FightWindow window, UIFightWindow view)
    {
        if (DodgeNoAvailableField != null && window != null)
        {
            try
            {
                object raw = DodgeNoAvailableField.GetValue(window);
                if (raw is bool noDodge) return !noDodge;
            }
            catch { }
        }
        try
        {
            if (view?.btn_Dodge?.available != null) return view.btn_Dodge.available.selectedIndex == 0;
        }
        catch { }
        return true;
    }

    private static int ResolveCardCost(
        Dictionary<int, Card> cardActions,
        long playerId,
        HandCardData cardData,
        CardInfoConfigure cfg)
    {
        int fallbackCost = cardData != null && cardData.BattleCost >= 0 ? cardData.BattleCost : cfg.Cost;
        if (cardActions != null && playerId > 0 && cardActions.TryGetValue(cfg.Id, out var action) && action != null)
        {
            try
            {
                return Math.Max(0, action.GetCostValue(playerId, cardData));
            }
            catch { }
        }
        return Math.Max(0, fallbackCost);
    }

    private static int ResolveDefenderResidueCost(
        GameLogicManager logic,
        FightWindow window,
        BattlePlayerData defender,
        BattleRole defenderRole)
    {
        int serverResidue = defenderRole != null ? Math.Max(0, defenderRole.Cost) : 0;
        if (window == null || DefendCardCostField == null) return serverResidue;

        int localSpent = 0;
        try
        {
            object raw = DefendCardCostField.GetValue(window);
            if (raw is int v && v > 0) localSpent = v;
        }
        catch { return serverResidue; }

        if (localSpent <= 0) return serverResidue;

        // Calculate server-confirmed spent cost from UseCards so any in-flight drag-play
        // deduction (localSpent > serverSpent) is subtracted immediately before server ACK.
        int serverSpent = 0;
        var usedCards = defenderRole?.UseCards;
        var handArchive = defender?.cardContainer?._HandCardData;
        var cardActions = logic?.card?.cardActions;
        long defenderId = defender?.player != null ? defender.player.Id : 0L;
        if (usedCards != null && handArchive != null)
        {
            for (int i = 0; i < usedCards.Count; i++)
            {
                if (handArchive.TryGetValue(usedCards[i], out var played) && played?.Config != null)
                {
                    serverSpent += ResolveCardCost(cardActions, defenderId, played, played.Config);
                }
            }
        }

        int pendingLocalDelta = Math.Max(0, localSpent - serverSpent);
        return Math.Max(0, serverResidue - pendingLocalDelta);
    }

    private static List<HandDefenseCard> CollectHandDefenseCards(
        GameLogicManager logic,
        FightWindow window,
        BattlePlayerData defender,
        BattleRole defenderRole)
    {
        var list = new List<HandDefenseCard>();
        // IMPORTANT: Must read _HandCards (actual live hand), matching FightWindow.GetVailCard().
        // _HandCardData retains historical played/discarded cards for the whole match!
        var liveHand = defender?.cardContainer?._HandCards;
        if (liveHand == null || liveHand.Count == 0) return list;

        HashSet<int> excludedGuids = null;
        if (defenderRole?.UseCards != null && defenderRole.UseCards.Count > 0)
        {
            excludedGuids = new HashSet<int>(defenderRole.UseCards);
        }

        // Also exclude any card currently hidden mid-play animation in FightWindow.cardItemList
        if (window != null && CardItemListField != null)
        {
            try
            {
                if (CardItemListField.GetValue(window) is List<UIHandCard_Button_Card> items)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        if (item?.CardData == null) continue;
                        if (item.com_Card != null && !item.com_Card.visible)
                        {
                            if (excludedGuids == null) excludedGuids = new HashSet<int>();
                            excludedGuids.Add(item.CardData.Guid);
                        }
                    }
                }
            }
            catch { }
        }

        long defenderId = defender.player != null ? defender.player.Id : 0L;
        var cardActions = logic?.card?.cardActions;
        HashSet<int> seenGuids = null;

        for (int i = 0; i < liveHand.Count; i++)
        {
            var cardData = liveHand[i];
            if (cardData == null) continue;
            if (excludedGuids != null && excludedGuids.Contains(cardData.Guid)) continue;
            if (seenGuids != null && !seenGuids.Add(cardData.Guid)) continue;
            if (seenGuids == null)
            {
                seenGuids = new HashSet<int> { cardData.Guid };
            }

            var cfg = cardData.Config;
            if (cfg == null || cfg.EffectType != EffectType.Defense) continue;
            if (cfg.Params == null || cfg.Params.Count < 2) continue;

            int minBonus = cfg.Params[0];
            int maxBonus = cfg.Params[1];
            if (maxBonus < minBonus || maxBonus <= 0) continue;

            int cost = ResolveCardCost(cardActions, defenderId, cardData, cfg);

            string cardName = null;
            try { cardName = cfg.NameID.GetLocal(UIStringType.Card); } catch { }
            if (string.IsNullOrEmpty(cardName)) cardName = "防御牌";

            list.Add(new HandDefenseCard
            {
                CardId = cfg.Id,
                Name = cardName,
                MinBonus = minBonus,
                MaxBonus = maxBonus,
                Cost = cost,
            });
        }
        return list;
    }

    private void RenderPanel(FightWindow window, DefenseAdvicePlan plan)
    {
        bool mobile = Application.isMobilePlatform;
        int headSize = Mathf.RoundToInt((mobile ? 28 : 25) * _scale);
        int bodySize = Mathf.RoundToInt((mobile ? 22 : 19) * _scale);

        if (_panel == null || _panel.isDisposed || _panel.parent != window ||
            _background == null || _accentBar == null ||
            _headline == null || _headline.isDisposed ||
            _body == null || _body.isDisposed)
        {
            RemoveLabel();
            // Use the full-screen native fight window, not the animated defender
            // nameplate: that parent moves this text under the native top banner.
            _panel = new GComponent { name = "XINGSHU_DefensePointHintPanel", touchable = false, opaque = false };
            _background = new GGraph { touchable = false };
            _panel.AddChild(_background);
            _accentBar = new GGraph { touchable = false };
            _panel.AddChild(_accentBar);

            _headline = new GTextField
            {
                name = "XINGSHU_DefenseHeadline",
                touchable = false,
                autoSize = AutoSizeType.Height,
                align = AlignType.Left,
                UBBEnabled = true,
                stroke = 1.4f,
                strokeColor = new Color(0f, 0f, 0f, 0.92f)
            };
            _panel.AddChild(_headline);

            _body = new GTextField
            {
                name = "XINGSHU_DefensePointHint",
                touchable = false,
                autoSize = AutoSizeType.Height,
                align = AlignType.Left,
                UBBEnabled = true,
                stroke = 1.0f,
                strokeColor = new Color(0f, 0f, 0f, 0.90f)
            };
            _panel.AddChild(_body);
            window.AddChild(_panel);
        }

        Color accentColor;
        Color headColor;
        switch (plan.Tone)
        {
            case DefenseVerdictTone.Safe:
                accentColor = new Color(0.28f, 0.88f, 0.48f, 0.95f);
                headColor = new Color(0.45f, 0.97f, 0.62f, 1f);
                break;
            case DefenseVerdictTone.DangerDodge:
                accentColor = new Color(1.0f, 0.34f, 0.40f, 0.98f);
                headColor = new Color(1.0f, 0.50f, 0.46f, 1f);
                break;
            default:
                accentColor = new Color(1.0f, 0.78f, 0.28f, 0.95f);
                headColor = new Color(1.0f, 0.86f, 0.42f, 1f);
                break;
        }

        var headFmt = _headline.textFormat;
        if (headFmt.size != headSize || !headFmt.bold || headFmt.color != headColor)
        {
            headFmt.size = headSize;
            headFmt.bold = true;
            headFmt.lineSpacing = 4;
            headFmt.color = headColor;
            _headline.textFormat = headFmt;
        }

        var bodyFmt = _body.textFormat;
        if (bodyFmt.size != bodySize)
        {
            bodyFmt.size = bodySize;
            bodyFmt.lineSpacing = 5;
            bodyFmt.color = new Color(0.94f, 0.96f, 1.0f, 1f);
            _body.textFormat = bodyFmt;
        }

        float width = Mathf.Clamp(440f * _scale, 300f, Mathf.Min(560f, window.width * 0.31f));
        float textWidth = width - 34f;

        _headline.SetSize(textWidth, _headline.height);
        _headline.SetXY(20f, 12f);
        if (_headline.text != plan.Headline) _headline.text = plan.Headline;

        string bodyText = plan.CardActionLine + "\n" + plan.SummaryLine + "\n" + plan.DiceAndDodgeLine;
        _body.SetSize(textWidth, _body.height);
        _body.SetXY(20f, 12f + _headline.height + 6f);
        if (_body.text != bodyText) _body.text = bodyText;

        float height = 12f + _headline.height + 6f + _body.height + 14f;
        _panel.SetSize(width, height);
        _background.DrawRoundRect(width, height, new Color(0.05f, 0.065f, 0.095f, 0.90f), new float[] { 12f, 12f, 12f, 12f });
        _accentBar.SetXY(0f, 8f);
        _accentBar.DrawRoundRect(6f, Mathf.Max(20f, height - 16f), accentColor, new float[] { 4f, 4f, 4f, 4f });

        // Left arena margin requested by the player; stay off the fighters,
        // native top banner, and the right-side action buttons on both platforms.
        float posX = Mathf.Clamp(window.width * 0.125f, 16f, Mathf.Max(16f, window.width * 0.48f - width));
        float posY = Mathf.Clamp(window.height * 0.35f, 150f, Mathf.Max(150f, window.height - height - 165f));
        _panel.SetXY(posX, posY);
    }

    private void RemoveLabel()
    {
        if (_panel != null && !_panel.isDisposed) _panel.Dispose();
        _panel = null;
        _background = null;
        _accentBar = null;
        _headline = null;
        _body = null;
    }

    private void OnDestroy()
    {
        RemoveLabel();
        if (_instance == this) _instance = null;
    }
}
