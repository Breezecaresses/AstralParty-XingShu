using System;
using System.Collections.Generic;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using party.model;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;

namespace XingShuRuntime.Utilities;

/// <summary>
/// Standalone board HUD module ("游戏理解", module ID "megath-damage"). InsightView shows it:
/// - Megath (122) active skill ("轨道轰炸") theoretical max damage
/// - Mimi (108) active skill expected Star Coins & Vitamin Pill Heal stacks
/// - Universal stacked attack/damage calculator across Utility Knives, Heal, Mark/Target, Starlight & special chips.
/// </summary>
public sealed class MegathSkillDamageHint : MonoBehaviour
{
    private const float RefreshIntervalSeconds = 0.15f;

    private static MegathSkillDamageHint _instance;

    private readonly List<int> _costsBuffer = new List<int>(16);
    private readonly HashSet<int> _ownedRelicsBuffer = new HashSet<int>();

    private bool _enabled = XingShuConfigKeys.MegathDamageHintEnabledDefault;
    private bool _mimiEnabled = XingShuConfigKeys.GameInsightMimiEnabledDefault;
    private bool _stackDamageEnabled = XingShuConfigKeys.GameInsightStackDamageEnabledDefault;
    private float _posX = XingShuConfigKeys.MegathDamageHintPosXDefault;
    private float _posY = XingShuConfigKeys.MegathDamageHintPosYDefault;
    private float _scale = XingShuConfigKeys.MegathDamageHintScaleDefault;
    private bool _locked = XingShuConfigKeys.MegathDamageHintLockedDefault;
    private bool _collapsed = XingShuConfigKeys.MegathDamageHintCollapsedDefault;
    private bool _sessionHidden;
    private long _lastSessionRoomId;
    private float _nextTick;

    private InsightView _view;

