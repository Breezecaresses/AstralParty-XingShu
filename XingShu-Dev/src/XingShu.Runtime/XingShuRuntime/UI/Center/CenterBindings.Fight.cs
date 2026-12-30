using System;
using System.Collections.Generic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.Core;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Utilities;

namespace XingShuRuntime.UI.Center;

internal static partial class CenterBindings
{
    // The share of the screen one press of an arrow moves a part.
    private const float FightShareStep = .005f;

    private static void BindFight(CenterStore s)
    {
        // The next four features show a fight in the same style, and in two of the styles they share one part.
        CenterPictures.FightStyle = FightStyle;
        CenterPlace board = Shared("记分牌", FightPlace.Board, FightHudStyle.Board), shelf = Shared("横条", FightPlace.Shelf, FightHudStyle.Shelf);
        // Fights are few and short. Between them the window would step aside for nothing.
        foreach (string id in new[] { "defense-hint", "combat-card-points", "combat-detail-hud", "knockback-preview" })
        {
            CenterFeature feature = CenterCatalog.Find(id);
            foreach (CenterItem item in feature.First) item.Seen = FightOn;
            foreach (CenterItem item in feature.More) item.Seen = FightOn;
        }

        // ── defense-hint ──
        s.Switch("defense-hint/on", () => DefensePointHint.IsEnabled, DefensePointHint.SetEnabled, true);
        s.Choice("defense-hint/style", FightStyle, SetFightStyle, XingShuConfigKeys.FightHudStyleDefault);
        s.Switch("defense-hint/attack", () => DefensePointHint.Attacks, DefensePointHint.SetAttacks, XingShuConfigKeys.AttackHintEnabledDefault);
        s.Percent("defense-hint/size", () => DefensePointHint.Scale, v => DefensePointHint.SetScale(FightScale(v)),
            XingShuConfigKeys.DefenseHintScaleDefault);
        s.Place("defense-hint/board", board);
        s.Place("defense-hint/shelf", shelf);

        // ── combat-card-points ──
        s.Switch("combat-card-points/on", () => BattleCardPointHint.IsEnabled, BattleCardPointHint.SetEnabled,
            XingShuConfigKeys.BattleCardPointHintEnabledDefault);
        s.Choice("combat-card-points/style", FightStyle, SetFightStyle, XingShuConfigKeys.FightHudStyleDefault);
        s.Switch("combat-card-points/others", () => BattleCardPointHint.ShowForOthers, BattleCardPointHint.SetShowForOthers,
            XingShuConfigKeys.BattleCardPointShowForOthersDefault);
        s.Place("combat-card-points/points", InFight("点数条", FightPlace.Points, FightHudStyle.Beside,
            () => BattleCardPointHint.Scale, v => BattleCardPointHint.SetScale(FightScale(v)),
            XingShuConfigKeys.BattleCardPointScaleMin, XingShuConfigKeys.BattleCardPointScaleMax, XingShuConfigKeys.BattleCardPointScaleDefault, true));
        s.Place("combat-card-points/board", board);
        s.Place("combat-card-points/shelf", shelf);

        // ── combat-detail-hud ──
        s.Switch("combat-detail-hud/on", () => CombatDetailHudRuntime.IsEnabled, CombatDetailHudRuntime.SetEnabled,
            XingShuConfigKeys.CombatDetailHudEnabledDefault);
        s.Choice("combat-detail-hud/style", FightStyle, SetFightStyle, XingShuConfigKeys.FightHudStyleDefault);
        s.Choice("combat-detail-hud/look", () => CombatDetailHudRuntime.DisplayMode, CombatDetailHudRuntime.SetDisplayMode,
            XingShuConfigKeys.CombatDetailHudDisplayModeDefault);
        s.Switch("combat-detail-hud/early", () => CombatDetailHudRuntime.ShowOnChallenge, CombatDetailHudRuntime.SetShowOnChallenge,
            XingShuConfigKeys.CombatDetailHudShowOnChallengeDefault);
        s.Switch("combat-detail-hud/others", () => CombatDetailHudRuntime.ShowForOthers, CombatDetailHudRuntime.SetShowForOthers,
            XingShuConfigKeys.CombatDetailHudShowForOthersDefault);
        s.Percent("combat-detail-hud/size", () => CombatDetailHudRuntime.Scale, v => CombatDetailHudRuntime.SetScale(FightScale(v)),
            CombatDetailHudRuntime.DefaultScale);
        // Only the icons have a name below them. Those on the shelf have none, but those beside the challenge do.
        s.Switch("combat-detail-hud/names", () => CombatDetailHudRuntime.ShowCaptions, CombatDetailHudRuntime.SetShowCaptions,
            XingShuConfigKeys.CombatDetailHudShowCaptionsDefault).ShownIf(() => CombatDetailHudRuntime.DisplayMode == 0 && (FightHudSettings.Style != FightHudStyle.Shelf || CombatDetailHudRuntime.ShowOnChallenge));
        s.Switch("combat-detail-hud/chips", () => CombatDetailHudRuntime.ShowRelics, CombatDetailHudRuntime.SetShowRelics,
            XingShuConfigKeys.CombatDetailHudShowRelicsDefault);
        s.Switch("combat-detail-hud/all", () => CombatDetailHudRuntime.ShowAllBuffs, CombatDetailHudRuntime.SetShowAllBuffs,
            XingShuConfigKeys.CombatDetailHudShowAllBuffsDefault);
        s.Switch("combat-detail-hud/glow", () => CombatDetailHudRuntime.ShowVfx, CombatDetailHudRuntime.SetShowVfx,
            XingShuConfigKeys.CombatDetailHudShowVfxDefault);
        s.Choice("combat-detail-hud/side", () => (int)CombatDetailHudRuntime.StatesPlace, CombatDetailHudRuntime.SetPlacement,
            XingShuConfigKeys.CombatDetailHudPlacementDefault);
        s.Slide("combat-detail-hud/height", () => FightHudSettings.Y(FightPlace.States), v => FightHudSettings.SetY(FightPlace.States, Mathf.Round(v)), 0f);
        s.Text("combat-detail-hud/skip", () => CombatDetailHudRuntime.ExcludedBuffIdsRaw, CombatDetailHudRuntime.SetExcludedBuffIds);
        s.Text("combat-detail-hud/still", () => CombatDetailHudRuntime.ExcludedVfxIdsRaw, CombatDetailHudRuntime.SetExcludedVfxIds)
            .ShownIf(() => CombatDetailHudRuntime.ShowVfx);

        s.Place("combat-detail-hud/cards", InFight("状态图标", FightPlace.States, FightHudStyle.Beside,
            () => CombatDetailHudRuntime.Scale, v => CombatDetailHudRuntime.SetScale(FightScale(v)),
            XingShuConfigKeys.CombatDetailHudScaleMin, XingShuConfigKeys.CombatDetailHudScaleMax, CombatDetailHudRuntime.DefaultScale, true));
        s.Place("combat-detail-hud/board", board);
        s.Place("combat-detail-hud/shelf", shelf);

        // ── knockback-preview ──
        s.Switch("knockback-preview/on", () => MonsterKillProbability.IsEnabled, v => MonsterKillProbability.IsEnabled = v,
            XingShuConfigKeys.MatchKillEnabledDefault);
        s.Choice("knockback-preview/style", FightStyle, SetFightStyle, XingShuConfigKeys.FightHudStyleDefault);
        // Not saved: it is on again after every start of the game.
        s.Switch("knockback-preview/drag", () => MonsterKillProbability.PreviewCards, v => MonsterKillProbability.PreviewCards = v, true);
        s.Choice("knockback-preview/tint", () => MonsterKillProbability.AutoColorEnabled ? 0 : 1,
            v => MonsterKillProbability.AutoColorEnabled = v == 0, XingShuConfigKeys.MatchKillAutoColorDefault ? 0 : 1);
        int[] inks = Array.Find(CenterCatalog.Find("knockback-preview").First, item => item.Id == "color").Colors;
        s.Choice("knockback-preview/color", () => KnockbackInk(inks, MonsterKillProbability.ProbabilityColorHex), v =>
        {
            if (v < 0 || v >= inks.Length) return;
            MonsterKillProbability.SetProbabilityColor(KnockbackHex(inks[v]));
        }, KnockbackInk(inks, XingShuConfigKeys.MatchKillProbabilityColorDefault));
        s.Switch("knockback-preview/rainbow", () => MonsterKillProbability.Rainbow100Enabled, v => MonsterKillProbability.Rainbow100Enabled = v,
            XingShuConfigKeys.MatchKillRainbow100Default);
        s.Also("knockback-preview", () =>
        {
            string was = MonsterKillProbability.TargetColorHex;
            if (string.Equals(was, XingShuConfigKeys.MatchKillTargetColorDefault, StringComparison.OrdinalIgnoreCase)) return null;
            MonsterKillProbability.SetTargetColor(XingShuConfigKeys.MatchKillTargetColorDefault);
            return () => MonsterKillProbability.SetTargetColor(was);
        });
        // Stored as the size of the letters. 1 is the size it comes with.
        const float letters = XingShuConfigKeys.MatchKillFightSizeDefault;
        s.Place("knockback-preview/text", InFight("击飞概率", FightPlace.Odds, FightHudStyle.Beside,
            () => MonsterKillProbability.FightFontSize / letters,
            v => MonsterKillProbability.AdjustStyle(Mathf.RoundToInt(v * letters) - MonsterKillProbability.FightFontSize, 0f, 0f),
            XingShuConfigKeys.MatchKillFightSizeMin / letters, XingShuConfigKeys.MatchKillFightSizeMax / letters, 1f));
        s.Place("knockback-preview/board", board);
        s.Place("knockback-preview/shelf", shelf);

        // ── megath-damage ──
        s.Switch("megath-damage/on", () => MegathSkillDamageHint.IsEnabled, MegathSkillDamageHint.SetEnabled,
            XingShuConfigKeys.MegathDamageHintEnabledDefault);
        s.Switch("megath-damage/fold", () => MegathSkillDamageHint.IsCollapsed, MegathSkillDamageHint.SetCollapsed,
            XingShuConfigKeys.MegathDamageHintCollapsedDefault);
        s.Many("megath-damage/show",
            CenterStore.SwitchOf(() => MegathSkillDamageHint.StackDamageEnabled, MegathSkillDamageHint.SetStackDamageEnabled,
                XingShuConfigKeys.GameInsightStackDamageEnabledDefault),
            CenterStore.SwitchOf(() => MegathSkillDamageHint.MimiEnabled, MegathSkillDamageHint.SetMimiEnabled,
                XingShuConfigKeys.GameInsightMimiEnabledDefault));
        s.Press("megath-damage/back", MegathSkillDamageHint.ToggleSessionVisible)
            .ShownIf(() => MegathSkillDamageHint.IsEnabled && MegathSkillDamageHint.IsSessionHidden);
        s.Place("megath-damage/window", new CenterPlace
        {
            Name = "右边的筹码条",
            Scale = () => MegathSkillDamageHint.Scale, SetScale = v => MegathSkillDamageHint.SetScale(FightScale(v)),
            LeastScale = XingShuConfigKeys.MegathDamageHintScaleMin, MostScale = XingShuConfigKeys.MegathDamageHintScaleMax,
            X = () => MegathSkillDamageHint.PosX, SetX = v => MegathSkillDamageHint.SetPosition(v, MegathSkillDamageHint.PosY),
            LeastX = 0f, MostX = 1f, StepX = FightShareStep,
            Y = () => MegathSkillDamageHint.PosY, SetY = v => MegathSkillDamageHint.SetPosition(MegathSkillDamageHint.PosX, v),
            LeastY = 0f, MostY = 1f, StepY = FightShareStep,
            Locked = () => MegathSkillDamageHint.Locked, SetLocked = MegathSkillDamageHint.SetLocked,
            Reset = MegathSkillDamageHint.ResetLayout,
        });

        // ── skill-choice-showcase ──
        s.Switch("skill-choice-showcase/cards", () => SelectionShowcaseOverlay.EmmaEnabled, SelectionShowcaseOverlay.SetEmmaEnabled,
            XingShuConfigKeys.GameInsightEmmaCardShowcaseEnabledDefault);
        s.Switch("skill-choice-showcase/fanny", () => SelectionShowcaseOverlay.FannyEnabled, SelectionShowcaseOverlay.SetFannyEnabled,
            XingShuConfigKeys.GameInsightFannyCardShowcaseEnabledDefault);
        s.Switch("skill-choice-showcase/after", () => SelectionShowcaseOverlay.AutoHide, SelectionShowcaseOverlay.SetAutoHide,
            XingShuConfigKeys.SelectionShowcaseAutoHideDefault);
        BindTeamPick(s, "skill-choice-showcase", "选牌弹窗", SelectionShowcaseKind.EmmaSkillCard, 29);
        s.Also("skill-choice-showcase", TeamPickSettings.BringBothHome);

        // ── select-map-name ──
        s.Switch("select-map-name/on", () => SelectRoleMapNameHint.IsEnabled, SelectRoleMapNameHint.SetEnabled,
            XingShuConfigKeys.SelectRoleMapNameEnabledDefault);
        s.Place("select-map-name/map", new CenterPlace
        {
            Name = "地图牌",
            Scale = () => SelectRoleMapNameHint.Scale, SetScale = v => SelectRoleMapNameHint.SetScale(FightScale(v)),
            LeastScale = XingShuConfigKeys.SelectRoleMapNameScaleMin, MostScale = XingShuConfigKeys.SelectRoleMapNameScaleMax,
            X = () => SelectRoleMapNameHint.PosX, SetX = v => SelectRoleMapNameHint.SetPosition(v, SelectRoleMapNameHint.PosY),
            LeastX = 0f, MostX = 1f, StepX = FightShareStep,
            Y = () => SelectRoleMapNameHint.PosY, SetY = v => SelectRoleMapNameHint.SetPosition(SelectRoleMapNameHint.PosX, v),
            LeastY = 0f, MostY = 1f, StepY = FightShareStep,
            Step = SelectRoleMapNameHint.Step,
            Locked = () => SelectRoleMapNameHint.Locked, SetLocked = SelectRoleMapNameHint.SetLocked,
            Reset = SelectRoleMapNameHint.ResetLayout,
        });
    }

