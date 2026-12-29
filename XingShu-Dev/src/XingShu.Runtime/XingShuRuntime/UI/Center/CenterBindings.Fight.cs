using System;
using System.Collections.Generic;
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
        // ── defense-hint ──
        s.Switch("defense-hint/on", () => DefensePointHint.IsEnabled, DefensePointHint.SetEnabled, true);
        s.Percent("defense-hint/size", () => DefensePointHint.Scale, v => DefensePointHint.SetScale(FightScale(v)),
            XingShuConfigKeys.DefenseHintScaleDefault);

        // ── combat-card-points ──
        s.Switch("combat-card-points/on", () => BattleCardPointHint.IsEnabled, BattleCardPointHint.SetEnabled,
            XingShuConfigKeys.BattleCardPointHintEnabledDefault);
        s.Switch("combat-card-points/others", () => BattleCardPointHint.ShowForOthers, BattleCardPointHint.SetShowForOthers,
            XingShuConfigKeys.BattleCardPointShowForOthersDefault);
        // X is the margin of both sides: the left plate goes right while the right one goes left.
        s.Place("combat-card-points/points", new CenterPlace
        {
            Name = "点数牌",
            Scale = () => BattleCardPointHint.Scale, SetScale = v => BattleCardPointHint.SetScale(FightScale(v)),
            LeastScale = XingShuConfigKeys.BattleCardPointScaleMin, MostScale = XingShuConfigKeys.BattleCardPointScaleMax,
            X = () => Mathf.Clamp(BattleCardPointHint.AtkX, 0f, .45f), SetX = BattleCardPointHint.SetMirrorMarginX,
            LeastX = 0f, MostX = .45f, StepX = FightShareStep,
            Y = () => BattleCardPointHint.AtkY, SetY = BattleCardPointHint.SetUnifiedY,
            LeastY = 0f, MostY = 1f, StepY = FightShareStep,
            Locked = () => BattleCardPointHint.Locked, SetLocked = BattleCardPointHint.SetLocked,
            Reset = BattleCardPointHint.ResetLayout,
            // Dragged one by one, they need not mirror each other.
            Keep = BattleCardPointHint.KeepLayout,
        });

        // ── combat-detail-hud ──
        s.Switch("combat-detail-hud/on", () => CombatDetailHudRuntime.IsEnabled, CombatDetailHudRuntime.SetEnabled,
            XingShuConfigKeys.CombatDetailHudEnabledDefault);
        s.Choice("combat-detail-hud/look", () => CombatDetailHudRuntime.DisplayMode, CombatDetailHudRuntime.SetDisplayMode,
            XingShuConfigKeys.CombatDetailHudDisplayModeDefault);
        s.Switch("combat-detail-hud/early", () => CombatDetailHudRuntime.ShowOnChallenge, CombatDetailHudRuntime.SetShowOnChallenge,
            XingShuConfigKeys.CombatDetailHudShowOnChallengeDefault);
        s.Switch("combat-detail-hud/others", () => CombatDetailHudRuntime.ShowForOthers, CombatDetailHudRuntime.SetShowForOthers,
            XingShuConfigKeys.CombatDetailHudShowForOthersDefault);
        s.Percent("combat-detail-hud/size", () => CombatDetailHudRuntime.Scale, v => CombatDetailHudRuntime.SetScale(FightScale(v)),
            CombatDetailHudRuntime.DefaultScale);
        // Only the icons have a name below them.
        s.Switch("combat-detail-hud/names", () => CombatDetailHudRuntime.ShowCaptions, CombatDetailHudRuntime.SetShowCaptions,
            XingShuConfigKeys.CombatDetailHudShowCaptionsDefault).ShownIf(() => CombatDetailHudRuntime.DisplayMode == 0);
        s.Switch("combat-detail-hud/chips", () => CombatDetailHudRuntime.ShowRelics, CombatDetailHudRuntime.SetShowRelics,
            XingShuConfigKeys.CombatDetailHudShowRelicsDefault);
        s.Switch("combat-detail-hud/all", () => CombatDetailHudRuntime.ShowAllBuffs, CombatDetailHudRuntime.SetShowAllBuffs,
            XingShuConfigKeys.CombatDetailHudShowAllBuffsDefault);
        s.Switch("combat-detail-hud/glow", () => CombatDetailHudRuntime.ShowVfx, CombatDetailHudRuntime.SetShowVfx,
            XingShuConfigKeys.CombatDetailHudShowVfxDefault);
        s.Choice("combat-detail-hud/side", () => CombatDetailHudRuntime.Placement, CombatDetailHudRuntime.SetPlacement,
            XingShuConfigKeys.CombatDetailHudPlacementDefault);
        // Where it has been dragged to, this offset is not used.
        s.Slide("combat-detail-hud/height", () => CombatDetailHudRuntime.OffsetY, v => CombatDetailHudRuntime.SetOffsetY(Mathf.Round(v)),
            XingShuConfigKeys.CombatDetailHudOffsetYDefault).ShownIf(() => CombatDetailHudRuntime.Placement != 3);
        s.Text("combat-detail-hud/skip", () => CombatDetailHudRuntime.ExcludedBuffIdsRaw, CombatDetailHudRuntime.SetExcludedBuffIds);
        s.Text("combat-detail-hud/still", () => CombatDetailHudRuntime.ExcludedVfxIdsRaw, CombatDetailHudRuntime.SetExcludedVfxIds)
            .ShownIf(() => CombatDetailHudRuntime.ShowVfx);

        s.Place("combat-detail-hud/cards", new CenterPlace
        {
            Name = "状态图标",
            Scale = () => CombatDetailHudRuntime.Scale, SetScale = v => CombatDetailHudRuntime.SetScale(FightScale(v)),
            LeastScale = XingShuConfigKeys.CombatDetailHudScaleMin, MostScale = XingShuConfigKeys.CombatDetailHudScaleMax,
            Locked = () => CombatDetailHudRuntime.Locked, SetLocked = CombatDetailHudRuntime.SetLocked,
            // That also changes how it is shown. Only the places are wanted here.
            Reset = () =>
            {
                int look = CombatDetailHudRuntime.DisplayMode;
                bool names = CombatDetailHudRuntime.ShowCaptions;
                CombatDetailHudRuntime.ResetLayout();
                CombatDetailHudRuntime.SetDisplayMode(look);
                CombatDetailHudRuntime.SetShowCaptions(names);
            },
            Keep = CombatDetailHudRuntime.KeepLayout,
        });

        // ── knockback-preview ──
        s.Switch("knockback-preview/on", () => MonsterKillProbability.IsEnabled, v => MonsterKillProbability.IsEnabled = v,
            XingShuConfigKeys.MatchKillEnabledDefault);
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
        s.Place("knockback-preview/text", new CenterPlace
        {
            Name = "击飞字牌",
            Scale = () => MonsterKillProbability.FightFontSize / letters,
            SetScale = v => MonsterKillProbability.AdjustStyle(Mathf.RoundToInt(v * letters) - MonsterKillProbability.FightFontSize, 0f, 0f),
            LeastScale = XingShuConfigKeys.MatchKillFightSizeMin / letters, MostScale = XingShuConfigKeys.MatchKillFightSizeMax / letters,
            X = () => MonsterKillProbability.FightX, SetX = v => MonsterKillProbability.AdjustStyle(0, v - MonsterKillProbability.FightX, 0f),
            LeastX = XingShuConfigKeys.MatchKillFightXMin, MostX = XingShuConfigKeys.MatchKillFightXMax, StepX = 4f,
            Y = () => MonsterKillProbability.FightY, SetY = v => MonsterKillProbability.AdjustStyle(0, 0f, v - MonsterKillProbability.FightY),
            LeastY = XingShuConfigKeys.MatchKillFightYMin, MostY = XingShuConfigKeys.MatchKillFightYMax, StepY = 4f,
            Reset = () => MonsterKillProbability.AdjustStyle(XingShuConfigKeys.MatchKillFightSizeDefault - MonsterKillProbability.FightFontSize,
                XingShuConfigKeys.MatchKillFightXDefault - MonsterKillProbability.FightX, XingShuConfigKeys.MatchKillFightYDefault - MonsterKillProbability.FightY),
        });

        // ── megath-damage ──
        s.Switch("megath-damage/on", () => MegathSkillDamageHint.IsEnabled, MegathSkillDamageHint.SetEnabled,
            XingShuConfigKeys.MegathDamageHintEnabledDefault);
        s.Many("megath-damage/show",
            CenterStore.SwitchOf(() => MegathSkillDamageHint.StackDamageEnabled, MegathSkillDamageHint.SetStackDamageEnabled,
                XingShuConfigKeys.GameInsightStackDamageEnabledDefault),
            CenterStore.SwitchOf(() => MegathSkillDamageHint.MimiEnabled, MegathSkillDamageHint.SetMimiEnabled,
                XingShuConfigKeys.GameInsightMimiEnabledDefault),
            CenterStore.SwitchOf(() => MegathSkillDamageHint.FannyEnabled, MegathSkillDamageHint.SetFannyEnabled,
                XingShuConfigKeys.GameInsightFannyEnabledDefault));
        s.Press("megath-damage/back", MegathSkillDamageHint.ToggleSessionVisible)
            .ShownIf(() => MegathSkillDamageHint.IsEnabled && MegathSkillDamageHint.IsSessionHidden);
        s.Place("megath-damage/window", new CenterPlace
        {
            Name = "伤害小窗",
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

    // The old pages keep these sizes in steps of 5%.
    private static float FightScale(float scale) => Mathf.Round(scale * 20f) / 20f;

    private static string KnockbackHex(int ink) => "#" + ink.ToString("X6");

    // -1: a colour that is not among those offered.
    private static int KnockbackInk(int[] inks, string stored) =>
        MonsterKillProbability.TryParseHexColor(stored, out _, out string hex) ? Array.FindIndex(inks, ink => KnockbackHex(ink) == hex) : -1;
}