    internal static bool IsEnabled => _instance != null
        ? _instance._enabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintEnabled, XingShuConfigKeys.MegathDamageHintEnabledDefault);

    internal static bool MimiEnabled => _instance != null
        ? _instance._mimiEnabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightMimiEnabled, XingShuConfigKeys.GameInsightMimiEnabledDefault);

    internal static bool StackDamageEnabled => _instance != null
        ? _instance._stackDamageEnabled
        : XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightStackDamageEnabled, XingShuConfigKeys.GameInsightStackDamageEnabledDefault);

    // Before it has been moved, the settings start from where it is.
    internal static float PosX => _instance != null
        ? _instance.AtHome() && _instance._view != null ? _instance._view.Spot.x : _instance._posX
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintPosX, XingShuConfigKeys.MegathDamageHintPosXDefault),
            0f, 1f, XingShuConfigKeys.MegathDamageHintPosXDefault);

    internal static float PosY => _instance != null
        ? _instance.AtHome() && _instance._view != null ? _instance._view.Spot.y : _instance._posY
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintPosY, XingShuConfigKeys.MegathDamageHintPosYDefault),
            0f, 1f, XingShuConfigKeys.MegathDamageHintPosYDefault);

    internal static float Scale => _instance != null
        ? _instance._scale
        : FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintScale, XingShuConfigKeys.MegathDamageHintScaleDefault),
            XingShuConfigKeys.MegathDamageHintScaleMin, XingShuConfigKeys.MegathDamageHintScaleMax, XingShuConfigKeys.MegathDamageHintScaleDefault);

    internal static bool Locked => _instance != null
        ? _instance._locked
        : XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintLocked, XingShuConfigKeys.MegathDamageHintLockedDefault);

    internal static bool IsCollapsed => _instance != null
        ? _instance._collapsed
        : XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintCollapsed, XingShuConfigKeys.MegathDamageHintCollapsedDefault);

    internal static bool IsSessionHidden => _instance != null && _instance._sessionHidden;

    internal static void SetEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MegathDamageHintEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._enabled = value;
            if (value) _instance._sessionHidden = false;
            _instance._nextTick = 0f;
            if (!value) _instance.RemovePanel();
        }
    }

    internal static void SetCollapsed(bool collapsed)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MegathDamageHintCollapsed, collapsed);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._collapsed = collapsed;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetSessionHidden(bool hidden)
    {
        if (_instance == null) return;
        _instance._sessionHidden = hidden;
        _instance._nextTick = 0f;
        if (hidden)
        {
            _instance.RemovePanel();
        }
    }

    internal static void ToggleSessionVisible()
    {
        if (!IsEnabled)
        {
            SetEnabled(true);
            return;
        }
        SetSessionHidden(!IsSessionHidden);
    }

    internal static void SetMimiEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.GameInsightMimiEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._mimiEnabled = value;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetStackDamageEnabled(bool value)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.GameInsightStackDamageEnabled, value);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._stackDamageEnabled = value;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetPosition(float normX, float normY)
    {
        float x = FloatingHintLayoutMath.FiniteClamp(normX, 0f, 1f, XingShuConfigKeys.MegathDamageHintPosXDefault);
        float y = FloatingHintLayoutMath.FiniteClamp(normY, 0f, 1f, XingShuConfigKeys.MegathDamageHintPosYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintPosX, x);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintPosY, y);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._posX = x;
            _instance._posY = y;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetScale(float scale)
    {
        float clamped = FloatingHintLayoutMath.FiniteClamp(
            scale, XingShuConfigKeys.MegathDamageHintScaleMin, XingShuConfigKeys.MegathDamageHintScaleMax, XingShuConfigKeys.MegathDamageHintScaleDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintScale, clamped);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._scale = clamped;
            _instance._nextTick = 0f;
        }
    }

    internal static void SetLocked(bool locked)
    {
        XingShuConfigService.SetBool(XingShuConfigKeys.MegathDamageHintLocked, locked);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._locked = locked;
            _instance._nextTick = 0f;
        }
    }

    internal static void ResetLayout()
    {
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintPosX, XingShuConfigKeys.MegathDamageHintPosXDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintPosY, XingShuConfigKeys.MegathDamageHintPosYDefault);
        XingShuConfigService.SetFloat(XingShuConfigKeys.MegathDamageHintScale, XingShuConfigKeys.MegathDamageHintScaleDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.MegathDamageHintLocked, XingShuConfigKeys.MegathDamageHintLockedDefault);
        XingShuConfigService.SetBool(XingShuConfigKeys.MegathDamageHintCollapsed, XingShuConfigKeys.MegathDamageHintCollapsedDefault);
        XingShuConfigService.Save();
        if (_instance != null)
        {
            _instance._posX = XingShuConfigKeys.MegathDamageHintPosXDefault;
            _instance._posY = XingShuConfigKeys.MegathDamageHintPosYDefault;
            _instance._scale = XingShuConfigKeys.MegathDamageHintScaleDefault;
            _instance._locked = XingShuConfigKeys.MegathDamageHintLockedDefault;
            _instance._collapsed = XingShuConfigKeys.MegathDamageHintCollapsedDefault;
            _instance._sessionHidden = false;
            _instance._nextTick = 0f;
        }
    }

    public static void Install(GameObject host)
    {
        if (_instance != null || host == null) return;
        _instance = host.AddComponent<MegathSkillDamageHint>();
        _instance.LoadConfig();
        MatchProtocolObserver.EnsureInstalled(host);
        try
        {
            AssistBall.RegisterAction(
                "game_insight",
                "游戏理解",
                ToggleSessionVisible,
                31,
                "攻击力加成、其他筹码和技能预测",
                "理解",
                () => IsEnabled && !IsSessionHidden);
        }
        catch { }
    }

    private void LoadConfig()
    {
        _enabled = XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintEnabled, XingShuConfigKeys.MegathDamageHintEnabledDefault);
        _mimiEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightMimiEnabled, XingShuConfigKeys.GameInsightMimiEnabledDefault);
        _stackDamageEnabled = XingShuConfigService.GetBool(XingShuConfigKeys.GameInsightStackDamageEnabled, XingShuConfigKeys.GameInsightStackDamageEnabledDefault);
        _collapsed = XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintCollapsed, XingShuConfigKeys.MegathDamageHintCollapsedDefault);
        _posX = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintPosX, XingShuConfigKeys.MegathDamageHintPosXDefault),
            0f, 1f, XingShuConfigKeys.MegathDamageHintPosXDefault);
        _posY = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintPosY, XingShuConfigKeys.MegathDamageHintPosYDefault),
            0f, 1f, XingShuConfigKeys.MegathDamageHintPosYDefault);
        _scale = FloatingHintLayoutMath.FiniteClamp(
            XingShuConfigService.GetFloat(XingShuConfigKeys.MegathDamageHintScale, XingShuConfigKeys.MegathDamageHintScaleDefault),
            XingShuConfigKeys.MegathDamageHintScaleMin, XingShuConfigKeys.MegathDamageHintScaleMax, XingShuConfigKeys.MegathDamageHintScaleDefault);
        _locked = XingShuConfigService.GetBool(XingShuConfigKeys.MegathDamageHintLocked, XingShuConfigKeys.MegathDamageHintLockedDefault);
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + RefreshIntervalSeconds;
        try
        {
            Tick();
        }
        catch (Exception)
        {
            RemovePanel();
        }
    }

    private void LateUpdate() => _view?.Tick();

    private InsightView View => _view ??= new InsightView(new InsightHost
    {
        Folded = () => _collapsed,
        Locked = () => _locked,
        AtHome = AtHome,
        Place = () => new Vector2(_posX, _posY),
        Moved = spot => SetPosition(spot.x, spot.y),
        Scale = () => _scale,
        Fold = () => SetCollapsed(!_collapsed),
        Settings = XingShuRuntime.UI.XingShuUICenter.OpenGameInsightPage,
        Close = () => SetSessionHidden(true),
    });

    // As long as nobody has moved it.
    private bool AtHome() => _posX == XingShuConfigKeys.MegathDamageHintPosXDefault && _posY == XingShuConfigKeys.MegathDamageHintPosYDefault;

    private void Tick()
    {
        if (!_enabled
            || !SimpleSingletonProvider<SceneManager>.hasInstance
            || SimpleSingletonProvider<SceneManager>.inst.currentType == null
            || SimpleSingletonProvider<SceneManager>.inst.currentType.Value != SceneType.Battle
            || !SimpleSingletonProvider<GameLogicManager>.hasInstance
            || !SimpleSingletonProvider<UIManager>.hasInstance)
        {
            RemovePanel();
            return;
        }

        var uiMgr = SimpleSingletonProvider<UIManager>.inst;
        var logic = SimpleSingletonProvider<GameLogicManager>.inst;
        long roomId = logic.room?.curRoomInfo?.Id ?? 0L;
        if (roomId > 0L && roomId != _lastSessionRoomId)
        {
            _lastSessionRoomId = roomId;
            _sessionHidden = false;
        }
        if (_sessionHidden)
        {
            RemovePanel();
            return;
        }
        var fight = logic.fight?.battleFightData;
        if ((fight != null && !fight.isEnd) || ShownNativeWindows.Find<FightWindow>(uiMgr) != null)
        {
            RemovePanel();
            return;
        }

        var self = logic.battle?.GetSelfPlayerData();
        if (self == null || self.player?.Hero == null || self.characterType != CharacterType.Hero)
        {
            RemovePanel();
            return;
        }

        var battleInfoUi = logic.battle?.battleInfo?.UIObject;
        if (battleInfoUi == null || battleInfoUi.isDisposed || !battleInfoUi.visible || !battleInfoUi.onStage
            || battleInfoUi.width < 320f || battleInfoUi.height < 240f)
        {
            RemovePanel();
            return;
        }

        var scene = new InsightScene { Hand = self.cardContainer?._HandCards?.Count ?? 0 };

        // Collect self chips & buff stacks once for Mimi + Stacked Damage
        CollectOwnedRelics(self, _ownedRelicsBuffer);
        int healStacks = ReadSelfHealStacks(self);
        // These two are never in the list of states, only in the properties.
        int starlightStacks = ReadLayers(self.Property?.SalaryCount);
        int energyStacks = ReadLayers(self.Property?.EnergyNum);
        int superEnergyStacks = ReadSelfBuffByNameOrIcon(self, "超强精力", "");
        bool hasBlueCurse = HasSelfBuffName(self, "青之诅咒");

        // 1. Megath (122) 轨道轰炸
        int heroId = self.player.Hero.HeroId;
        if (heroId == MegathSkillDamageMath.MegathHeroId)
        {
            int skillId = self.player.GetBattleActiveSkillId();
            if (skillId <= 0)
            {
                skillId = HandCardDisplayManager.IsPVEMode() ? MegathSkillDamageMath.PveSkillId : MegathSkillDamageMath.PvpSkillId;
            }
            SkillInfoConfigure skillCfg = null;
            if (StaticConfigure.Skill?.InfoDict != null)
            {
                StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out skillCfg);
            }
            _costsBuffer.Clear();
            var handCards = self.cardContainer?._HandCards;
            if (handCards != null)
            {
                for (int i = 0; i < handCards.Count; i++)
                {
                    var hc = handCards[i];
                    if (hc == null) continue;
                    int c = hc.BattleCost >= 0 ? hc.BattleCost : (hc.Config != null ? hc.Config.Cost : 0);
                    _costsBuffer.Add(Math.Max(0, c));
                }
            }
            bool hasPrecisionMarkedMonster = HasAliveMonsterWithBuff(
                logic.battle?.PlayerDatas,
                MegathSkillDamageMath.PrecisionStrikeBuffId);

            var summary = MegathSkillDamageMath.Compute(
                skillId,
                HandCardDisplayManager.IsPVEMode(),
                skillCfg?.Params,
                _costsBuffer,
                hasPrecisionMarkedMonster);

            int maxCd = skillCfg != null ? skillCfg.Round : 3;
            int curCd = self.Property?.activeSkillCD != null ? self.Property.activeSkillCD.Value : self.SkillCD;
            scene.Blocks.Add(InsightBlock.Megath(summary, curCd, maxCd,
                _ownedRelicsBuffer.Contains(GameInsightMath.ChipSmallFan) || _ownedRelicsBuffer.Contains(GameInsightMath.ChipBigFan)));
        }

        // 2. Mimi (108) 商品补货 / 过期回收 / 维生素药丸治愈
        if (_mimiEnabled && heroId == GameInsightMath.MimiHeroId)
        {
            var handCards = self.cardContainer?._HandCards;
            int handCount = handCards != null ? handCards.Count : 0;
            int battleCount = 0;
            if (handCards != null)
            {
                for (int i = 0; i < handCards.Count; i++)
                {
                    var hc = handCards[i];
                    if (hc?.Config == null) continue;
                    var ct = hc.Config.CardType;
                    if (ct == CardType.Attack || ct == CardType.Defend || ct == CardType.Counter)
                    {
                        battleCount++;
                    }
                }
            }
            bool hasVitamin = _ownedRelicsBuffer.Contains(GameInsightMath.ChipVitaminPill);
            int knifeCount = (_ownedRelicsBuffer.Contains(GameInsightMath.ChipUtilityKnifeBasic) ? 1 : 0)
                + (_ownedRelicsBuffer.Contains(GameInsightMath.ChipUtilityKnifeSharp) ? 1 : 0);
            int curCd = self.Property?.activeSkillCD != null ? self.Property.activeSkillCD.Value : self.SkillCD;
            scene.Blocks.Add(InsightBlock.Mimi(GameInsightMath.ComputeMimiSkill(handCount, battleCount, hasVitamin, healStacks, knifeCount, curCd)));
        }

        int panelAtk = self.Property?.ATK != null ? self.Property.ATK.Value : 0;
        scene.Sum = GameInsightMath.ComputeStackedDamage(new StackedDamageInput { BasePanelAtk = panelAtk });

        // 3. Universal Stacked Damage Calculator (All characters)
        if (_stackDamageEnabled && _ownedRelicsBuffer.Count > 0)
        {
            ReadMonsterSummary(
                logic.battle?.PlayerDatas,
                out int maxMonsterMark,
                out int maxMonsterDef,
                out bool hasBossMonster,
                out bool anyTargetSlowed,
                out string markTargetName);

            int hp = self.Property?.HP != null ? self.Property.HP.Value : self.player.Hero.Hp;
            int maxHp = self.Property != null && self.Property.maxHP > 0 ? self.Property.maxHP : self.player.Hero.MaxHp;
            int baseHeroMaxHp = 0;
            try
            {
                var chCfg = heroId.GetCharacterConfigure();
                if (chCfg != null) baseHeroMaxHp = chCfg.Blood;
            }
            catch { }
            int extraMaxHp = baseHeroMaxHp > 0 ? Math.Max(0, maxHp - baseHeroMaxHp) : 0;
            int gold = self.Property?.gold != null ? self.Property.gold.Value : self.player.Hero.Gold;

            scene.Sum = GameInsightMath.ComputeStackedDamage(new StackedDamageInput
            {
                BasePanelAtk = panelAtk,
                Hp = hp,
                MaxHp = maxHp,
                ExtraMaxHp = extraMaxHp,
                Gold = gold,
                HealStacks = healStacks,
                StarlightStacks = starlightStacks,
                ElectricStacks = energyStacks,
                SuperEnergyStacks = superEnergyStacks,
                HasBlueCurse = hasBlueCurse,
                MaxMonsterMarkStacks = maxMonsterMark,
                MaxMonsterDefense = maxMonsterDef,
                HasBossMonster = hasBossMonster,
                AnyTargetSlowed = anyTargetSlowed,
                MarkTargetName = markTargetName,
                OwnedRelics = _ownedRelicsBuffer,
            });
        }

        if (scene.Empty) RemovePanel();
        else View.Show(battleInfoUi, scene);
    }

    private static void CollectOwnedRelics(BattlePlayerData self, HashSet<int> target)
    {
        target.Clear();
        if (self == null) return;
        // 1. Live equipped relics from BattlePlayerData.GetRelicIds() (authoritative in PVE/PVP!)
        try
        {
            var liveRelics = self.GetRelicIds();
            if (liveRelics != null)
            {
                for (int i = 0; i < liveRelics.Count; i++)
                {
                    if (liveRelics[i] > 0) target.Add(liveRelics[i]);
                }
            }
        }
        catch { }

        // 2. Fallback/union from Hero.SelectRelics map
        var rel = self.player?.Hero?.SelectRelics;
        if (rel != null)
        {
            foreach (var kv in rel)
            {
                if (kv.Key > 0 && kv.Value) target.Add(kv.Key);
            }
        }

        // 3. Fallback/union from MatchProtocolObserver economy ledger (covers packets before native refresh)
        long selfId = self.player != null ? self.player.Id : 0L;
        if (selfId > 0L)
        {
            var snapshots = MatchProtocolObserver.EconomyLedger.GetPlayerSnapshots();
            for (int i = 0; i < snapshots.Count; i++)
            {
                if (snapshots[i].PlayerId != selfId) continue;
                var owned = snapshots[i].OwnedRelicIds;
                for (int r = 0; r < owned.Count; r++)
                {
                    if (owned[r] > 0) target.Add(owned[r]);
                }
                break;
            }
        }
    }

    private static int ReadSelfHealStacks(BattlePlayerData self)
    {
        int propCure = 0;
        try
        {
            if (self.Property?.CureCount?.property != null)
            {
                propCure = Math.Max(0, self.Property.CureCount.property.Value);
            }
        }
        catch { }
        int dictCure = ReadSelfBuffByNameOrIcon(self, "治愈", "kva0b0");
        return Math.Max(propCure, dictCure);
    }

    private static int ReadLayers(PropertyData<int> data) => data?.property != null ? Math.Max(0, data.property.Value) : 0;

    private static int ReadSelfBuffByNameOrIcon(BattlePlayerData unit, string nameMatch, string iconToken)
    {
        int best = 0;
        var dict = unit?.buffContainer?._buffDict;
        if (dict == null || dict.Count == 0) return 0;
        foreach (var b in dict.Values)
        {
            if (b == null || b.BuffId <= 0) continue;
            string bName = GameTextResolver.GetBuffName(b.BuffId);
            string bIcon = GameTextResolver.GetBuffIcon(b.BuffId);
            bool hit = (!string.IsNullOrEmpty(nameMatch) && bName.IndexOf(nameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                || (!string.IsNullOrEmpty(iconToken) && bIcon.IndexOf(iconToken, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hit)
            {
                // A state can stay with no layers left, and then it adds nothing.
                best = Math.Max(best, b.Progress);
            }
        }
        return best;
    }

    private static bool HasSelfBuffName(BattlePlayerData unit, string nameMatch)
    {
        var dict = unit?.buffContainer?._buffDict;
        if (dict == null || dict.Count == 0) return false;
        foreach (var b in dict.Values)
        {
            if (b == null || b.BuffId <= 0) continue;
            string bName = GameTextResolver.GetBuffName(b.BuffId);
            if (!string.IsNullOrEmpty(bName) && bName.IndexOf(nameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    private static void ReadMonsterSummary(
        List<BattlePlayerData> players,
        out int maxMark,
        out int maxDef,
        out bool hasBoss,
        out bool anySlowed,
        out string targetName)
    {
        maxMark = 0;
        maxDef = 0;
        hasBoss = false;
        anySlowed = false;
        targetName = "";
        if (players == null) return;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.characterType != CharacterType.Monster) continue;
            if (p.Property?.HP == null || p.Property.HP.Value <= 0) continue;
            if (p.player?.Hero != null && p.player.Hero.MonsterType == Hero.Types.MonsterType.PveAllyMonster) continue;
            if (p.player?.Hero != null && (p.player.Hero.MonsterType == Hero.Types.MonsterType.Boss || p.player.Hero.MonsterType == Hero.Types.MonsterType.PveBoss))
            {
                hasBoss = true;
            }
            int def = p.Property?.DEF != null ? p.Property.DEF.Value : 0;
            if (def > maxDef) maxDef = def;

            int propMark = 0;
            try
            {
                if (p.Property?.MarkCount?.property != null)
                {
                    propMark = Math.Max(0, p.Property.MarkCount.property.Value);
                }
            }
            catch { }
            int buffMark = ReadSelfBuffByNameOrIcon(p, "标记", "kva0b1");
            int mark = Math.Max(propMark, buffMark);
            if (mark > maxMark)
            {
                maxMark = mark;
                string mNick = p.player != null ? p.player.GetNick() : null;
                targetName = !string.IsNullOrEmpty(mNick) ? GameTextResolver.StripRichTags(mNick) : "怪物";
            }

            if (p.Property != null && p.Property.ExtraMovePoint < 0)
            {
                anySlowed = true;
            }
        }
    }

    private static bool HasAliveMonsterWithBuff(List<BattlePlayerData> players, int buffId)
    {
        if (players == null) return false;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.characterType != CharacterType.Monster) continue;
            if (p.Property?.HP == null || p.Property.HP.Value <= 0) continue;
            var dict = p.buffContainer?._buffDict;
            if (dict == null || dict.Count == 0) continue;
            foreach (var buff in dict.Values)
            {
                if (buff != null && buff.BuffId == buffId)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void RemovePanel() => _view?.Drop();

    private void OnDestroy()
    {
        RemovePanel();
        if (_instance == this)
        {
            _instance = null;
            try { AssistBall.Unregister("game_insight"); } catch { }
        }
    }
}