    // Its window can also stay open with nothing on it.
    private static bool FightOn() => SimpleSingletonProvider<UIManager>.hasInstance
        && ShownNativeWindows.Find<FightWindow>(SimpleSingletonProvider<UIManager>.inst)?.contentPane is UIFightWindow fight && fight.step?.selectedIndex > 0;

    private static int FightStyle() => (int)FightHudSettings.Style;

    private static void SetFightStyle(int style) => FightHudSettings.Style = (FightHudStyle)style;

    // How far one press of an arrow goes.
    private const float FightStep = 4f;

    private static CenterPlace Shared(string name, FightPlace place, FightHudStyle style) => InFight(name, place, style, () => FightHudSettings.Size(place),
        v => FightHudSettings.SetSize(place, FightScale(v)), FightHudSettings.LeastSize, FightHudSettings.MostSize, 1f);

    // A part of what is shown in a fight. It is only there in this style. twice: there is one on each side, and how far they are
    // from where they belong counts away from the middle. The arrows are about the left one, and the right one mirrors it.
    private static CenterPlace InFight(string name, FightPlace place, FightHudStyle style, Func<float> scale, Action<float> setScale, float least, float most, float normal, bool twice = false)
    {
        float right = twice ? -1f : 1f;
        return new CenterPlace
        {
            Name = name,
            Scale = scale, SetScale = setScale, LeastScale = least, MostScale = most,
            X = () => FightHudSettings.X(place) * right, SetX = v => FightHudSettings.SetX(place, v * right),
            LeastX = -FightHudSettings.FarX, MostX = FightHudSettings.FarX,
            Y = () => FightHudSettings.Y(place), SetY = v => FightHudSettings.SetY(place, v),
            LeastY = -FightHudSettings.FarY, MostY = FightHudSettings.FarY,
            Step = (x, y) => FightHudPlacing.Step(place, x * right * FightStep, y * FightStep),
            Reset = () =>
            {
                setScale(normal);
                FightHudSettings.BringHome(place);
            },
            Show = on => FightHudPlacing.Show(place, on),
            There = () => FightHudSettings.Style == style,
        };
    }

    // The old pages keep these sizes in steps of 5%.
    private static float FightScale(float scale) => Mathf.Round(scale * 20f) / 20f;

    private static string KnockbackHex(int ink) => "#" + ink.ToString("X6");

    // -1: a colour that is not among those offered.
    private static int KnockbackInk(int[] inks, string stored) =>
        MonsterKillProbability.TryParseHexColor(stored, out _, out string hex) ? Array.FindIndex(inks, ink => KnockbackHex(ink) == hex) : -1;
}
