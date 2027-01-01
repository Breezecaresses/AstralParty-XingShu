using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using XingShuRuntime.MatchPort;
using XingShuRuntime.Social;
using XingShuRuntime.UI;

namespace XingShuRuntime.Utilities;

// What the board has to know of the match.
internal static class StatsBoardSource
{
    // Where the numbers of StatsMetric are in a frame, and in the settings of what is shown.
    private static readonly int[] InFrame = { 2, 9, 0, 3, 4, 6, 5, 8, 1 }, InCatalog = { 2, 3, 0, 4, 5, 7, 6, 8, 1 };

    internal static StatsBoardData Read(StatsWidgetFrame frame)
    {
        var data = new StatsBoardData { Settled = frame.Settled };
        long me = Me;
        for (int seat = 0; seat < StatsBoardData.Seats; seat++)
        {
            StatsWidgetFrame.Player from = frame.Players[seat];
            if (from == null) continue;
            var player = new StatsPlayer
            {
                Name = ColorNamePolicy.StripRichTags(from.Name ?? "").Trim(), Hero = from.Character ?? "", HeadUrl = from.HeadUrl,
                Me = me != 0 && from.Id == me, Score = from.Rating, Estimated = from.Estimated, Mvp = from.Mvp,
                OffenseScore = from.OffenseScore, SupportScore = from.SupportScore, BalancedScore = from.BalancedScore,
                SupportPoints = from.SupportPoints, SupportEquivAtk = from.SupportEquivAtk,
                TrackLabel = from.TrackLabel ?? "", SupportSummary = from.SupportSummary ?? ""
            };
            if (player.Name.Length == 0) player.Name = "P" + (seat + 1);
            for (int i = 0; i < StatsBoardData.Count; i++)
            {
                player.Values[i] = from.Values[InFrame[i]];
                player.Least[i] = from.Least[InFrame[i]];
            }
            data.Players[seat] = player;
        }
        return data;
    }

    internal static void Choose(int mask, List<StatsMetric> all, List<StatsMetric> ranked) =>
        StatsBoardData.Choose(metric => StatsWidgetMetricCatalog.IsEnabled(mask, InCatalog[(int)metric]), all, ranked);

    // Whoever is watched, if somebody is only watching.
    private static long Me
    {
        get
        {
            BattlePlayerData self = Logic?.battle?.GetSelfPlayerData();
            return self?.player?.Id ?? 0;
        }
    }

    private static GameLogicManager Logic =>
        SimpleSingletonProvider<GameLogicManager>.hasInstance ? SimpleSingletonProvider<GameLogicManager>.inst : null;

    // It is my turn, and nobody else's whom I am watching.
    internal static bool MyTurn
    {
        get
        {
            GameLogicManager logic = Logic;
            if (logic?.battle == null || logic.watch != null && logic.watch.PlayerIsWatcher() || logic.replay?.Session?.IsReplay == true) return false;
            return logic.battle.curPlayerId != 0 && logic.battle.curPlayerId == Me;
        }
    }

    // The board of the game is what is on the screen. The end of a match and a fight have pictures
    // of their own.
    internal static bool BoardShown
    {
        get
        {
            GameLogicManager logic = Logic;
            UIBattleInfoPanel panel = logic?.battle?.battleInfo?.UIObject;
            if (panel == null || panel.isDisposed || !panel.visible || !panel.onStage) return false;
            if (Settlement != null) return false;
            if (StatsBoardSettings.KeepDuringFight) return true;
            UIManager windows = SimpleSingletonProvider<UIManager>.hasInstance ? SimpleSingletonProvider<UIManager>.inst : null;
            return ShownNativeWindows.Find<FightWindow>(windows) == null;
        }
    }

    // The list of clues hangs down from its button in some cooperative matches. It is a part of
    // the board of the game and no window. Found by its names: not every version of the game has it.
    // box: in units of GRoot.
    internal static bool CluesOpen(out PanelBox box)
    {
        box = default;
        GComponent clues = Clues();
        if (clues?.GetController("showTaskInfo")?.selectedIndex != 1 || !PanelParts.OnScreen(clues)) return false;
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        for (int i = 0; i < clues.numChildren; i++)
        {
            GObject part = clues.GetChildAt(i);
            // The button stays where it is, and has always been clear of the board.
            if (part is GGroup || part.name == "btn_Task" || !PanelParts.OnScreen(part)) continue;
            var from = new Vector2(part.pivotAsAnchor ? -part.pivotX * part.width : 0f, part.pivotAsAnchor ? -part.pivotY * part.height : 0f);
            Vector2 a = part.TransformPoint(from, GRoot.inst), b = part.TransformPoint(from + new Vector2(part.width, part.height), GRoot.inst);
            left = Math.Min(left, Math.Min(a.x, b.x));
            top = Math.Min(top, Math.Min(a.y, b.y));
            right = Math.Max(right, Math.Max(a.x, b.x));
            bottom = Math.Max(bottom, Math.Max(a.y, b.y));
        }
        if (!(right > left) || !(bottom > top)) return false;
        box = new PanelBox(left, top, right - left, bottom - top);
        return true;
    }

    private static GComponent _entries;

    private static GComponent Clues()
    {
        UIBattleInfoPanel panel = Logic?.battle?.battleInfo?.UIObject;
        if (panel == null || panel.isDisposed) return _entries = null;
        // The buttons at the upper edge, and the list they are in. It is empty in most matches.
        if (_entries == null || _entries.isDisposed || _entries.parent?.parent != panel)
            _entries = (panel.GetChild("com_btns") as GComponent)?.GetChild("list_btns") as GComponent;
        if (_entries == null) return null;
        for (int i = 0; i < _entries.numChildren; i++)
            if (_entries.GetChildAt(i) is GComponent entry && entry.packageItem?.name == "BattleInfo_Com_Clue") return entry;
        return null;
    }

    // The pages that follow the end of a match, or null.
    internal static UIBattleSettlementPanel Settlement
    {
        get
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return null;
            var panel = SimpleSingletonProvider<UIManager>.inst.currentPanel as BattleSettlementPanel;
            UIBattleSettlementPanel shown = panel != null && panel.IsOpen() ? panel.UIObject : null;
            return shown != null && !shown.isDisposed && shown.visible && shown.onStage ? shown : null;
        }
    }

    // The match is over, and the pages after it lie on the board, from the first picture of them on.
    internal static bool Over
    {
        get
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
            IBasePanel panel = SimpleSingletonProvider<UIManager>.inst.currentPanel;
            return panel is BattleSettlementPanel pages && pages.IsOpen() || panel is SinglePlayerSettlementPanel alone && alone.IsOpen();
        }
    }

    // The match in a few words, below the title of the report.
    // finished: in seconds, as the server has it. A replay is watched long after that.
    internal static string Note(long finished)
    {
        RoomInfo room = Logic?.room?.curRoomInfo;
        if (room == null) return "";
        var parts = new List<string>(4);
        parts.Add(SelectRoleMapNameHint.ResolveMapName(room.MapId));
        parts.Add(room.Round + " 轮");
        DateTime start = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc), end = finished > 0 ? start.AddSeconds(finished) : DateTime.UtcNow;
        double minutes = ((end - start).TotalSeconds - room.info.StartTime) / 60.0;
        if (minutes >= 1.0 && minutes < 600.0) parts.Add((int)Math.Round(minutes) + " 分钟");
        DateTime day = end.ToLocalTime();
        parts.Add(day.Month + " 月 " + day.Day + " 日");
        return string.Join(" · ", parts);
    }
}
